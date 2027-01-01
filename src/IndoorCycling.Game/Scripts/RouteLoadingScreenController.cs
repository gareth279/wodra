using Godot;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

/// <summary>Responsive, cancellable transition shown while a route becomes playable.</summary>
public partial class RouteLoadingScreenController : Control
{
	private Label? _routeName;
	private Label? _routeMetadata;
	private Label? _trainerStatus;
	private Label? _stageLabel;
	private Label? _errorLabel;
	private RouteElevationPreview? _routePreview;
	private ProgressBar? _activity;
	private Button? _cancelButton;
	private CancellationTokenSource? _cancellation;
	private string? _routeId;
	private string _stage = "";
	private string _worstFrameStage = "";
	private long _startedAt;
	private long _stageStartedAt;
	private long _lastFrameAt;
	private double _worstFrameMilliseconds;
	private long _peakWorkingSetBytes;
	private bool _firstFramePending;
	private bool _finished;
	public event Action? BackRequested;
	public bool HasFailed => _finished && _errorLabel?.Visible == true;
	public bool WasPresented { get; private set; }
	public int BeginCount { get; private set; }
	public string? LastRouteId { get; private set; }
	public string? LastError { get; private set; }
	public double LastTotalMilliseconds { get; private set; }
	public double LastWorstFrameMilliseconds { get; private set; }
	public string LastWorstFrameStage { get; private set; } = "";
	public long LastPeakWorkingSetBytes { get; private set; }

