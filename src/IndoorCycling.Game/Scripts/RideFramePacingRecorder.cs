using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Fixed-memory ride pacing recorder. Every frame updates small histograms and scalar
/// aggregates; only frames at or above 33.33 ms enter the bounded detail ring.
/// </summary>
public sealed class RideFramePacingRecorder
{
    public const int LongFrameCapacity = 256;
    public const double LongFrameThresholdMs = 33.33;
    public const int PerformanceCounterSampleIntervalMs = 250;
    public const int ProcessMetricSampleIntervalMs = 1000;
    private const double TimingBucketWidthMs = 0.25;
    private const int TimingBucketCount = 401; // 0..99.99 ms plus a >=100 ms bucket.

    private readonly Histogram[] _timings = Enum.GetValues<RideFrameTimingMetric>()
        .Select(_ => new Histogram()).ToArray();
    private readonly Aggregate[] _counters = Enum.GetValues<RideFrameCounterMetric>()
        .Select(_ => new Aggregate()).ToArray();
    private readonly RideFramePacingLongFrame[] _longFrames = new RideFramePacingLongFrame[LongFrameCapacity];
    private int _ringStart;
    private int _ringCount;
    private double? _firstRouteDistanceMeters;
    private double? _lastRouteDistanceMeters;
    private double? _minimumRouteDistanceMeters;
    private double? _maximumRouteDistanceMeters;
    private double _durationSeconds;

    public long SampleCount { get; private set; }
    public long FramesOver17Ms { get; private set; }
    public long FramesAtOrOver33Ms { get; private set; }
    public long FramesAtOrOver50Ms { get; private set; }
    public long FramesAtOrOver100Ms { get; private set; }
    public long LongFrameCount { get; private set; }
    public long DroppedLongFrameDetails { get; private set; }

