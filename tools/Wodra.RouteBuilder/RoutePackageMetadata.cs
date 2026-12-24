using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Wodra.RouteBuilder;

/// <summary>Writes package identity after optional elevation resampling has finalized the route points.</summary>
internal static class RoutePackageMetadata
{
    private const int SidecarSchemaVersion = 1;
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task RefreshAsync(string outputDirectory, RouteAuthoringConfig config,
        string? pbfPath = null, string? configPath = null, bool routeOnly = false, string? vegetationSourcePath = null,
        IReadOnlyCollection<string>? generatedSidecarKinds = null, string? operation = null)
    {
        var routePath = Path.Combine(outputDirectory, $"{config.Id}.route-points.json");
        var routeNode = JsonNode.Parse(await File.ReadAllTextAsync(routePath))
            ?? throw new InvalidDataException("Generated route package is empty.");
        var points = routeNode["points"]?.Deserialize<RoutePointOutput[]>(new JsonSerializerOptions
            { PropertyNameCaseInsensitive = true }) ?? [];
        if (points.Length < 2) throw new InvalidDataException("Generated route package has fewer than two points.");
        var type = config.RouteType switch { "" when config.Loop => "loop", "" => "pointToPoint", var value => value };
        var fingerprint = Fingerprint(points);
        var reportPath = Path.Combine(outputDirectory, $"{config.Id}.report.json");
        var reportNode = JsonNode.Parse(await File.ReadAllTextAsync(reportPath))
            ?? throw new InvalidDataException("Generated route report is empty.");
        var totalAscent = reportNode["elevation"]?["totalAscentMeters"]?.GetValue<double>()
            ?? CalculateAscent(points);
        var difficulty = string.IsNullOrWhiteSpace(config.Difficulty)
            ? EstimateDifficulty(points[^1].DistanceMeters, totalAscent) : config.Difficulty;
        var elevationAttribution = reportNode["elevation"]?["attribution"]?.GetValue<string>();
        var fallback = reportNode["elevation"]?["fallbackCollection"] as JsonObject;
        var terrainAttribution = reportNode["terrain"]?["sourceAttribution"]?.GetValue<string>();
        var attribution = "© OpenStreetMap contributors, ODbL 1.0."
            + (string.IsNullOrWhiteSpace(elevationAttribution) ? "" : $"; elevation: {elevationAttribution}")
            + (fallback is null ? "" : $"; elevation fallback: {FormatCollectionAttribution(fallback)}")
            + (string.IsNullOrWhiteSpace(terrainAttribution) || terrainAttribution == elevationAttribution
                ? "" : $"; terrain: {terrainAttribution}");
        routeNode["routeType"] = type;
        routeNode["difficulty"] = difficulty;
        routeNode["routeDataVersion"] = config.RouteDataVersion;
        routeNode["geometryFingerprint"] = fingerprint;
        routeNode["totalAscentMeters"] = totalAscent;
        routeNode["sourceAttribution"] = attribution;
        await File.WriteAllTextAsync(routePath, routeNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        reportNode["routeType"] = type;
        reportNode["difficulty"] = difficulty;
        reportNode["routeDataVersion"] = config.RouteDataVersion;
        reportNode["geometryFingerprint"] = fingerprint;
        reportNode["totalAscentMeters"] = totalAscent;
        reportNode["sourceAttribution"] = attribution;
        await File.WriteAllTextAsync(reportPath, reportNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        await WriteGenerationManifestAsync(outputDirectory, config, reportNode, pbfPath, configPath, routeOnly,
            vegetationSourcePath, fingerprint, generatedSidecarKinds, operation);
    }

    private static async Task WriteGenerationManifestAsync(string outputDirectory, RouteAuthoringConfig config,
        JsonNode reportNode, string? pbfPath, string? configPath, bool routeOnly, string? vegetationSourcePath, string geometryFingerprint,
        IReadOnlyCollection<string>? generatedSidecarKinds, string? operation)
    {
        var manifestPath = Path.Combine(outputDirectory, $"{config.Id}.generation-manifest.json");
        var previous = File.Exists(manifestPath)
            ? JsonNode.Parse(await File.ReadAllTextAsync(manifestPath)) as JsonObject
            : null;
        var previousSidecars = previous?["sidecars"] is JsonArray previousArray
            ? previousArray.OfType<JsonObject>().ToDictionary(
                item => item["fileName"]?.GetValue<string>() ?? "", StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        var nowText = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        var previousSources = previous?["sourceData"] is JsonArray existingSources
            ? existingSources.OfType<JsonObject>().ToArray()
            : [];
        var sources = new JsonArray();
        if (!string.IsNullOrWhiteSpace(pbfPath))
        {
            var fullPbfPath = Path.GetFullPath(pbfPath);
            if (!File.Exists(fullPbfPath)) throw new FileNotFoundException("Route source data is missing while writing provenance.", fullPbfPath);
            sources.Add(CreateSourceDataRecord("route-osm", fullPbfPath));
            if (!string.IsNullOrWhiteSpace(vegetationSourcePath))
            {
                var fullVegetationPath = Path.GetFullPath(vegetationSourcePath);
                if (!string.Equals(fullVegetationPath, fullPbfPath, StringComparison.OrdinalIgnoreCase))
                    sources.Add(CreateSourceDataRecord("vegetation", fullVegetationPath));
            }
        }

        var selectedElevationAssets = reportNode["elevation"]?["selectedAssets"] as JsonArray;
        if (selectedElevationAssets is { Count: > 0 })
        {
            var cacheDirectory = ResolveElevationCacheDirectory(config);
            foreach (var asset in selectedElevationAssets.OfType<JsonObject>())
                sources.Add(CreateElevationSourceDataRecord(asset, cacheDirectory));
        }
        else
        {
            foreach (var source in previousSources.Where(source =>
                         !string.Equals(source["role"]?.GetValue<string>(), "route-osm", StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(source["role"]?.GetValue<string>(), "vegetation", StringComparison.OrdinalIgnoreCase)))
                sources.Add(source.DeepClone());
        }

        if (string.IsNullOrWhiteSpace(pbfPath))
        {
            foreach (var source in previousSources.Where(source =>
                         string.Equals(source["role"]?.GetValue<string>(), "route-osm", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(source["role"]?.GetValue<string>(), "vegetation", StringComparison.OrdinalIgnoreCase)))
                sources.Add(source.DeepClone());

            var hasPreviousRouteSource = sources.OfType<JsonObject>().Any(source =>
                string.Equals(source["role"]?.GetValue<string>(), "route-osm", StringComparison.OrdinalIgnoreCase));
            var reportedPbfFileName = reportNode["sourcePbfFilename"]?.GetValue<string>();
            if (!hasPreviousRouteSource && !string.IsNullOrWhiteSpace(reportedPbfFileName))
                sources.Add(CreateUnverifiedSourceDataRecord("route-osm", reportedPbfFileName));
        }
        JsonNode? sourceData = sources.Count == 0 ? null : sources;

        var fullConfigPath = string.IsNullOrWhiteSpace(configPath) ? null : Path.GetFullPath(configPath);
        var configSha256 = fullConfigPath is not null && File.Exists(fullConfigPath)
            ? HashFile(fullConfigPath)
            : previous?["configuration"]?["sha256"]?.GetValue<string>();

        var kinds = new List<string> { "route-points" };
        if (!routeOnly)
        {
            kinds.Add("landmarks");
            if (config.Buildings is { Enabled: true }) kinds.Add("buildings");
            if (config.Vegetation is { Enabled: true }) kinds.Add("vegetation");
            if (config.StreetFurniture is { Enabled: true }) kinds.Add("street-furniture");
            if (config.BackgroundStreets is { Enabled: true }) kinds.Add("streets");
            if (config.Terrain is { Enabled: true }) kinds.Add("terrain");
        }
        var updatedKinds = generatedSidecarKinds is null
            ? pbfPath is null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : kinds.ToHashSet(StringComparer.OrdinalIgnoreCase)
            : generatedSidecarKinds.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sidecars = new JsonArray();
        foreach (var kind in kinds)
        {
            var fileName = $"{config.Id}.{kind}.json";
            var sidecarPath = Path.Combine(outputDirectory, fileName);
            if (!File.Exists(sidecarPath))
                throw new InvalidDataException($"Expected generated route sidecar '{fileName}' is missing; provenance cannot be written.");
            var sidecar = JsonNode.Parse(await File.ReadAllTextAsync(sidecarPath)) as JsonObject
                ?? throw new InvalidDataException($"Generated route sidecar '{fileName}' is not a JSON object.");
            if (updatedKinds.Contains(kind) && sidecar["schemaVersion"] is null)
            {
                sidecar["schemaVersion"] = SidecarSchemaVersion;
                await File.WriteAllTextAsync(sidecarPath, sidecar.ToJsonString(ManifestJsonOptions) + Environment.NewLine);
            }
            var schemaVersion = sidecar["schemaVersion"]?.GetValue<int>();
            var sha256 = HashFile(sidecarPath);
            string? generatedAt;
            if (previousSidecars.TryGetValue(fileName, out var previousSidecar)
                && string.Equals(previousSidecar["sha256"]?.GetValue<string>(), sha256, StringComparison.OrdinalIgnoreCase))
                generatedAt = previousSidecar["generatedAtUtc"]?.GetValue<string>();
            else generatedAt = updatedKinds.Contains(kind) ? nowText : null;
            sidecars.Add(new JsonObject
            {
                ["fileName"] = fileName,
                ["schemaVersion"] = schemaVersion,
                ["sha256"] = sha256,
                ["generatedAtUtc"] = generatedAt
            });
        }

        var assembly = typeof(RoutePackageMetadata).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString();
        var repositoryRoot = FindRepositoryRoot();
        var gitCommit = updatedKinds.Count == 0
            ? previous?["generator"]?["gitCommit"]?.GetValue<string>()
            : repositoryRoot is null ? null : RunGit(repositoryRoot, "rev-parse", "HEAD");
        var gitStatus = updatedKinds.Count == 0
            ? previous?["generator"]?["sourceTreeClean"]?.GetValue<bool>() is false ? "previously-dirty" : ""
            : repositoryRoot is null ? null : RunGit(repositoryRoot, "status", "--porcelain", "--untracked-files=no",
                "--", "tools/Wodra.RouteBuilder", "tools/WodraBuiltInRoutePackages.ps1");
        var sourceArray = sourceData as JsonArray;
        var hasVerifiedRouteSource = sourceArray?.OfType<JsonObject>().Any(item =>
            string.Equals(item["role"]?.GetValue<string>(), "route-osm", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(item["sha256"]?.GetValue<string>())) == true;
        var hasAnySource = sourceArray is { Count: > 0 };
        var allSidecarsHaveGenerationTime = sidecars.OfType<JsonObject>().All(item => item["generatedAtUtc"] is not null);
        var resolvedOperation = operation ?? (routeOnly ? "route-only-build" : pbfPath is null ? "metadata-refresh" : "full-build");
        var originalGenerationTime = previous?["generatedAtUtc"]?.DeepClone()
            ?? (updatedKinds.Count > 0 ? JsonValue.Create(nowText) : null);
        var generationProfile = config.Environment switch
        {
            "Road" => "road-contextual",
            "Trail" when config.Discipline == "Gravel" => "gravel-trail",
            "MountainBike" => "mountain-bike",
            "Velodrome" => "procedural-track",
            _ => "unclassified"
        };

        var manifest = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["routeId"] = config.Id,
            ["geometryFingerprint"] = geometryFingerprint,
            ["provenanceStatus"] = hasVerifiedRouteSource && allSidecarsHaveGenerationTime
                ? "complete" : hasVerifiedRouteSource ? "source-verified-legacy-sidecars"
                : hasAnySource ? "partial-source-data" : "source-data-unknown",
            ["operation"] = resolvedOperation,
            ["generatedAtUtc"] = originalGenerationTime,
            ["lastUpdatedAtUtc"] = nowText,
            ["sourceData"] = sourceData,
            ["generator"] = new JsonObject
            {
                ["name"] = "Wodra.RouteBuilder",
                ["version"] = version,
                ["gitCommit"] = gitCommit,
                ["sourceTreeClean"] = gitStatus is null ? null : string.IsNullOrWhiteSpace(gitStatus)
            },
            ["configuration"] = new JsonObject
            {
                ["fileName"] = fullConfigPath is null ? null : Path.GetFileName(fullConfigPath),
                ["sha256"] = configSha256,
                ["profile"] = generationProfile,
                ["routeSolverProfile"] = config.Profile,
                ["environment"] = config.Environment,
                ["discipline"] = config.Discipline,
                ["parameters"] = JsonSerializer.SerializeToNode(config, ManifestJsonOptions)
            },
            ["sidecars"] = sidecars
        };
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(ManifestJsonOptions) + Environment.NewLine);
    }

    private static JsonObject CreateSourceDataRecord(string role, string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Route source data is missing while writing provenance.", path);
        var fileName = Path.GetFileName(path);
        return new JsonObject
        {
            ["role"] = role,
            ["fileName"] = fileName,
            ["snapshotDate"] = ParsePbfSnapshotDate(fileName),
            ["sha256"] = HashFile(path)
        };
    }

    private static JsonObject CreateUnverifiedSourceDataRecord(string role, string fileName) => new()
    {
        ["role"] = role,
        ["fileName"] = Path.GetFileName(fileName),
        ["snapshotDate"] = ParsePbfSnapshotDate(Path.GetFileName(fileName)),
        ["sha256"] = null,
        ["verification"] = "reported-by-legacy-route-report; source file not available",
        ["availableInLocalCache"] = false
    };

    private static string? ParsePbfSnapshotDate(string fileName)
    {
        var match = Regex.Match(fileName, @"-(?<date>\d{6})(?=\.osm\.pbf$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success && DateOnly.TryParseExact("20" + match.Groups["date"].Value, "yyyyMMdd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;
    }

    private static JsonObject CreateElevationSourceDataRecord(JsonObject asset, string? cacheDirectory)
    {
        var url = asset["url"]?.GetValue<string>();
        var fileName = !string.IsNullOrWhiteSpace(url)
            ? Path.GetFileName(new Uri(url, UriKind.Absolute).AbsolutePath)
            : asset["fileName"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(fileName))
            throw new InvalidDataException("An elevation source asset must provide a URL or file name.");

        var source = new JsonObject
        {
            ["role"] = "elevation-dem",
            ["fileName"] = fileName,
            ["itemId"] = asset["itemId"]?.DeepClone(),
            ["url"] = url,
            ["resolution"] = asset["resolution"]?.DeepClone(),
            ["cachedBytesAtGeneration"] = asset["cachedBytes"]?.DeepClone(),
            ["reportedChecksum"] = asset["checksum"]?.DeepClone(),
            ["crs"] = asset["crs"]?.DeepClone()
        };

        if (!string.IsNullOrWhiteSpace(cacheDirectory))
        {
            var cachedPath = Path.Combine(Path.GetFullPath(cacheDirectory), "rasters", fileName);
            var exists = File.Exists(cachedPath);
            source["availableInLocalCache"] = exists;
            if (exists) source["localSha256"] = HashFile(cachedPath);
        }
        return source;
    }

    private static string? ResolveElevationCacheDirectory(RouteAuthoringConfig config) =>
        config.Terrain is { Enabled: true } terrain ? terrain.ElevationCacheDirectory
        : config.Buildings is { Enabled: true } buildings ? buildings.ElevationCacheDirectory
        : config.Vegetation is { Enabled: true } vegetation ? vegetation.ElevationCacheDirectory
        : config.StreetFurniture is { Enabled: true } furniture ? furniture.ElevationCacheDirectory
        : config.BackgroundStreets is { Enabled: true } streets ? streets.ElevationCacheDirectory
        : null;

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string? FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
            if (Directory.Exists(Path.Combine(directory.FullName, ".git")) || File.Exists(Path.Combine(directory.FullName, ".git")))
                return directory.FullName;
        return null;
    }

    private static string? RunGit(string repositoryRoot, params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo("git")
            {
                WorkingDirectory = repositoryRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
            using var process = Process.Start(startInfo);
            if (process is null || !process.WaitForExit(3000))
            {
                process?.Kill(true);
                return null;
            }
            var output = process.StandardOutput.ReadToEnd().Trim();
            return process.ExitCode == 0 ? output : null;
        }
        catch { return null; }
    }

    private static string FormatCollectionAttribution(JsonObject collection)
    {
        var title = collection["title"]?.GetValue<string>();
        var license = collection["license"]?.GetValue<string>();
        var providers = collection["providers"] is JsonArray array
            ? string.Join(", ", array.OfType<JsonObject>()
                .Select(provider => provider["name"]?.GetValue<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal))
            : "";
        var parts = new[] { title, providers, license }.Where(part => !string.IsNullOrWhiteSpace(part));
        return string.Join("; ", parts);
    }

    private static double CalculateAscent(IReadOnlyList<RoutePointOutput> points)
    {
        var ascent = 0d;
        for (var i = 1; i < points.Count; i++)
            ascent += Math.Max(0, (points[i].ElevationMeters ?? 0) - (points[i - 1].ElevationMeters ?? 0));
        return ascent;
    }

    private static string EstimateDifficulty(double distanceMeters, double ascentMeters)
    {
        var distanceKm = distanceMeters / 1000;
        if (distanceKm <= 0) return "Moderate";
        var ascentPerKm = ascentMeters / distanceKm;
        return ascentPerKm <= 12 ? "Easy" : ascentPerKm <= 30 ? "Moderate" : "Challenging";
    }

    public static string Fingerprint(IReadOnlyList<RoutePointOutput> points)
    {
        var canonical = string.Join("\n", points.Select(point => string.Join(",",
            point.DistanceMeters.ToString("F3", CultureInfo.InvariantCulture),
            point.Latitude.ToString("F7", CultureInfo.InvariantCulture),
            point.Longitude.ToString("F7", CultureInfo.InvariantCulture),
            point.ElevationMeters?.ToString("F3", CultureInfo.InvariantCulture) ?? "")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
