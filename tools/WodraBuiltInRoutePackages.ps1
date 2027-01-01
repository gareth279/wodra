function Get-WodraBuiltInRouteDefinitions {
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot, [switch]$IncludeAlphaRoutes)

    $routesRoot = Join-Path $RepositoryRoot 'routes\generated'
    $additionalRoutesRoot = Join-Path $routesRoot 'additional'
    $gameRoutesRoot = Join-Path $RepositoryRoot 'src\IndoorCycling.Game\Data\Routes'
    $roadFiles = @('route-points', 'buildings', 'landmarks', 'street-furniture', 'streets', 'terrain', 'vegetation')
    $definitions = @(
        [pscustomobject]@{ Id = 'dunedin-one-way-oval-gardens'; SourceDirectory = $routesRoot; Files = $roadFiles },
        [pscustomobject]@{ Id = 'dunedin-south-coastal-loop'; SourceDirectory = $additionalRoutesRoot; Files = $roadFiles },
        [pscustomobject]@{ Id = 'dunedin-rolling-loop'; SourceDirectory = $additionalRoutesRoot; Files = $roadFiles },
        [pscustomobject]@{ Id = 'dunedin-signal-hill-climbing-loop'; SourceDirectory = $additionalRoutesRoot; Files = $roadFiles },
        [pscustomobject]@{ Id = 'otago-central-rail-trail-clyde-alexandra'; SourceDirectory = $gameRoutesRoot; Files = @('route-points', 'terrain', 'vegetation', 'environment-backdrop') },
        [pscustomobject]@{ Id = 'signal-hill-big-easy-mtb'; SourceDirectory = $gameRoutesRoot; Files = @('route-points', 'terrain', 'vegetation', 'environment-backdrop') },
        [pscustomobject]@{ Id = 'wodra-xc-skills-loop'; SourceDirectory = $gameRoutesRoot; Files = @('route-points', 'terrain', 'vegetation', 'trail-features') }
    )
    if ($IncludeAlphaRoutes) {
        $pineAttribution = Join-Path $RepositoryRoot 'src\IndoorCycling.Game\Data\Routes\pine-hill-test.ATTRIBUTION.md'
        $definitions += [pscustomobject]@{
            Id = 'pine-hill-test'; SourceDirectory = $gameRoutesRoot
            Files = @('route-points', 'buildings', 'landmarks', 'street-furniture', 'streets', 'terrain', 'vegetation', 'observations')
            IsExperimental = $false
            AttributionPath = $pineAttribution
        }
    }
    $definitions
}

function Get-WodraRouteGeometryFingerprint {
    param([Parameter(Mandatory = $true)]$Route)

    $invariant = [Globalization.CultureInfo]::InvariantCulture
    $canonicalLines = foreach ($point in $Route.points) {
        @(
            ([double]$point.distanceMeters).ToString('F3', $invariant),
            $(if ($null -ne $point.localXMeters -and $null -ne $point.localZMeters) {
                'local:' + ([double]$point.localXMeters).ToString('F3', $invariant) + ',' + ([double]$point.localZMeters).ToString('F3', $invariant)
            } else {
                ([double]$point.latitude).ToString('F7', $invariant) + ',' + ([double]$point.longitude).ToString('F7', $invariant)
            }),
            ([double]$point.elevationMeters).ToString('F3', $invariant)
        ) -join ','
    }
    $canonical = [string]::Join("`n", [string[]]$canonicalLines)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
        [Text.Encoding]::UTF8.GetBytes($canonical))).ToLowerInvariant()
}