	public bool IsLoading => _cancellation is not null && !_finished;
	public bool CancellationRequested => _cancellation?.IsCancellationRequested == true;
	public CancellationToken CancellationToken => _cancellation?.Token ?? CancellationToken.None;
	public string? CurrentRouteId => _routeId;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		BuildScreen();
		Hide();
	}

	public void Begin(RouteDefinition route)
	{
		if (_cancellation is not null && !_finished)
			throw new InvalidOperationException("A route load is already in progress.");
		_cancellation?.Dispose();
		_cancellation = new CancellationTokenSource();
		_routeId = route.Id;
		LastRouteId = route.Id;
		BeginCount++;
		WasPresented = false;
		LastError = null;
		_startedAt = Stopwatch.GetTimestamp();
		_stageStartedAt = 0;
		_lastFrameAt = 0;
		_worstFrameMilliseconds = 0;
		_worstFrameStage = "";
		_peakWorkingSetBytes = ReadWorkingSetBytes();
		_stage = "";
		_finished = false;
		_firstFramePending = true;
		if (_routeName is not null) _routeName.Text = route.Name;
		if (_routeMetadata is not null)
			_routeMetadata.Text = $"{route.DistanceMeters / 1000:0.00} km  ·  {route.TotalAscentMeters:0} m ascent  ·  {route.RouteType}";
		if (_routePreview is not null)
		{
			_routePreview.Route = route;
			_routePreview.ShowRoute = true;
			_routePreview.QueueRedraw();
		}
		if (_errorLabel is not null) _errorLabel.Hide();
		if (_cancelButton is not null) _cancelButton.Disabled = false;
		if (_activity is not null) _activity.Indeterminate = true;
		SetStage("Preparing route data");
		Show();
		MoveToFront();
		GameLogger.Log("route_loading_started", new { routeId = route.Id, routeName = route.Name,
			startedAtUtc = DateTimeOffset.UtcNow });
	}

	public async Task WaitUntilPresentedAsync()
	{
		if (!_firstFramePending || !IsInsideTree()) return;
		if (IsHeadlessRuntime) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		else await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		if (!_firstFramePending || _finished) return;
		_firstFramePending = false;
		WasPresented = true;
		GameLogger.Log("route_loading_screen_presented", new
		{
			routeId = _routeId,
			millisecondsSinceStartClick = ElapsedMilliseconds(_startedAt),
			workingSetBytes = ReadWorkingSetBytes()
		});
	}

	public void SetStage(string stage)
	{
		if (string.IsNullOrWhiteSpace(stage) || string.Equals(_stage, stage, StringComparison.Ordinal)) return;
		var now = Stopwatch.GetTimestamp();
		if (_stageStartedAt != 0)
			GameLogger.Log("route_loading_stage_completed", new
			{
				routeId = _routeId,
				stage = _stage,
				durationMilliseconds = Stopwatch.GetElapsedTime(_stageStartedAt, now).TotalMilliseconds
			});
		_stage = stage;
		_stageStartedAt = now;
		if (_stageLabel is not null) _stageLabel.Text = stage;
		GameLogger.Log("route_loading_stage_started", new
		{
			routeId = _routeId,
			stage,
			millisecondsSinceStartClick = ElapsedMilliseconds(_startedAt)
		});
	}

	public void SetTrainerStatus(string status)
	{
		if (_trainerStatus is not null) _trainerStatus.Text = status;
	}

	public void Complete() => Finish("ready", null);

	public void Fail(string message)
	{
		if (_finished) return;
		_finished = true;
		if (_stageStartedAt != 0)
			GameLogger.Log("route_loading_stage_completed", new
			{
				routeId = _routeId,
				stage = _stage,
				durationMilliseconds = Stopwatch.GetElapsedTime(_stageStartedAt).TotalMilliseconds
			});
		_peakWorkingSetBytes = Math.Max(_peakWorkingSetBytes, ReadWorkingSetBytes());
		GameLogger.Log("route_loading_finished", new
		{
			routeId = _routeId,
			result = "failed",
			error = message,
			totalMilliseconds = ElapsedMilliseconds(_startedAt),
			peakWorkingSetBytes = _peakWorkingSetBytes,
			worstFrameMilliseconds = _worstFrameMilliseconds,
			worstFrameStage = _worstFrameStage
		});
		LastError = message;
		LastTotalMilliseconds = ElapsedMilliseconds(_startedAt);
		LastWorstFrameMilliseconds = _worstFrameMilliseconds;
		LastWorstFrameStage = _worstFrameStage;
		LastPeakWorkingSetBytes = _peakWorkingSetBytes;
		_cancellation?.Dispose();
		_cancellation = null;
		if (_stageLabel is not null) _stageLabel.Text = "The route could not be loaded";
		if (_errorLabel is not null) { _errorLabel.Text = message; _errorLabel.Show(); }
		if (_cancelButton is not null) { _cancelButton.Text = "Back to route selection"; _cancelButton.Disabled = false; }
	}

	public void Dismiss()
	{
		if (IsLoading) Finish("aborted", null);
		else Hide();
	}

	public void Cancel()
	{
		if (!IsLoading || CancellationRequested) return;
		_cancellation?.Cancel();
		if (_stageLabel is not null) _stageLabel.Text = "Returning to route selection…";
		if (_cancelButton is not null) _cancelButton.Disabled = true;
		GameLogger.Log("route_loading_cancel_requested", new { routeId = _routeId,
			millisecondsSinceStartClick = ElapsedMilliseconds(_startedAt) });
	}

	public override void _Process(double delta)
	{
		if (!IsLoading || _startedAt == 0) return;
		var now = Stopwatch.GetTimestamp();
		if (_lastFrameAt != 0)
		{
			var frameMilliseconds = Stopwatch.GetElapsedTime(_lastFrameAt, now).TotalMilliseconds;
			if (frameMilliseconds > _worstFrameMilliseconds)
			{
				_worstFrameMilliseconds = frameMilliseconds;
				_worstFrameStage = _stage;
			}
		}
		_lastFrameAt = now;
		_peakWorkingSetBytes = Math.Max(_peakWorkingSetBytes, ReadWorkingSetBytes());
	}

	public override void _Notification(int what)
	{
		if (what == NotificationResized) FitPanel();
	}

	private void Finish(string result, string? error)
	{
		if (_finished) return;
		_finished = true;
		if (_stageStartedAt != 0)
			GameLogger.Log("route_loading_stage_completed", new
			{
				routeId = _routeId,
				stage = _stage,
				durationMilliseconds = Stopwatch.GetElapsedTime(_stageStartedAt).TotalMilliseconds
			});
		_peakWorkingSetBytes = Math.Max(_peakWorkingSetBytes, ReadWorkingSetBytes());
		GameLogger.Log("route_loading_finished", new
		{
			routeId = _routeId,
			result,
			error,
			totalMilliseconds = ElapsedMilliseconds(_startedAt),
			peakWorkingSetBytes = _peakWorkingSetBytes,
			worstFrameMilliseconds = _worstFrameMilliseconds,
			worstFrameStage = _worstFrameStage
		});
		LastError = error;
		LastTotalMilliseconds = ElapsedMilliseconds(_startedAt);
		LastWorstFrameMilliseconds = _worstFrameMilliseconds;
		LastWorstFrameStage = _worstFrameStage;
		LastPeakWorkingSetBytes = _peakWorkingSetBytes;
		Hide();
		_cancellation?.Dispose();
		_cancellation = null;
		_routeId = null;
	}

	private void BuildScreen()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		var scrim = new ColorRect
		{
			Name = "LoadingScrim",
			Color = new Color(.008f, .015f, .018f, .88f),
			MouseFilter = MouseFilterEnum.Stop
		};
		scrim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(scrim);

		var panel = new PanelContainer { Name = "LoadingPanel", MouseFilter = MouseFilterEnum.Stop };
		var style = new StyleBoxFlat
		{
			BgColor = new Color(.055f, .068f, .075f, .98f),
			BorderColor = new Color(.68f, .51f, .31f, .78f),
			BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10
		};
		style.ContentMarginLeft = style.ContentMarginRight = 20;
		style.ContentMarginTop = style.ContentMarginBottom = 16;
		panel.AddThemeStyleboxOverride("panel", style);
		AddChild(panel);

		var margin = new MarginContainer { Name = "LoadingMargin" };
		panel.AddChild(margin);
		var scroll = new ScrollContainer
		{
			Name = "LoadingScroll",
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		margin.AddChild(scroll);
		var layout = new VBoxContainer { Name = "LoadingLayout", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		layout.AddThemeConstantOverride("separation", 10);
		scroll.AddChild(layout);

		var title = new Label { Text = "Preparing your ride", HorizontalAlignment = HorizontalAlignment.Center };
		title.AddThemeFontSizeOverride("font_size", 24);
		layout.AddChild(title);
		_routeName = new Label { Name = "RouteName", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		_routeName.AddThemeFontSizeOverride("font_size", 20);
		layout.AddChild(_routeName);
		_routeMetadata = new Label { Name = "RouteMetadata", HorizontalAlignment = HorizontalAlignment.Center };
		layout.AddChild(_routeMetadata);
		_trainerStatus = new Label { Name = "TrainerStatus", Text = "Checking trainer connection…",
			HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		layout.AddChild(_trainerStatus);
		_routePreview = new RouteElevationPreview
		{
			Name = "RoutePreview",
			ShowRoute = true,
			CustomMinimumSize = new Vector2(0, 190),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		layout.AddChild(_routePreview);
		_stageLabel = new Label { Name = "LoadingStage", Text = "Preparing route data", HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart };
		layout.AddChild(_stageLabel);
		_activity = new ProgressBar
		{
			Name = "LoadingActivity",
			Indeterminate = true,
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(0, 14),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		layout.AddChild(_activity);
		_errorLabel = new Label { Name = "LoadingError", Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center };
		layout.AddChild(_errorLabel);
		var spacer = new Control { CustomMinimumSize = new Vector2(0, 2) };
		layout.AddChild(spacer);
		_cancelButton = new Button { Name = "CancelRouteLoad", Text = "Back to route selection", CustomMinimumSize = new Vector2(0, 40) };
		_cancelButton.Pressed += () =>
		{
			if (IsLoading) Cancel();
			else { Hide(); BackRequested?.Invoke(); }
		};
		layout.AddChild(_cancelButton);
		FitPanel();
	}

	private void FitPanel()
	{
		var size = GetViewportRect().Size;
		var width = Math.Min(690, Math.Max(1, size.X - 28));
		var height = Math.Min(590, Math.Max(1, size.Y - 28));
		if (GetNodeOrNull<PanelContainer>("LoadingPanel") is { } panel)
		{
			panel.CustomMinimumSize = new Vector2(width, height);
			panel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
			panel.OffsetLeft = -width / 2;
			panel.OffsetRight = width / 2;
			panel.OffsetTop = -height / 2;
			panel.OffsetBottom = height / 2;
		}
	}

	private static long ReadWorkingSetBytes()
	{
		try
		{
			using var process = Process.GetCurrentProcess();
			return process.WorkingSet64;
		}
		catch { return 0; }
	}

	private static bool IsHeadlessRuntime => RenderingServer.GetCurrentRenderingDriverName()
		.Contains("headless", StringComparison.OrdinalIgnoreCase)
		|| RenderingServer.GetCurrentRenderingDriverName().Contains("dummy", StringComparison.OrdinalIgnoreCase)
		|| DisplayServer.GetName().Contains("headless", StringComparison.OrdinalIgnoreCase);

	private static double ElapsedMilliseconds(long start) => start == 0
		? 0 : Stopwatch.GetElapsedTime(start).TotalMilliseconds;
}