    public void Record(in RideFramePacingSample sample)
    {
        SampleCount++;
        _firstRouteDistanceMeters ??= sample.RouteDistanceMeters;
        _lastRouteDistanceMeters = sample.RouteDistanceMeters;
        _minimumRouteDistanceMeters = _minimumRouteDistanceMeters is { } minimum
            ? Math.Min(minimum, sample.RouteDistanceMeters) : sample.RouteDistanceMeters;
        _maximumRouteDistanceMeters = _maximumRouteDistanceMeters is { } maximum
            ? Math.Max(maximum, sample.RouteDistanceMeters) : sample.RouteDistanceMeters;
        _durationSeconds = Math.Max(_durationSeconds, sample.ElapsedSeconds);
        _timings[(int)RideFrameTimingMetric.WallFrameMs].Add(sample.WallFrameMs);
        _timings[(int)RideFrameTimingMetric.RideSessionProcessMs].Add(sample.RideSessionProcessMs);
        _timings[(int)RideFrameTimingMetric.SceneryUpdateMs].Add(sample.SceneryUpdateMs);
        _timings[(int)RideFrameTimingMetric.AmbientBuildMs].Add(sample.AmbientBuildMs);
        _timings[(int)RideFrameTimingMetric.AmbientUpdateMs].Add(sample.AmbientUpdateMs);
        _timings[(int)RideFrameTimingMetric.RiderPresentationMs].Add(sample.RiderPresentationMs);
        _timings[(int)RideFrameTimingMetric.SamplingOverheadMs].Add(sample.SamplingOverheadMs);

        if (sample.PerformanceCountersFresh)
        {
            _timings[(int)RideFrameTimingMetric.RenderCpuMs].Add(sample.RenderCpuMs);
            _timings[(int)RideFrameTimingMetric.RenderGpuMs].Add(sample.RenderGpuMs);
            AddCounter(RideFrameCounterMetric.DrawCalls, sample.DrawCalls);
            AddCounter(RideFrameCounterMetric.RenderObjects, sample.RenderObjects);
            AddCounter(RideFrameCounterMetric.RenderPrimitives, sample.RenderPrimitives);
            AddCounter(RideFrameCounterMetric.RenderVideoMemoryBytes, sample.RenderVideoMemoryBytes);
            AddCounter(RideFrameCounterMetric.PipelineCompilationsMesh, sample.PipelineCompilationsMesh);
            AddCounter(RideFrameCounterMetric.PipelineCompilationsSurface, sample.PipelineCompilationsSurface);
            AddCounter(RideFrameCounterMetric.PipelineCompilationsDraw, sample.PipelineCompilationsDraw);
            AddCounter(RideFrameCounterMetric.PipelineCompilationsSpecialization, sample.PipelineCompilationsSpecialization);
            AddCounter(RideFrameCounterMetric.RenderedFps, sample.RenderedFps);
        }
        if (sample.ProcessMetricsFresh)
        {
            AddCounter(RideFrameCounterMetric.ProcessWorkingSetBytes, sample.ProcessWorkingSetBytes);
            AddCounter(RideFrameCounterMetric.PrivateCommitBytes, sample.PrivateCommitBytes);
            AddCounter(RideFrameCounterMetric.AllocatedBytes, sample.AllocatedBytes);
            AddCounter(RideFrameCounterMetric.Gen0Collections, sample.Gen0Collections);
            AddCounter(RideFrameCounterMetric.Gen1Collections, sample.Gen1Collections);
            AddCounter(RideFrameCounterMetric.Gen2Collections, sample.Gen2Collections);
            AddCounter(RideFrameCounterMetric.ProcessCpuPercent, sample.ProcessCpuPercent);
        }
        if (sample.SceneCountersFresh)
        {
            AddCounter(RideFrameCounterMetric.VisibleTerrainChunks, sample.VisibleTerrainChunks);
            AddCounter(RideFrameCounterMetric.VisibleVegetationChunks, sample.VisibleVegetationChunks);
            AddCounter(RideFrameCounterMetric.TreesLoaded, sample.TreesLoaded);
            AddCounter(RideFrameCounterMetric.AmbientActors, sample.AmbientActors);
            AddCounter(RideFrameCounterMetric.AiRiders, sample.AiRiders);
        }

        if (sample.WallFrameMs > 17.0) FramesOver17Ms++;
        var triggers = RideFramePacingSlowFrameTrigger.None;
        if (sample.WallFrameMs >= LongFrameThresholdMs) triggers |= RideFramePacingSlowFrameTrigger.WallFrame;
        if (sample.RideSessionProcessMs is >= LongFrameThresholdMs) triggers |= RideFramePacingSlowFrameTrigger.RideSessionProcess;
        if (sample.WallFrameMs >= LongFrameThresholdMs)
        {
            FramesAtOrOver33Ms++;
            if (sample.WallFrameMs >= 50) FramesAtOrOver50Ms++;
            if (sample.WallFrameMs >= 100) FramesAtOrOver100Ms++;
        }
        if (triggers != RideFramePacingSlowFrameTrigger.None)
        {
            LongFrameCount++;
            if (_ringCount == _longFrames.Length)
            {
                _ringStart = (_ringStart + 1) % _longFrames.Length;
                DroppedLongFrameDetails++;
                _ringCount--;
            }
            var slot = (_ringStart + _ringCount) % _longFrames.Length;
            _longFrames[slot] = new RideFramePacingLongFrame(triggers, sample);
            _ringCount++;
        }
    }