function Write-WodraBuiltInRouteBundle {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$DestinationRoot,
        [Parameter(Mandatory = $true)][string]$Version,
        [switch]$IncludeAlphaRoutes
    )

    $definitions = @(Get-WodraBuiltInRouteDefinitions -RepositoryRoot $RepositoryRoot -IncludeAlphaRoutes:$IncludeAlphaRoutes)
    $manifestRoutes = foreach ($definition in $definitions) {
        $destination = Join-Path $DestinationRoot $definition.Id
        New-Item -ItemType Directory -Path $destination -Force | Out-Null
        foreach ($kind in $definition.Files) {
            $fileName = "$($definition.Id).$kind.json"
            $source = Join-Path $definition.SourceDirectory $fileName
            if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
                throw "Built-in route dependency is missing: $source"
            }
            Copy-Item -LiteralPath $source -Destination (Join-Path $destination $fileName) -Force
        }
        $generationManifestName = "$($definition.Id).generation-manifest.json"
        $generationManifestSource = Join-Path $definition.SourceDirectory $generationManifestName
        if (Test-Path -LiteralPath $generationManifestSource -PathType Leaf) {
            Copy-Item -LiteralPath $generationManifestSource -Destination (Join-Path $destination $generationManifestName) -Force
        }
        if ($definition.Id -eq 'pine-hill-test') {
            $attributionSource = [string]$definition.AttributionPath
            if (-not (Test-Path -LiteralPath $attributionSource -PathType Leaf)) { throw 'Pine Hill alpha package is missing ATTRIBUTION.md.' }
            Copy-Item -LiteralPath $attributionSource -Destination (Join-Path $destination 'ATTRIBUTION.md') -Force
            $runtimeAssets = @(
                'PineHillGiveWayIntersection.glb',
                'PineHillMatureBroadleaf.glb',
                'PineHillGiveWayIntersection_PineHillWeatheredFence_4k.jpg'
            )
            $assetRoot = Join-Path $destination 'runtime-assets\Assets\World\PineHill'
            New-Item -ItemType Directory -Path $assetRoot -Force | Out-Null
            $assetRecords = foreach ($assetName in $runtimeAssets) {
                $assetSource = Join-Path $RepositoryRoot "src\IndoorCycling.Game\Assets\World\PineHill\$assetName"
                if (-not (Test-Path -LiteralPath $assetSource -PathType Leaf)) { throw "Pine Hill runtime asset is missing: $assetSource" }
                $assetTarget = Join-Path $assetRoot $assetName
                Copy-Item -LiteralPath $assetSource -Destination $assetTarget -Force
                [pscustomobject]@{ Path = "Assets/World/PineHill/$assetName"; Sha256 = (Get-FileHash -LiteralPath $assetTarget -Algorithm SHA256).Hash.ToLowerInvariant() }
            }
            $assetManifest = [pscustomobject]@{ RouteId = 'pine-hill-test'; IsExperimental = $false; Assets = @($assetRecords) }
            [System.IO.File]::WriteAllText((Join-Path $destination 'assets-manifest.json'),
                (($assetManifest | ConvertTo-Json -Depth 5) + [Environment]::NewLine), [System.Text.UTF8Encoding]::new($false))
        }

        $routePath = Join-Path $destination "$($definition.Id).route-points.json"
        try { $route = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json -ErrorAction Stop }
        catch { throw "Built-in route '$($definition.Id)' route-points file is not valid JSON." }
        if ($route.id -ne $definition.Id -or $route.isValid -ne $true -or $route.points.Count -lt 2) {
            throw "Built-in route '$($definition.Id)' has invalid identity, validity, or geometry."
        }
        $fingerprint = Get-WodraRouteGeometryFingerprint -Route $route
        if (-not [string]::IsNullOrWhiteSpace([string]$route.geometryFingerprint) -and
            $route.geometryFingerprint -ne $fingerprint) {
            throw "Built-in route '$($definition.Id)' geometry fingerprint validation failed."
        }
        if ($definition.Id -ne 'dunedin-one-way-oval-gardens' -and
            [string]::IsNullOrWhiteSpace([string]$route.geometryFingerprint)) {
            throw "Built-in route '$($definition.Id)' has no stored geometry fingerprint."
        }
        $attribution = if (-not [string]::IsNullOrWhiteSpace([string]$route.sourceAttribution)) {
            [string]$route.sourceAttribution
        } elseif ($definition.Id -eq 'dunedin-one-way-oval-gardens') {
            '© OpenStreetMap contributors, ODbL 1.0; elevation: LINZ hosted Otago Regional Council LiDAR DEM, CC-BY-4.0'
        } else { throw "Built-in route '$($definition.Id)' has no source attribution." }
        foreach ($kind in @($definition.Files | Where-Object { $_ -ne 'route-points' })) {
            $sidecarPath = Join-Path $destination "$($definition.Id).$kind.json"
            try { $sidecar = Get-Content -LiteralPath $sidecarPath -Raw | ConvertFrom-Json -ErrorAction Stop }
            catch { throw "Built-in route '$($definition.Id)' sidecar '$kind' is not valid JSON." }
            $sidecarId = if ($sidecar.id) { [string]$sidecar.id } else { [string]$sidecar.routeId }
            if ($sidecarId -ne $definition.Id) {
                throw "Built-in route '$($definition.Id)' sidecar '$kind' has a mismatched route ID."
            }
        }
        if ($definition.Id -eq 'signal-hill-big-easy-mtb' -and
            ($route.routeType -ne 'pointToPoint' -or $route.environment -ne 'MountainBike' -or
                $route.discipline -ne 'MountainBike' -or @($route.surfaceSegments).Count -lt 1)) {
            throw 'The bundled MTB route is missing point-to-point, MountainBike, or surface metadata.'
        }
        if ($definition.Id -eq 'wodra-xc-skills-loop') {
            if ($route.routeType -ne 'loop' -or $route.environment -ne 'MountainBike' -or
                $route.discipline -ne 'MountainBike' -or @($route.surfaceSegments).Count -lt 1 -or
                $route.sourceAttribution -notlike 'Fictional Wodra-authored*') {
                throw 'The fictional XC route is missing loop, MountainBike, authored-surface, or provenance metadata.'
            }
            $featurePath = Join-Path $destination "$($definition.Id).trail-features.json"
            $features = Get-Content -LiteralPath $featurePath -Raw | ConvertFrom-Json -ErrorAction Stop
            if ($features.id -ne $definition.Id -or $features.version -ne 1 -or @($features.features).Count -ne 3 -or
                @($features.berms).Count -lt 2 -or @($features.rollers).Count -lt 1) {
                throw 'The fictional XC feature package must include three optional jump lines, berms, and rollers.'
            }
        }

        $generationManifestPath = Join-Path $destination $generationManifestName
        $generationManifest = $null
        $provenanceStatus = 'legacy-unrecorded'
        if (Test-Path -LiteralPath $generationManifestPath -PathType Leaf) {
            try { $generationManifest = Get-Content -LiteralPath $generationManifestPath -Raw | ConvertFrom-Json -ErrorAction Stop }
            catch { throw "Built-in route '$($definition.Id)' generation manifest is not valid JSON." }
            if ($generationManifest.routeId -ne $definition.Id -or $generationManifest.schemaVersion -ne 1) {
                throw "Built-in route '$($definition.Id)' generation manifest has an unsupported schema or route ID."
            }
            foreach ($generatedSidecar in @($generationManifest.sidecars)) {
                $generatedPath = Join-Path $destination ([string]$generatedSidecar.fileName)
                if (-not (Test-Path -LiteralPath $generatedPath -PathType Leaf)) {
                    throw "Built-in route '$($definition.Id)' generation manifest references a missing sidecar '$($generatedSidecar.fileName)'."
                }
                if ((Get-FileHash -LiteralPath $generatedPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne [string]$generatedSidecar.sha256) {
                    throw "Built-in route '$($definition.Id)' generation manifest hash mismatch for '$($generatedSidecar.fileName)'."
                }
            }
            $provenanceStatus = 'recorded'
        }
        $packagedFiles = foreach ($file in Get-ChildItem -LiteralPath $destination -File -Recurse | Sort-Object FullName) {
            $relative = $file.FullName.Substring($destination.Length).TrimStart('\','/') -replace '\\','/'
            $schemaVersion = $null
            if ($file.Extension -eq '.json') {
                try {
                    $jsonFile = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -ErrorAction Stop
                    if ($null -ne $jsonFile.schemaVersion) { $schemaVersion = [int]$jsonFile.schemaVersion }
                    elseif ($null -ne $jsonFile.version) { $schemaVersion = [int]$jsonFile.version }
                } catch { throw "Built-in route '$($definition.Id)' packaged JSON '$relative' is invalid." }
            }
            [pscustomobject]@{
                Path = $relative
                Sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                SchemaVersion = $schemaVersion
            }
        }

        [pscustomobject]@{
            Id = $definition.Id
            Name = [string]$route.name
            GeometryFingerprint = $fingerprint
            SourceAttribution = $attribution
            IsExperimental = [bool]$definition.IsExperimental
            ProvenanceStatus = $provenanceStatus
            GenerationManifest = $generationManifest
            Files = @($packagedFiles)
        }
    }
    $manifest = [pscustomobject]@{ Version = $Version; Routes = @($manifestRoutes) }
    $manifestPath = Join-Path $DestinationRoot 'builtin-route-manifest.json'
    $json = $manifest | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($manifestPath, $json + [Environment]::NewLine,
        [System.Text.UTF8Encoding]::new($false))
    $manifest
}