    public string ToJson(string routeId, string renderer, string driver,
        string captureScope = "unspecified RideScreen sample")
    {
        var metrics = new Dictionary<string, object?>();
        foreach (var metric in Enum.GetValues<RideFrameTimingMetric>())
            metrics[MetricName(metric)] = _timings[(int)metric].Snapshot();
        var counters = new Dictionary<string, object?>();
        foreach (var metric in Enum.GetValues<RideFrameCounterMetric>())
            counters[CounterName(metric)] = _counters[(int)metric].Snapshot();

        var longFrames = new RideFramePacingLongFrame[_ringCount];
        for (var i = 0; i < _ringCount; i++) longFrames[i] = _longFrames[(_ringStart + i) % _longFrames.Length];
        return JsonSerializer.Serialize(new
        {
            schema = "wodra.ride-frame-pacing.v1",
            status = SampleCount > 0 ? "available" : "no_samples",
            routeId,
            renderer,
            driver,
            captureScope,
            sampleCount = SampleCount,
            durationSeconds = _durationSeconds,
            routeDistanceMeters = new { first = _firstRouteDistanceMeters, last = _lastRouteDistanceMeters,
                minimum = _minimumRouteDistanceMeters, maximum = _maximumRouteDistanceMeters },
            timingPercentiles = "fixed 0.25 ms histogram buckets; values >=100 ms share the overflow bucket",
            samplingPolicy = new { performanceMonitorIntervalMs = PerformanceCounterSampleIntervalMs,
                processAndAllocationIntervalMs = ProcessMetricSampleIntervalMs,
                sceneCounters = "sampled when the existing debug scene snapshot refreshes" },
            samplingOverheadMeasurement = "diagnosticSamplingOverheadMs is measured with Stopwatch and reported one frame later",
            monitorSnapshotSemantics = "Godot Performance process, physics, and FPS monitors may lag by up to one second; process/physics monitor snapshots are excluded from per-frame percentiles and slow-frame triggers.",
            rendererTimingSemantics = "RenderingServer CPU/GPU timings and Godot Performance counters are polled every 250 ms. Only fresh polls contribute to aggregates; long-frame records carry the latest cached values with age and freshness flags. Renderer timings do not independently trigger a long-frame event because they may represent a delayed render measurement.",
            thresholds = new { over17Ms = FramesOver17Ms, atOrOver33_33Ms = FramesAtOrOver33Ms,
                atOrOver50Ms = FramesAtOrOver50Ms, atOrOver100Ms = FramesAtOrOver100Ms },
            longFrameDetails = new { capacity = _longFrames.Length, total = LongFrameCount,
                retained = _ringCount, droppedOldest = DroppedLongFrameDetails,
                triggerLegend = new { wallFrame = 1, rideSessionProcessWall = 2 },
                frames = longFrames },
            timings = metrics,
            counters,
            unavailable = new Dictionary<string, string>
            {
                ["workerThreadCpuMs"] = "The Godot Performance monitors used by this release do not attribute per-frame CPU time to worker threads.",
                ["renderedTriangleBreakdown"] = "The renderer exposes total primitives, not a per-vegetation or per-asset triangle breakdown."
            }
        }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    public string ToTextSummary()
    {
        var lines = new List<string>
        {
            $"frames={SampleCount}; >17ms={FramesOver17Ms}; >=33.33ms={FramesAtOrOver33Ms}; >=50ms={FramesAtOrOver50Ms}; >=100ms={FramesAtOrOver100Ms}",
            $"slow frame details retained={_ringCount}/{LongFrameCapacity}; total={LongFrameCount}; dropped oldest={DroppedLongFrameDetails}",
            "timing p50/p95/p99/max ms (histogram resolution 0.25 ms):"
        };
        foreach (var metric in Enum.GetValues<RideFrameTimingMetric>())
        {
            var item = _timings[(int)metric];
            lines.Add($"  {MetricName(metric)}: {item.Format()}");
        }
        lines.Add("counter mean/max:");
        foreach (var metric in Enum.GetValues<RideFrameCounterMetric>())
        {
            var item = _counters[(int)metric];
            lines.Add($"  {CounterName(metric)}: {item.Format()}");
        }
        lines.Add("Godot process/physics monitor values are retained as snapshots only because they may lag by up to one second. RideSession process time is measured directly with Stopwatch. Performance counters/render timings are sampled every 250 ms; process CPU, memory, allocation and GC are sampled every 1 s and normalized across logical processors.");
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private void AddCounter(RideFrameCounterMetric metric, long? value) => _counters[(int)metric].Add(value);
    private static string MetricName(RideFrameTimingMetric metric) => metric switch
    {
        RideFrameTimingMetric.WallFrameMs => "wallFrameMs",
        RideFrameTimingMetric.RideSessionProcessMs => "rideSessionProcessWallMs",
        RideFrameTimingMetric.RenderCpuMs => "rendererCpuMs",
        RideFrameTimingMetric.RenderGpuMs => "rendererGpuMs",
        RideFrameTimingMetric.SceneryUpdateMs => "rideWorldSceneryUpdateMs",
        RideFrameTimingMetric.AmbientBuildMs => "rideWorldAmbientBuildMs",
        RideFrameTimingMetric.AmbientUpdateMs => "rideWorldAmbientUpdateMs",
        RideFrameTimingMetric.RiderPresentationMs => "rideWorldRiderPresentationMs",
        RideFrameTimingMetric.SamplingOverheadMs => "diagnosticSamplingOverheadMs",
        _ => metric.ToString()
    };
    private static string CounterName(RideFrameCounterMetric metric) => metric switch
    {
        RideFrameCounterMetric.DrawCalls => "drawCalls",
        RideFrameCounterMetric.RenderObjects => "renderObjects",
        RideFrameCounterMetric.RenderPrimitives => "renderPrimitives",
        RideFrameCounterMetric.RenderVideoMemoryBytes => "renderVideoMemoryBytes",
        RideFrameCounterMetric.ProcessWorkingSetBytes => "processWorkingSetBytes",
        RideFrameCounterMetric.PrivateCommitBytes => "privateCommitBytes",
        RideFrameCounterMetric.AllocatedBytes => "managedAllocatedBytesPerSample",
        RideFrameCounterMetric.Gen0Collections => "gen0Collections",
        RideFrameCounterMetric.Gen1Collections => "gen1Collections",
        RideFrameCounterMetric.Gen2Collections => "gen2Collections",
        RideFrameCounterMetric.VisibleTerrainChunks => "visibleTerrainChunksCached",
        RideFrameCounterMetric.VisibleVegetationChunks => "visibleVegetationChunksCached",
        RideFrameCounterMetric.TreesLoaded => "treesLoadedCached",
        RideFrameCounterMetric.AmbientActors => "ambientActorsCached",
        RideFrameCounterMetric.AiRiders => "aiRidersCached",
        RideFrameCounterMetric.ProcessCpuPercent => "processCpuPercentOfAllLogicalProcessors",
        RideFrameCounterMetric.PipelineCompilationsMesh => "pipelineCompilationsMeshCumulative",
        RideFrameCounterMetric.PipelineCompilationsSurface => "pipelineCompilationsSurfaceCumulative",
        RideFrameCounterMetric.PipelineCompilationsDraw => "pipelineCompilationsDrawCumulative",
        RideFrameCounterMetric.PipelineCompilationsSpecialization => "pipelineCompilationsSpecializationCumulative",
        RideFrameCounterMetric.RenderedFps => "godotRenderedFpsOneSecondMonitor",
        _ => metric.ToString()
    };

    private sealed class Histogram
    {
        private readonly long[] _buckets = new long[TimingBucketCount];
        private long _missing;
        private double _maximum;
        private long _count;

        public double? Percentile(double percentile)
        {
            if (_count == 0) return null;
            var target = Math.Max(1, (long)Math.Ceiling(_count * percentile));
            long cumulative = 0;
            for (var bucket = 0; bucket < _buckets.Length; bucket++)
            {
                cumulative += _buckets[bucket];
                if (cumulative >= target)
                    return bucket == _buckets.Length - 1 ? Math.Min(_maximum, 100d)
                        : Math.Min(_maximum, bucket * TimingBucketWidthMs + TimingBucketWidthMs / 2);
            }
            return _maximum;
        }

        public void Add(double? value)
        {
            if (value is not { } number || !double.IsFinite(number) || number < 0) { _missing++; return; }
            var bucket = Math.Min(TimingBucketCount - 1, (int)(number / TimingBucketWidthMs));
            _buckets[bucket]++;
            _count++;
            _maximum = Math.Max(_maximum, number);
        }

        public object Snapshot() => new
        {
            available = _count > 0,
            samples = _count,
            unavailableSamples = _missing,
            p50Ms = Percentile(.50),
            p95Ms = Percentile(.95),
            p99Ms = Percentile(.99),
            maxMs = _count == 0 ? (double?)null : _maximum,
            bucketWidthMs = TimingBucketWidthMs,
            overflowBucketAtOrAboveMs = 100d
        };

        public string Format() => _count == 0 ? $"unavailable ({_missing} missing)" :
            $"{Percentile(.50):F2}/{Percentile(.95):F2}/{Percentile(.99):F2}/{_maximum:F2}; missing={_missing}";
    }

    private sealed class Aggregate
    {
        private long _count;
        private long _missing;
        private long _minimum = long.MaxValue;
        private long _maximum = long.MinValue;
        private long _first;
        private long _last;
        private double _total;

        public string Format() => _count == 0 ? $"unavailable ({_missing} missing)" :
            $"mean={(_total / _count).ToString("F2", CultureInfo.InvariantCulture)}; first/last={_first}/{_last}; min/max={_minimum}/{_maximum}; missing={_missing}";

        public void Add(long? value)
        {
            if (value is not { } number) { _missing++; return; }
            if (_count == 0) _first = number;
            _count++;
            _last = number;
            _minimum = Math.Min(_minimum, number);
            _maximum = Math.Max(_maximum, number);
            _total += number;
        }

        public object Snapshot() => new
        {
            available = _count > 0,
            samples = _count,
            unavailableSamples = _missing,
            first = _count == 0 ? (long?)null : _first,
            last = _count == 0 ? (long?)null : _last,
            min = _count == 0 ? (long?)null : _minimum,
            mean = _count == 0 ? (double?)null : _total / _count,
            max = _count == 0 ? (long?)null : _maximum
        };
    }
}

public enum RideFrameTimingMetric
{
    WallFrameMs, RideSessionProcessMs, RenderCpuMs, RenderGpuMs,
    SceneryUpdateMs, AmbientBuildMs, AmbientUpdateMs, RiderPresentationMs, SamplingOverheadMs
}

public enum RideFrameCounterMetric
{
    DrawCalls, RenderObjects, RenderPrimitives, RenderVideoMemoryBytes,
    ProcessWorkingSetBytes, PrivateCommitBytes, AllocatedBytes,
    Gen0Collections, Gen1Collections, Gen2Collections,
    VisibleTerrainChunks, VisibleVegetationChunks, TreesLoaded, AmbientActors, AiRiders, ProcessCpuPercent,
    PipelineCompilationsMesh, PipelineCompilationsSurface, PipelineCompilationsDraw, PipelineCompilationsSpecialization,
    RenderedFps
}

[Flags]
public enum RideFramePacingSlowFrameTrigger
{
    None = 0, WallFrame = 1, RideSessionProcess = 2
}

public readonly record struct RideFramePacingSample(
    double ElapsedSeconds = 0, double RouteDistanceMeters = 0, double WallFrameMs = 0,
    double? RideSessionProcessMs = null, double? ProcessMonitorSnapshotMs = null,
    double? PhysicsProcessMonitorSnapshotMs = null, double? RenderCpuMs = null, double? RenderGpuMs = null,
    double? SceneryUpdateMs = null, double? AmbientBuildMs = null, double? AmbientUpdateMs = null, double? RiderPresentationMs = null,
    long? DrawCalls = null, long? RenderObjects = null, long? RenderPrimitives = null, long? RenderVideoMemoryBytes = null,
    long? ProcessWorkingSetBytes = null, long? PrivateCommitBytes = null, long? AllocatedBytes = null,
    int? Gen0Collections = null, int? Gen1Collections = null, int? Gen2Collections = null,
    int? VisibleTerrainChunks = null, int? VisibleVegetationChunks = null, int? TreesLoaded = null, int? AmbientActors = null, int? AiRiders = null,
    double? SceneCountersAgeMs = null, long? ProcessCpuPercent = null, double? SamplingOverheadMs = null,
    long? PipelineCompilationsMesh = null, long? PipelineCompilationsSurface = null,
    long? PipelineCompilationsDraw = null, long? PipelineCompilationsSpecialization = null, long? RenderedFps = null,
    bool PerformanceCountersFresh = true, double? PerformanceCountersAgeMs = null,
    bool ProcessMetricsFresh = true, double? ProcessMetricsAgeMs = null, bool SceneCountersFresh = true);

public readonly record struct RideFramePacingPerformanceSnapshot(
    double? ProcessMonitorSnapshotMs = null, double? PhysicsProcessMonitorSnapshotMs = null,
    double? RenderCpuMs = null, double? RenderGpuMs = null,
    long? DrawCalls = null, long? RenderObjects = null, long? RenderPrimitives = null,
    long? RenderVideoMemoryBytes = null, long? PipelineCompilationsMesh = null,
    long? PipelineCompilationsSurface = null, long? PipelineCompilationsDraw = null,
    long? PipelineCompilationsSpecialization = null, long? RenderedFps = null);

public readonly record struct RideFramePacingLongFrame(RideFramePacingSlowFrameTrigger Triggers, RideFramePacingSample Sample);
