using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using IndoorCycling.Trainer.Abstractions;
using IndoorCycling.Trainer.Models;
using IndoorCycling.Trainer.Windows;

/// <summary>Owns the selected trainer for the full application session, including ride transitions.</summary>
public partial class DeviceConnectionPanelController : Control
{
	/// <summary>Optional device factories let the production RideScreen run against deterministic fake devices in scene tests.</summary>
	internal Func<WindowsBleTrainerClient>? TrainerClientFactoryForTesting { get; set; }
	internal Func<WindowsBleHeartRateClient>? HeartRateClientFactoryForTesting { get; set; }
	internal Func<EliteSterzoSmartClient>? SteeringClientFactoryForTesting { get; set; }
	internal Func<long, CancellationToken, Task>? AntConnectionForTesting { get; set; }
	internal TrainerProtocolPreference? ProtocolPreferenceForTesting { get; set; }
	internal Func<string>? AntNetworkStatusForTesting { get; set; }
	internal Func<string>? AntNetworkKeyForTesting { get; set; }
	internal Action<string>? AntNetworkKeySaveForTesting { get; set; }
	internal Action? AntNetworkKeyClearForTesting { get; set; }
	internal Func<Task>? AntNetworkInitializeForTesting { get; set; }
	internal bool HasDeviceFactoriesForTesting => TrainerClientFactoryForTesting is not null ||
		HeartRateClientFactoryForTesting is not null || SteeringClientFactoryForTesting is not null;
	internal TimeSpan DeviceReleaseWaitTimeoutForTesting { get; set; } = TimeSpan.FromSeconds(10);
	internal Button HeartRateActionForTesting => _heartRateAction!;
	internal Button SteeringActionForTesting => _steeringAction!;
	internal Button AlternativeProtocolButtonForTesting => _alternativeProtocolButton!;
	internal AntNetworkSetupPanel AntSetupPanelForTesting => _antSetupPanel!;
	internal OptionButton ProtocolPreferenceOptionForTesting => _protocolPreferenceOption!;

	private WindowsBleTrainerClient CreateTrainerClient() => TrainerClientFactoryForTesting?.Invoke() ?? new WindowsBleTrainerClient();
	private WindowsBleHeartRateClient CreateHeartRateClient() => HeartRateClientFactoryForTesting?.Invoke() ?? new WindowsBleHeartRateClient();
	private EliteSterzoSmartClient CreateSteeringClient() => SteeringClientFactoryForTesting?.Invoke() ?? new EliteSterzoSmartClient();

	private const int MaximumAutomaticReconnects = TrainerRecoveryPolicy.MaximumAutomaticAttempts;
	private readonly TrainerConnectionState _connectionState = new();
	private WindowsBleTrainerClient? _realTrainerClient;
	private AntFeCTrainerClient? _antTrainerClient;
	private RideSessionNode? _rideSessionNode;
	private Control? _hudController;
	private Control? _startPanel;
	private RouteSelectionPanelController? _routeSelectionPanel;
	private Label? _overallStatusLabel;
	private Label? _trainerNameLabel;
	private Label? _protocolStatusLabel;
	private Label? _capabilitiesLabel;
	private Label? _powerStatusLabel;
	private Label? _cadenceStatusLabel;
	private Label? _diagnosticsLabel;
	private Button? _exportDiagnosticsButton;
	private Label? _exportDiagnosticsStatus;
	private VBoxContainer? _connectionDetails;
	private AntNetworkSetupPanel? _antSetupPanel;
	private Button? _alternativeProtocolButton;
	private RideMenuPanelController? _rideMenuPanel;
	private GridContainer? _peripheralCards;
	private Label? _trainerCardName;
	private Label? _trainerCardStatus;
	private Label? _heartRateName;
	private Label? _heartRateStatus;
	private Button? _heartRateAction;
	private OptionButton? _heartRatePicker;
	private Label? _steeringName;
	private Label? _steeringStatus;
	private Button? _steeringAction;
	private OptionButton? _heartRateProtocolOption;
	private OptionButton? _steeringProtocolOption;
	private OptionButton? _steeringPicker;
	private OptionButton? _steeringDeviceTypeOption;
	private Button? _steeringCenterAction;
	private WindowsBleHeartRateClient? _heartRateClient;
	private EliteSterzoSmartClient? _steeringClient;
	private BleDiscoveredDevice[] _heartRateDiscovered = [];
	private BleDiscoveredDevice[] _steeringDiscovered = [];
	private BleDiscoveredDevice? _selectedSteeringDevice;
	private CancellationTokenSource? _heartRateScanCancellation;
	private CancellationTokenSource? _steeringScanCancellation;
	private CancellationTokenSource? _heartRateConnectionCancellation;
	private CancellationTokenSource? _steeringConnectionCancellation;
	private bool _heartRateScanInProgress;
	private bool _steeringScanInProgress;
	private Task? _steeringReconnectTask;
	private CancellationTokenSource? _steeringReconnectCancellation;
	private bool _intentionalSteeringDisconnect;
	private float _steeringCenterOffset;
	private bool _steeringStaleReconnectAttempted;
	private PanelContainer? _connectionPanel;
	private OptionButton? _trainerPicker;
	private OptionButton? _protocolPreferenceOption;
	private Button? _connectButton;
	private Button? _cancelButton;
	private Button? _disconnectButton;
	private Button? _changeTrainerButton;
	private Button? _continueButton;
	private Button? _diagnosticsButton;
	private BleDiscoveredDevice[] _discovered = [];
	private AntFeCDeviceIdentity[] _antDiscovered = [];
	private readonly Dictionary<AntFeCDeviceIdentity, (ushort? ManufacturerId, ushort? ProductId)> _antDeviceInfo = [];
	private BleDiscoveredDevice? _selectedTrainer;
	private CancellationTokenSource? _attemptCancellation;
	private Task? _attemptTask;
	private CancellationTokenSource? _recoveryCancellation;
	private Task? _recoveryTask;
	private Action? _disconnectedHandler;
	private Action<object>? _trainerDebugEventHandler;
	private Action? _antDisconnectedHandler;
	private bool _attemptInProgress;
	private bool _attemptUsingAnt;
	private bool _intentionalDisconnect;
	private bool _awaitingDeviceChoice;
	private bool _awaitingAntDeviceChoice;
	private bool _startupDiscoveryAttempted;
	private bool _testModeTransitionInProgress;
	private double _telemetryRefreshSeconds;
	private bool _deviceScreenVisible;

	// Read-only presentation values for the launch screen. These are derived from
	// the existing connection state and device clients; they do not own state or
	// alter discovery, readiness, or reconnect behaviour.
	public string PreRideTrainerName => GameBootstrap.TrainerClient is IndoorCycling.Trainer.Implementations.FakeTrainerClient
		? "Dummy trainer" : _awaitingDeviceChoice || _awaitingAntDeviceChoice
			? "Choose a trainer" : _trainerNameLabel?.Text ?? _trainerCardName?.Text ?? "Trainer";
	public string PreRideTrainerStatus => GameBootstrap.TrainerClient is IndoorCycling.Trainer.Implementations.FakeTrainerClient
		? "Test mode active" : _recoveryTask is not null ? "Reconnecting…" : _connectionState.Phase switch
		{
			TrainerConnectionPhase.Scanning => "Searching for trainer…",
			TrainerConnectionPhase.Connecting => "Connecting…",
			TrainerConnectionPhase.SettingUp => "Setting up controls…",
			TrainerConnectionPhase.Ready => "Connected and ready",
			TrainerConnectionPhase.Idle when _awaitingDeviceChoice || _awaitingAntDeviceChoice => "Choose a trainer in Devices",
			TrainerConnectionPhase.NoTrainer => "No trainer found · retry in Devices",
			TrainerConnectionPhase.Failed => "Connection needs attention · retry in Devices",
			TrainerConnectionPhase.Disconnected => "Disconnected · recovery may be in progress",
			TrainerConnectionPhase.Demo => "Test mode active",
			_ => "Not connected · connect in Devices"
		};
	public string PreRideHeartRateName => _heartRateClient?.IsConnected == true
		? _heartRateClient.ConnectedDeviceName ?? _heartRateName?.Text ?? "Heart-rate monitor"
		: _heartRateName?.Text is { Length: > 0 } heartRateName && heartRateName != "No monitor selected"
			? heartRateName : "Heart rate";
	public string PreRideHeartRateStatus => _heartRateStatus?.Text ?? "Optional · not connected";
	public string PreRideSteeringName => _steeringClient?.IsConnected == true
		? _steeringClient.ConnectedDeviceName ?? _steeringName?.Text ?? "Steering controller"
		: _steeringName?.Text is { Length: > 0 } steeringName ? steeringName : "Steering";
	public string PreRideSteeringStatus => _steeringStatus?.Text ?? "Optional · not connected";

	public override void _Ready()
	{
		if (GameBootstrap.UserDataIsolationRejected || GameBootstrap.PackagedXcAssetsSmokeMode) return;
		_trainerDebugEventHandler = evt => GameLogger.Log("trainer_event", evt);
		_rideSessionNode = GetNodeOrNull<RideSessionNode>("../RideSessionNode");
		_hudController = GetNodeOrNull<Control>("../HudController");
		_startPanel = GetNodeOrNull<Control>("../StartPanel");
		_routeSelectionPanel = GetNodeOrNull<RouteSelectionPanelController>("../RouteSelectionPanel");
		_rideMenuPanel = GetNodeOrNull<RideMenuPanelController>("../RideMenuPanel");
		_connectionPanel = GetNodeOrNull<PanelContainer>("PanelContainer");
		var backdrop = GetNode<ColorRect>("ColorRect");
		backdrop.AnchorLeft = 0; backdrop.AnchorTop = 0; backdrop.AnchorRight = 1; backdrop.AnchorBottom = 1;
		backdrop.OffsetLeft = 0; backdrop.OffsetTop = 0; backdrop.OffsetRight = 0; backdrop.OffsetBottom = 0;
		backdrop.Color = new Color(0, 0, 0, 0.48f);
		backdrop.MouseFilter = Control.MouseFilterEnum.Stop;
		_overallStatusLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/OverallStatusLabel");
		_trainerNameLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/TrainerNameLabel");
		_protocolStatusLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/ProtocolStatusLabel");
		_capabilitiesLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/CapabilitiesLabel");
		_powerStatusLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/ReadingsRow/PowerCard/MarginContainer/PowerVBox/PowerStatusLabel");
		_cadenceStatusLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/ReadingsRow/CadenceCard/MarginContainer/CadenceVBox/CadenceStatusLabel");
		_trainerPicker = GetNode<OptionButton>("PanelContainer/MarginContainer/VBoxContainer/TrainerPicker");
		_protocolPreferenceOption = GetNode<OptionButton>("PanelContainer/MarginContainer/VBoxContainer/ProtocolPreferenceOption");
		_protocolPreferenceOption.AddItem("Auto", (int)TrainerProtocolPreference.Auto);
		_protocolPreferenceOption.AddItem("Bluetooth", (int)TrainerProtocolPreference.BluetoothFtms);
		_protocolPreferenceOption.AddItem("ANT+", (int)TrainerProtocolPreference.AntFeC);
		_protocolPreferenceOption.Select((int)GameBootstrap.Settings.Trainer.ProtocolPreference);
		_protocolPreferenceOption.ItemSelected += OnProtocolPreferenceSelected;
		_diagnosticsLabel = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/DiagnosticsLabel");
		_connectButton = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/ActionsRow/ConnectButton");
		_cancelButton = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/ActionsRow/CancelButton");
		_disconnectButton = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/ActionsRow/DisconnectButton");
		_changeTrainerButton = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/ActionsRow/ChangeTrainerButton");
		GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/ActionsRow/BackButton").Pressed += OnBackPressed;
		_continueButton = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/ActionsRow/ContinueButton");
		_diagnosticsButton = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/DiagnosticsButton");
		_peripheralCards = GetNode<GridContainer>("PanelContainer/MarginContainer/VBoxContainer/GridContainer");
		_trainerCardName = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/PowerCard/MarginContainer/VBoxContainer/DeviceLabel");
		_trainerCardStatus = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/PowerCard/MarginContainer/VBoxContainer/StatusLabel");
		_heartRateName = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard/MarginContainer/VBoxContainer/DeviceLabel");
		_heartRateStatus = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard/MarginContainer/VBoxContainer/StatusLabel");
		_heartRateAction = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard/MarginContainer/VBoxContainer/ActionButton");
		_heartRatePicker = new OptionButton { Name = "HeartRatePicker", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
		GetNode<VBoxContainer>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard/MarginContainer/VBoxContainer").AddChild(_heartRatePicker);
		_steeringName = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard/MarginContainer/VBoxContainer/DeviceLabel");
		_steeringStatus = GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard/MarginContainer/VBoxContainer/StatusLabel");
		_steeringAction = GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard/MarginContainer/VBoxContainer/ActionButton");
		GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/PowerCard/MarginContainer/VBoxContainer/TitleLabel").Text = "Trainer";
		GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard/MarginContainer/VBoxContainer/TitleLabel").Text = "Controller";
		GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard/MarginContainer/VBoxContainer/TitleLabel").Text = "Heart rate";
		GetNode<Button>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/PowerCard/MarginContainer/VBoxContainer/ActionButton").Hide();
		foreach (var cardLabel in new[] { _trainerCardName, _trainerCardStatus, _heartRateName, _heartRateStatus, _steeringName, _steeringStatus })
			if (cardLabel is not null) cardLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_peripheralCards.Visible = true;
		GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/CadenceCard").Hide();
		GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/ControlCard").Hide();
		GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/ReadingsRow").Hide();
		_trainerNameLabel.Hide();
		_protocolStatusLabel.Hide();
		_capabilitiesLabel.Hide();
		_heartRateAction.Text = "Find monitor";
		_heartRateAction.Pressed += OnHeartRateActionPressed;
		_heartRateProtocolOption = CreatePeripheralPreference("HeartRateProtocolPreference",
			GameBootstrap.Settings.OptionalDeviceProtocols.HeartRate, DeviceProtocolCategory.HeartRate, OnHeartRateProtocolSelected);
		_steeringProtocolOption = CreatePeripheralPreference("SteeringProtocolPreference",
			GameBootstrap.Settings.OptionalDeviceProtocols.Steering, DeviceProtocolCategory.Steering, OnSteeringProtocolSelected);
		_steeringDeviceTypeOption = new OptionButton { Name = "ControllerDeviceType", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_steeringDeviceTypeOption.AddItem("Auto-detect supported devices", (int)ControllerDeviceTypePreference.AutoDetect);
		_steeringDeviceTypeOption.AddItem("Elite Sterzo Smart", (int)ControllerDeviceTypePreference.EliteSterzoSmart);
		_steeringDeviceTypeOption.Select((int)GameBootstrap.Settings.ControllerDeviceType);
		_steeringDeviceTypeOption.ItemSelected += OnControllerDeviceTypeSelected;
		var trainerCard = GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/PowerCard");
		var trainerContents = GetNode<VBoxContainer>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/PowerCard/MarginContainer/VBoxContainer");
		var heartRateContents = GetNode<VBoxContainer>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard/MarginContainer/VBoxContainer");
		var steeringContents = GetNode<VBoxContainer>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard/MarginContainer/VBoxContainer");
		trainerContents.AddChild(new Label { Text = "Protocol preference" });
		GetNode("PanelContainer/MarginContainer/VBoxContainer/ProtocolPreferenceOption").Reparent(trainerContents);
		GetNode("PanelContainer/MarginContainer/VBoxContainer/TrainerPicker").Reparent(trainerContents);
		var trainerActions = new HBoxContainer { Name = "TrainerActions" };
		trainerContents.AddChild(trainerActions);
		foreach (var button in new[] { _connectButton, _cancelButton, _disconnectButton, _changeTrainerButton })
			button!.Reparent(trainerActions);
		heartRateContents.AddChild(new Label { Text = "Protocol preference" });
		heartRateContents.AddChild(_heartRateProtocolOption);
		steeringContents.AddChild(new Label { Text = "Protocol preference" });
		steeringContents.AddChild(_steeringProtocolOption);
		steeringContents.AddChild(new Label { Text = "Device type" });
		steeringContents.AddChild(_steeringDeviceTypeOption);
		steeringContents.AddChild(new Label { Text = "Auto-detect currently supports Elite Sterzo Smart", AutowrapMode = TextServer.AutowrapMode.WordSmart });
		_steeringPicker = new OptionButton { Name = "SteeringDevicePicker", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
		steeringContents.AddChild(_steeringPicker);
		_steeringCenterAction = new Button { Name = "SteeringCenterButton", Text = "Set current position as centre", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
		_steeringCenterAction.Pressed += () =>
		{
			if (_steeringClient?.LatestAngle is { } current) { _steeringCenterOffset = current; _steeringStatus!.Text = "Centre set · move the steering unit to test"; }
		};
		steeringContents.AddChild(_steeringCenterAction);
		_steeringAction.Pressed += OnSteeringActionPressed;
		GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard").CustomMinimumSize = new Vector2(250, 190);
		GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard").CustomMinimumSize = new Vector2(250, 190);
		trainerCard.CustomMinimumSize = new Vector2(250, 230);
		foreach (var card in new[] { trainerCard, GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard"), GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard") })
		{
			card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			card.AddThemeConstantOverride("h_separation", 10);
			card.AddThemeConstantOverride("v_separation", 10);
			if (card.GetNodeOrNull<MarginContainer>("MarginContainer") is { } margins)
			{
				margins.AddThemeConstantOverride("margin_left", 16);
				margins.AddThemeConstantOverride("margin_right", 16);
				margins.AddThemeConstantOverride("margin_top", 14);
				margins.AddThemeConstantOverride("margin_bottom", 14);
			}
			foreach (var control in card.FindChildren("*", "Control", true, false).OfType<Control>())
				control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		}
		_peripheralCards.MoveChild(GetNode("PanelContainer/MarginContainer/VBoxContainer/GridContainer/HeartRateCard"), 1);
		_peripheralCards.MoveChild(GetNode("PanelContainer/MarginContainer/VBoxContainer/GridContainer/SteeringCard"), 2);
		GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/SubtitleLabel").Hide();
		GetNode<Label>("PanelContainer/MarginContainer/VBoxContainer/ProtocolPreferenceLabel").Hide();
		GetNode<Control>("PanelContainer/MarginContainer/VBoxContainer/HBoxContainer").Hide();
		_steeringName.Text = "Elite Sterzo Smart";
		_steeringStatus.Text = "Disconnected · optional";
		_steeringAction.Text = "Connect";
		_steeringAction.Disabled = false;
		MakeConnectionDetailsScrollable();
		_antSetupPanel = new AntNetworkSetupPanel
		{
			Name = "AntNetworkSetup",
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			IsConfigurationInUse = IsAntConfigurationInUse,
			StatusForTesting = GetAntNetworkStatus,
			LoadForTesting = AntNetworkKeyForTesting,
			SaveForTesting = AntNetworkKeySaveForTesting,
			ClearForTesting = AntNetworkKeyClearForTesting,
			InitializeForTesting = AntNetworkInitializeForTesting
		};
		_connectionDetails?.AddChild(new HSeparator());
		_connectionDetails?.AddChild(new Label { Text = "ANT+ receiver and network", HorizontalAlignment = HorizontalAlignment.Center });
		_connectionDetails?.AddChild(_antSetupPanel);
		_alternativeProtocolButton = new Button { Name = "AlternativeProtocolButton", Text = "Try ANT+ FE-C", Visible = false };
		_alternativeProtocolButton.Pressed += OnAlternativeProtocolPressed;
		_connectionDetails?.AddChild(_alternativeProtocolButton);
		Resized += FitConnectionPanel;
		FitConnectionPanel();
		_connectButton.Pressed += OnConnectPressed;
		_cancelButton.Pressed += OnCancelPressed;
		_disconnectButton.Pressed += () => _ = DisconnectTrainerAsync();
		_changeTrainerButton.Pressed += OnChangeTrainerPressed;
		_continueButton.Pressed += OnContinuePressed;
		_diagnosticsButton.Pressed += ToggleDiagnostics;
		_exportDiagnosticsButton = new Button { Name = "ExportDiagnosticsButton", Text = "Session diagnostics" };
		_exportDiagnosticsButton.Pressed += () => GetNodeOrNull<DiagnosticPanelController>("../DiagnosticPanel")?.OpenFor(this);
		var diagnosticsParent = _diagnosticsButton.GetParent();
		diagnosticsParent.AddChild(_exportDiagnosticsButton);
		diagnosticsParent.MoveChild(_exportDiagnosticsButton, _diagnosticsLabel.GetIndex());
		_exportDiagnosticsStatus = new Label { Name = "ExportDiagnosticsStatus", AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
		diagnosticsParent.AddChild(_exportDiagnosticsStatus);
		diagnosticsParent.MoveChild(_exportDiagnosticsStatus, _exportDiagnosticsButton.GetIndex() + 1);
		_diagnosticsLabel.Hide();
		_trainerPicker.Hide();
		Hide();
		VisibilityChanged += OnDeviceScreenVisibilityChanged;
		ResetUi();
	}

	private void OnProtocolPreferenceSelected(long selectedIndex)
	{
		if (_protocolPreferenceOption is null || _attemptInProgress || _connectionState.Phase == TrainerConnectionPhase.Ready) return;
		var selected = (TrainerProtocolPreference)_protocolPreferenceOption.GetItemId((int)selectedIndex);
		if (!Enum.IsDefined(selected)) return;
		_awaitingDeviceChoice = false;
		_awaitingAntDeviceChoice = false;
		_discovered = [];
		_antDiscovered = [];
		_trainerPicker!.Clear();
		_trainerPicker.Hide();
		GameBootstrap.Settings.Trainer.ProtocolPreference = selected;
		GameLogger.Log("trainer_protocol_preference_changed", new { preferredProtocol = selected.ToString(), activeProtocol = GetActiveTrainerProtocol() });
		try { GameBootstrap.Settings.Save(); }
		catch (Exception ex) { GameLogger.Log("trainer_preference_save_failed", new { message = ex.Message }); }
		_protocolStatusLabel!.Text = $"{ProtocolPreferenceLabel(selected)} · Not connected";
		if (selected == TrainerProtocolPreference.AntFeC)
		{
			var keyStatus = GetAntNetworkStatus();
			_overallStatusLabel!.Text = keyStatus == "Configured"
				? "ANT+ FE-C selected. Requires an ANTUSB-m receiver with its Windows driver and a nearby awake FE-C trainer. Check receiver/network setup before scanning."
				: $"ANT+ FE-C is selected, but its network key is not ready ({keyStatus}). Configure the key, use an ANTUSB-m receiver with its Windows driver, and wake a compatible FE-C trainer nearby.";
			_trainerNameLabel!.Text = "ANT+ trainer not connected";
			_connectButton!.Text = "Connect trainer";
			_connectionState.SetPhase(_connectionState.AttemptId, TrainerConnectionPhase.Idle);
			_connectButton.Disabled = false;
		}
		else
		{
			_connectionState.SetPhase(_connectionState.AttemptId, TrainerConnectionPhase.Idle);
			_overallStatusLabel!.Text = selected == TrainerProtocolPreference.Auto
				? "Auto uses the last working protocol, then checks Bluetooth before ANT+."
				: "Bluetooth FTMS selected. Connect when your trainer is ready.";
			_trainerNameLabel!.Text = "No trainer connected";
			_connectButton!.Text = "Connect trainer";
			_connectButton.Disabled = false;
		}
		RefreshAntSetupUi();
	}

	private static string ProtocolPreferenceLabel(TrainerProtocolPreference preference) => preference switch
	{
		TrainerProtocolPreference.Auto => "Auto · Bluetooth FTMS first",
		TrainerProtocolPreference.BluetoothFtms => "Bluetooth FTMS",
		TrainerProtocolPreference.AntFeC => "ANT+ FE-C",
		_ => "Unknown protocol"
	};

	private void MakeConnectionDetailsScrollable()
	{
		var column = GetNodeOrNull<VBoxContainer>("PanelContainer/MarginContainer/VBoxContainer");
		if (column is null || column.GetChildCount() < 3) return;
		var detailNodes = column.GetChildren().Take(column.GetChildCount() - 2).ToArray();
		var scroll = new ScrollContainer { Name = "ConnectionDetailsScroll", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		var details = new VBoxContainer { Name = "ConnectionDetails", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_connectionDetails = details;
		foreach (var child in detailNodes) { column.RemoveChild(child); details.AddChild(child); }
		column.AddChild(scroll);
		column.MoveChild(scroll, 0);
		scroll.AddChild(details);
	}

	public bool IsAntConfigurationInUse() =>
		(_attemptInProgress && _attemptUsingAnt) || _antTrainerClient?.IsConnected == true;

	private string GetAntNetworkStatus() => AntNetworkStatusForTesting?.Invoke() ?? AntNetworkKeyMaterial.GetStatus();

	internal void RefreshAntSetupForTesting() => RefreshAntSetupUi();

	private void RefreshAntSetupUi()
	{
		_antSetupPanel?.RefreshStatus();
	}

	private void FitConnectionPanel()
	{
		if (_connectionPanel is null || !IsInsideTree()) return;
		var viewport = GetViewportRect().Size;
		var width = Math.Min(1120, Math.Max(320, viewport.X - 32));
		var height = Math.Min(650, Math.Max(280, viewport.Y - 32));
		_connectionPanel.CustomMinimumSize = new Vector2(width, height);
		_connectionPanel.AnchorLeft = .5f; _connectionPanel.AnchorRight = .5f;
		_connectionPanel.AnchorTop = .5f; _connectionPanel.AnchorBottom = .5f;
		_connectionPanel.OffsetLeft = -width / 2 - Position.X; _connectionPanel.OffsetRight = width / 2 - Position.X;
		_connectionPanel.OffsetTop = -height / 2 - Position.Y; _connectionPanel.OffsetBottom = height / 2 - Position.Y;
		UpdateCardColumns();
	}

	public override void _Process(double delta)
	{
		UpdateCardColumns();
		UpdateHeartRateUi();
		UpdateSteeringUi();
		_telemetryRefreshSeconds += delta;
		if (_telemetryRefreshSeconds < 0.15) return;
		_telemetryRefreshSeconds = 0;
		RefreshTelemetryUi();
	}

	private void UpdateCardColumns()
	{
		if (_peripheralCards is null) return;
		var columns = DisplayServer.WindowGetSize().X < 1024 ? 1 : 3;
		if (_peripheralCards.Columns != columns) _peripheralCards.Columns = columns;
	}

	/// <summary>Starts the existing discovery flow once at launch without opening the device-management screen.</summary>
	internal bool BeginStartupDiscovery()
	{
		if (_startupDiscoveryAttempted) return false;
		_startupDiscoveryAttempted = true;

		// A mode configured before the launch screen is shown is an explicit user or
		// test choice. Do not replace it with physical discovery (especially FIT replay).
		if (GameBootstrap.Mode != GameBootstrap.SessionMode.None || GameBootstrap.TrainerClient is not null)
		{
			GameLogger.Log("trainer_startup_discovery_skipped", new { reason = "session_mode_already_configured" });
			return false;
		}
		if (_attemptInProgress || _recoveryTask is not null ||
			_connectionState.Phase == TrainerConnectionPhase.IntentionalDisconnect)
			return false;

		_attemptTask = StartDiscoveryAsync();
		return true;
	}

	/// <summary>Releases active and pending physical devices before an explicit test/replay session begins.</summary>
	internal async Task<bool> ReleasePhysicalDevicesForTestModeAsync()
	{
		if (_rideSessionNode?.IsRideActive == true || _testModeTransitionInProgress) return false;
		_testModeTransitionInProgress = true;
		_intentionalDisconnect = true;
		_attemptCancellation?.Cancel();
		_recoveryCancellation?.Cancel();
		CancelOptionalDiscovery();
		_steeringReconnectCancellation?.Cancel();
		_connectionState.Invalidate();
		using var releaseWaitTimeout = new CancellationTokenSource(DeviceReleaseWaitTimeoutForTesting);
		try
		{
			if (_attemptTask is { } attempt)
			{
				try { await attempt.WaitAsync(releaseWaitTimeout.Token); }
				catch (OperationCanceledException) when (!releaseWaitTimeout.IsCancellationRequested) { }
			}
			if (_recoveryTask is { } recovery)
			{
				try { await recovery.WaitAsync(releaseWaitTimeout.Token); }
				catch (OperationCanceledException) when (!releaseWaitTimeout.IsCancellationRequested) { }
			}
			if (_steeringReconnectTask is { } steeringReconnect)
			{
				try { await steeringReconnect.WaitAsync(releaseWaitTimeout.Token); }
				catch (OperationCanceledException) when (!releaseWaitTimeout.IsCancellationRequested) { }
			}
			// Optional-device operations are not stored as Tasks, but their existing
			// cancellation tokens make them settle promptly. Wait until their finally
			// blocks have released the clients before disconnecting them below.
			while (_attemptInProgress || _recoveryTask is not null || _steeringReconnectTask is not null ||
				_heartRateScanInProgress || _steeringScanInProgress ||
				_heartRateConnectionCancellation is not null || _steeringConnectionCancellation is not null)
			{
				releaseWaitTimeout.Token.ThrowIfCancellationRequested();
				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			}

			var bleTrainer = _realTrainerClient;
			var antTrainer = _antTrainerClient;
			await DisconnectTrainerAsync();
			if (bleTrainer?.IsConnected == true || antTrainer?.IsConnected == true)
			{
				_realTrainerClient = bleTrainer;
				_antTrainerClient = antTrainer;
				var connectedTrainer = (ITrainerClient?)bleTrainer ?? antTrainer!;
				GameBootstrap.ConfigureRealTrainerMode(connectedTrainer);
				var stillReady = bleTrainer?.IsReady == true || antTrainer?.IsReady == true;
				_connectionState.SetPhase(_connectionState.AttemptId,
					stillReady ? TrainerConnectionPhase.Ready : TrainerConnectionPhase.Failed,
					"The physical trainer did not confirm disconnection.");
				_overallStatusLabel!.Text = "The physical trainer is still connected. Test mode was not started.";
				if (stillReady) ShowReadyUi();
				else _trainerCardStatus!.Text = "Disconnect failed · retry in Devices";
				return false;
			}
			await DisconnectHeartRateAsync();
			await DisconnectSteeringAsync();
			if (_heartRateClient?.IsConnected == true || _steeringClient?.IsConnected == true)
				throw new InvalidOperationException("An optional physical device remained connected after its disconnect completed.");
			GameBootstrap.HeartRateClient = null;
			_selectedSteeringDevice = null;
			_steeringStaleReconnectAttempted = false;
			GameLogger.Log("physical_devices_released_for_test_mode", new { trainer = true, optionalDevices = true });
			return true;
		}
		catch (OperationCanceledException) when (releaseWaitTimeout.IsCancellationRequested)
		{
			GameLogger.Log("physical_device_release_wait_timed_out", new
			{
				timeoutMilliseconds = (long)DeviceReleaseWaitTimeoutForTesting.TotalMilliseconds,
				trainerAttemptPending = _attemptInProgress,
				heartRateOperationPending = _heartRateScanInProgress || _heartRateConnectionCancellation is not null,
				steeringOperationPending = _steeringScanInProgress || _steeringConnectionCancellation is not null
			});
			return false;
		}
		catch (Exception ex)
		{
			GameLogger.Log("physical_device_release_for_test_mode_failed", new { exceptionType = ex.GetType().Name, message = ex.Message });
			return false;
		}
		finally
		{
			_intentionalDisconnect = false;
			_testModeTransitionInProgress = false;
		}
	}

	/// <summary>Opening device management during a scan shows its progress without starting another scan.</summary>
	public void ShowTrainerConnectionScreen()
	{
		Show();
		if (_connectionState.Phase == TrainerConnectionPhase.Ready && (_realTrainerClient?.IsReady == true || _antTrainerClient?.IsReady == true))
		{
			ShowReadyUi();
			return;
		}
		if (_recoveryTask is not null)
		{
			_overallStatusLabel!.Text = "Trainer connection was lost. Automatic recovery is in progress.";
			_connectButton!.Text = "Retry";
			_connectButton.Disabled = true;
			return;
		}
		if (_attemptInProgress) return;
		if (_awaitingDeviceChoice || _awaitingAntDeviceChoice) return;
		if (_connectionState.Phase is TrainerConnectionPhase.NoTrainer or TrainerConnectionPhase.Failed)
		{
			_connectButton!.Disabled = false;
			_cancelButton!.Hide();
			return;
		}
		_attemptTask = StartDiscoveryAsync();
	}

	private void OnDeviceScreenVisibilityChanged()
	{
		if (_deviceScreenVisible == Visible) return;
		_deviceScreenVisible = Visible;
		if (_deviceScreenVisible)
		{
			GameLogger.Log("device_configuration_screen_opened", new
			{
				preferredTrainerProtocol = GameBootstrap.Settings.Trainer.ProtocolPreference.ToString(),
				activeTrainerProtocol = GetActiveTrainerProtocol(),
				antKeyConfigured = GetAntNetworkStatus() == "Configured"
			});
		}
		else GameLogger.Log("device_configuration_screen_closed", new { preferredTrainerProtocol = GameBootstrap.Settings.Trainer.ProtocolPreference.ToString() });
	}

	private static string GetActiveTrainerProtocol() => GameBootstrap.TrainerClient switch
	{
		AntFeCTrainerClient => "ANT+ FE-C",
		WindowsBleTrainerClient => "Bluetooth FTMS",
		IndoorCycling.Trainer.Implementations.FakeTrainerClient => "Dummy",
		null => "None",
		_ => "Other"
	};

	private void ResetUi()
	{
		_overallStatusLabel!.Text = "Connect your trainer to begin.";
		_trainerNameLabel!.Text = "No trainer connected";
		_trainerCardName!.Text = "No trainer connected";
		_trainerCardStatus!.Text = "Not connected";
		_heartRateName!.Text = "No monitor selected";
		_heartRateStatus!.Text = "Optional · does not affect trainer readiness";
		_protocolStatusLabel!.Text = $"{ProtocolPreferenceLabel(GameBootstrap.Settings.Trainer.ProtocolPreference)} · Not connected";
		_capabilitiesLabel!.Text = "Trainer capabilities · not connected";
		_powerStatusLabel!.Text = "Waiting for connection";
		_cadenceStatusLabel!.Text = "Waiting for connection";
		_trainerPicker!.Clear();
		_trainerPicker.Hide();
		_connectButton!.Text = "Connect trainer";
		_connectButton.Show();
		_connectButton.Disabled = false;
		_protocolPreferenceOption!.Disabled = false;
		_cancelButton!.Hide();
		_disconnectButton!.Disabled = true;
		_disconnectButton.Hide();
		_changeTrainerButton!.Hide();
		_changeTrainerButton!.Disabled = false;
		_continueButton!.Disabled = true;
		RefreshAntSetupUi();
	}

	private async Task StartDiscoveryAsync(AntFeCDeviceIdentity? selectedAntDevice = null, TrainerProtocol? protocolOverride = null)
	{
		if (_attemptInProgress) return;
		_attemptInProgress = true;
		_attemptUsingAnt = false;
		_awaitingDeviceChoice = false;
		_awaitingAntDeviceChoice = false;
		_discovered = [];
		_antDiscovered = [];
		_trainerPicker!.Clear();
		_trainerPicker.Hide();
		_attemptCancellation?.Cancel();
		_attemptCancellation?.Dispose();
		var operationCancellation = new CancellationTokenSource();
		_attemptCancellation = operationCancellation;
		var cancellationToken = operationCancellation.Token;
		var attemptId = _connectionState.BeginAttempt();
		if (_heartRateClient?.IsConnected != true) _ = ScanForHeartRateAsync(autoConnect: true);
		if (_steeringClient?.IsConnected != true) _ = ScanForSteeringAsync();
		GameLogger.Log("optional_device_discovery_started_with_trainer", new
		{
			attemptId,
			heartRateStarted = _heartRateClient?.IsConnected != true,
			steeringStarted = _steeringClient?.IsConnected != true,
			trainerProtocolPreference = GameBootstrap.Settings.Trainer.ProtocolPreference.ToString()
		});
		_protocolPreferenceOption!.Disabled = true;
		_cancelButton!.Show();
		_disconnectButton!.Hide();
		_changeTrainerButton!.Hide();
		_connectButton!.Text = "Scanning…";
		_connectButton.Show();
		_connectButton.Disabled = true;
		_changeTrainerButton!.Disabled = true;
		_continueButton!.Disabled = true;
		var preference = ProtocolPreferenceForTesting ?? GameBootstrap.Settings.Trainer.ProtocolPreference;
		var protocolSelection = protocolOverride is { } requestedProtocol
			? new TrainerProtocolSelection(requestedProtocol, null)
			: TrainerProtocolPreferencePolicy.Select(
				preference,
				bluetoothAvailable: true,
				antFeCAvailable: true,
				lastSuccessfulProtocol: GameBootstrap.Settings.Trainer.LastSuccessfulProtocol);
		SetPhase(attemptId, TrainerConnectionPhase.Scanning);
		GameLogger.Log("trainer_discovery_started", new { attemptId, protocolPreference = GameBootstrap.Settings.Trainer.ProtocolPreference.ToString() });
		try
		{
			if (!protocolSelection.IsAvailable)
			{
				var reason = GameBootstrap.Settings.Trainer.ProtocolPreference == TrainerProtocolPreference.AntFeC
					? protocolSelection.UnavailableReason ?? "ANT+ FE-C is unavailable."
					: protocolSelection.UnavailableReason ?? "No supported trainer protocol is available.";
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.NoTrainer, reason);
				_overallStatusLabel!.Text = reason;
				_trainerNameLabel!.Text = "No trainer connected";
				_protocolStatusLabel!.Text = $"{ProtocolPreferenceLabel(GameBootstrap.Settings.Trainer.ProtocolPreference)} · Unavailable";
				_powerStatusLabel!.Text = "No trainer connected";
				_cadenceStatusLabel!.Text = "No trainer connected";
				_connectButton!.Text = "Choose another protocol";
				_connectButton.Disabled = true;
				return;
			}
			if (protocolSelection.Protocol == TrainerProtocol.AntFeC)
			{
				await ConnectAntFeCAsync(attemptId, cancellationToken, selectedAntDevice);
				return;
			}
			_overallStatusLabel!.Text = "Looking for nearby Bluetooth smart trainers…";
			_trainerNameLabel!.Text = "Searching nearby";
			_protocolStatusLabel!.Text = "Bluetooth FTMS · Scanning";
			if (_realTrainerClient is not null && !_realTrainerClient.IsConnected)
				await ReleaseClientAsync(_realTrainerClient);
			var client = CreateTrainerClient();
			_realTrainerClient = client;
			var found = await client.ScanForDevicesAsync(TimeSpan.FromSeconds(7), cancellationToken);
			if (!_connectionState.IsCurrent(attemptId)) return;
			var selection = TrainerDiscoveryPolicy.Select(found, GameBootstrap.Settings.LastTrainerBluetoothAddress);
			GameLogger.Log("trainer_discovery_completed", new { attemptId, discoveredCount = found.Count, compatibleCount = selection.Candidates.Count, outcome = selection.Outcome.ToString() });
			_discovered = selection.Candidates.ToArray();
			if (selection.Outcome == TrainerDiscoveryOutcome.None)
			{
				if (GameBootstrap.Settings.Trainer.ProtocolPreference == TrainerProtocolPreference.Auto)
				{
					await ReleaseClientAsync(client);
					if (ReferenceEquals(_realTrainerClient, client)) _realTrainerClient = null;
					var fallback = TrainerProtocolPreferencePolicy.Select(
						TrainerProtocolPreference.Auto, bluetoothAvailable: false, antFeCAvailable: true);
					if (fallback.Protocol == TrainerProtocol.AntFeC)
					{
						await ConnectAntFeCAsync(attemptId, cancellationToken);
					return;
					}
				}
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.NoTrainer, "No compatible trainer was found.");
				_overallStatusLabel!.Text = "No compatible trainer found. Wake your trainer, keep it nearby, then retry.";
				_trainerNameLabel!.Text = "No trainer found";
				_protocolStatusLabel!.Text = "Bluetooth FTMS · No device detected";
				_powerStatusLabel!.Text = "No trainer connected";
				_cadenceStatusLabel!.Text = "No trainer connected";
				_connectButton!.Text = "Retry scan";
				return;
			}
			if (selection.Outcome == TrainerDiscoveryOutcome.Choose)
			{
				_awaitingDeviceChoice = true;
				foreach (var device in _discovered)
					_trainerPicker.AddItem($"{DisplayName(device)}  ·  {device.Rssi} dBm");
				var preferredIndex = GameBootstrap.Settings.LastTrainerBluetoothAddress is { } preferred
					? Array.FindIndex(_discovered, device => device.BluetoothAddress == preferred) : -1;
				_trainerPicker.Select(Math.Max(0, preferredIndex));
				_trainerPicker.Show();
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Idle);
				_overallStatusLabel.Text = "Several compatible trainers were found. Choose one, then connect.";
				_trainerNameLabel.Text = "Choose your trainer";
				_protocolStatusLabel.Text = "Bluetooth FTMS · Multiple devices found";
				_connectButton.Text = "Connect selected trainer";
				return;
			}
			await ConnectSelectedAsync(selection.Selected!, attemptId, cancellationToken);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			if (_connectionState.IsCurrent(attemptId))
			{
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Idle);
				_overallStatusLabel!.Text = "Scanning cancelled. Connect when your trainer is ready.";
				_trainerNameLabel!.Text = "No trainer connected";
				_connectButton!.Text = "Scan again";
			}
		}
		catch (Exception ex)
		{
			if (_connectionState.IsCurrent(attemptId))
			{
				var antNeedsSetup = _attemptUsingAnt && GetAntNetworkStatus() != "Configured";
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Failed, ex.Message);
				_overallStatusLabel!.Text = antNeedsSetup
					? "ANT+ network key is missing or invalid. Configure it using ANT+ network setup, then retry."
					: $"Trainer scan failed: {ex.Message} You can retry.";
				_trainerNameLabel!.Text = "Connection unavailable";
				_protocolStatusLabel!.Text = _attemptUsingAnt
					? "ANT+ FE-C · Connection failed" : "Bluetooth FTMS · Scan failed";
				_connectButton!.Text = "Retry";
				_alternativeProtocolButton!.Text = _attemptUsingAnt ? "Try Bluetooth FTMS" : "Try ANT+ FE-C";
				_alternativeProtocolButton.Show();
				RefreshAntSetupUi();
			}
			GameLogger.Log("trainer_scan_failed", new { attemptId, ex.Message });
		}
		finally
		{
			if (ReferenceEquals(_attemptCancellation, operationCancellation))
			{
				_attemptInProgress = false;
				_protocolPreferenceOption.Disabled = _connectionState.Phase == TrainerConnectionPhase.Ready;
				_cancelButton.Hide();
				_changeTrainerButton.Disabled = false;
				_connectButton.Disabled = _connectionState.Phase == TrainerConnectionPhase.Ready;
				_attemptCancellation = null;
				operationCancellation.Dispose();
				RefreshAntSetupUi();
			}
		}
	}

	private void OnConnectPressed()
	{
		if (_attemptInProgress) return;
		if (GameBootstrap.Settings.Trainer.ProtocolPreference == TrainerProtocolPreference.AntFeC &&
			GetAntNetworkStatus() != "Configured")
		{
			_overallStatusLabel!.Text = $"ANT+ FE-C is selected, but its network key is not ready ({GetAntNetworkStatus()}). Configure the key, connect an ANTUSB-m receiver with its Windows driver, then wake a compatible FE-C trainer nearby.";
			_antSetupPanel?.Show();
			return;
		}
		if (_awaitingAntDeviceChoice && _antDiscovered.Length > 1)
		{
			var index = (int)_trainerPicker!.Selected;
			if (index >= 0 && index < _antDiscovered.Length)
			{
				_trainerPicker.Hide();
				_attemptTask = StartDiscoveryAsync(_antDiscovered[index]);
			}
			return;
		}
		if (_awaitingDeviceChoice && _discovered.Length > 1)
		{
			var index = (int)_trainerPicker!.Selected;
			if (index >= 0 && index < _discovered.Length)
			{
				_attemptInProgress = true;
				var attemptId = _connectionState.BeginAttempt();
				_attemptCancellation?.Dispose();
				_attemptCancellation = new CancellationTokenSource();
				_awaitingDeviceChoice = false;
				_connectButton!.Disabled = true;
				_changeTrainerButton!.Disabled = true;
				_cancelButton!.Show();
				_attemptTask = ConnectSelectedAsync(_discovered[index], attemptId, _attemptCancellation.Token);
			}
			return;
		}
		_attemptTask = StartDiscoveryAsync();
	}

	private void OnHeartRateActionPressed()
	{
		if (_heartRateScanInProgress) { _heartRateScanCancellation?.Cancel(); return; }
		if (_heartRateClient?.IsConnected == true) { _ = DisconnectHeartRateAsync(); return; }
		var selectedIndex = _heartRatePicker?.Selected ?? -1;
		if (_heartRateDiscovered.Length > 1 && selectedIndex >= 0 && selectedIndex < _heartRateDiscovered.Length)
			_ = ConnectHeartRateAsync(_heartRateDiscovered[selectedIndex]);
		else _ = ScanForHeartRateAsync(autoConnect: false);
	}

	private async Task ScanForHeartRateAsync(bool autoConnect)
	{
		if (_heartRateScanInProgress || _heartRateClient?.IsConnected == true) return;
		if (_heartRateConnectionCancellation is not null) return;
		_heartRateScanInProgress = true;
		_heartRatePicker!.Hide();
		_heartRateAction!.Text = "Cancel search";
		_heartRateStatus!.Text = "Searching for Bluetooth heart-rate monitors…";
		_heartRateScanCancellation?.Cancel();
		var cancellation = new CancellationTokenSource();
		_heartRateScanCancellation = cancellation;
		GameLogger.Log("heart_rate_discovery_started", new { protocol = "Bluetooth LE", timeoutMs = 5000, autoConnect });
		try
		{
			var scanner = _heartRateClient ??= CreateHeartRateClient();
			var found = await scanner.ScanAsync(TimeSpan.FromSeconds(5), cancellation.Token);
			if (cancellation.IsCancellationRequested) return;
			var selection = HeartRateDiscoveryPolicy.Select(found, GameBootstrap.Settings.LastHeartRateBluetoothAddress);
			_heartRateDiscovered = selection.Candidates.ToArray();
			GameLogger.Log("heart_rate_discovery_completed", new { discoveredCount = found.Count, compatibleCount = selection.Candidates.Count, outcome = selection.Outcome.ToString() });
			if (selection.Outcome == HeartRateDiscoveryOutcome.None)
			{
				_heartRateName!.Text = "No monitor selected";
				_heartRateStatus!.Text = "No monitor found · optional";
				_heartRateAction!.Text = "Find monitor";
				return;
			}
			if (selection.Outcome == HeartRateDiscoveryOutcome.ConnectAutomatically)
			{
				await ConnectHeartRateAsync(selection.Selected!, cancellation.Token);
				return;
			}
			_heartRatePicker!.Clear();
			foreach (var device in selection.Candidates) _heartRatePicker.AddItem($"{device.Name} · {device.Rssi} dBm");
			_heartRatePicker.Select(0);
			_heartRatePicker.Show();
			_heartRateName!.Text = "Choose a heart-rate monitor";
			_heartRateStatus!.Text = $"{selection.Candidates.Count} compatible monitors found";
			_heartRateAction!.Text = "Connect selected";
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			GameLogger.Log("heart_rate_discovery_cancelled", new { protocol = "Bluetooth LE" });
			if (ReferenceEquals(_heartRateScanCancellation, cancellation))
			{
				_heartRateStatus!.Text = "Search cancelled · optional";
				_heartRateAction!.Text = "Find monitor";
			}
		}
		catch (Exception ex)
		{
			if (ReferenceEquals(_heartRateScanCancellation, cancellation))
			{
				_heartRateStatus!.Text = "Could not search for a heart-rate monitor. Trainer connection is unaffected.";
				_heartRateAction!.Text = "Retry search";
			}
			GameLogger.Log("heart_rate_scan_failed", new { exceptionType = ex.GetType().Name });
		}
		finally
		{
			if (ReferenceEquals(_heartRateScanCancellation, cancellation))
			{
				_heartRateScanInProgress = false;
				_heartRateScanCancellation = null;
			}
			cancellation.Dispose();
		}
	}

	private async Task ConnectHeartRateAsync(BleDiscoveredDevice device, CancellationToken cancellationToken = default)
	{
		if (_heartRateConnectionCancellation is not null) return;
		var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		_heartRateConnectionCancellation = operation;
		_heartRateAction!.Disabled = true;
		_heartRateStatus!.Text = $"Connecting to {device.Name}…";
		GameLogger.Log("heart_rate_connection_started", new { deviceName = device.Name, protocol = "Bluetooth LE" });
		var client = _heartRateClient ??= CreateHeartRateClient();
		try
		{
			await client.ConnectAsync(device, operation.Token);
			if (operation.IsCancellationRequested)
			{
				await client.DisconnectAsync();
				return;
			}
			_heartRateClient = client;
			GameBootstrap.HeartRateClient = client;
			GameBootstrap.Settings.LastHeartRateBluetoothAddress = device.BluetoothAddress;
			try { GameBootstrap.Settings.Save(); }
			catch (Exception settingsError) { GameLogger.Log("device_preference_save_failed", new { category = "heart_rate", exceptionType = settingsError.GetType().Name }); }
			client.Disconnected -= OnHeartRateDisconnected;
			client.Disconnected += OnHeartRateDisconnected;
			_heartRateName!.Text = client.ConnectedDeviceName ?? device.Name;
			_heartRateStatus!.Text = "Connected · waiting for a fresh reading";
			_heartRateAction!.Text = "Disconnect";
			_heartRatePicker!.Hide();
			GameLogger.Log("heart_rate_connected", new { service = "Bluetooth SIG Heart Rate", deviceName = client.ConnectedDeviceName ?? device.Name });
		}
		catch (OperationCanceledException) when (operation.IsCancellationRequested)
		{
			client.Disconnected -= OnHeartRateDisconnected;
			await client.DisconnectAsync();
			if (ReferenceEquals(_heartRateConnectionCancellation, operation))
			{
				_heartRateStatus!.Text = "Connection cancelled · optional";
				_heartRateAction!.Text = "Find monitor";
			}
			GameLogger.Log("heart_rate_connection_cancelled", new { protocol = "Bluetooth LE" });
		}
		catch (Exception ex)
		{
			await client.DisconnectAsync();
			if (ReferenceEquals(_heartRateConnectionCancellation, operation))
			{
				_heartRateName!.Text = device.Name;
				_heartRateStatus!.Text = "Connection failed. Retry or choose another monitor.";
				_heartRateAction!.Text = "Retry";
			}
			GameLogger.Log("heart_rate_connection_failed", new { exceptionType = ex.GetType().Name, message = ex.Message });
		}
		finally
		{
			if (ReferenceEquals(_heartRateConnectionCancellation, operation))
			{
				_heartRateConnectionCancellation = null;
				_heartRateAction!.Disabled = false;
			}
			operation.Dispose();
		}
	}

	private async Task DisconnectHeartRateAsync()
	{
		var client = _heartRateClient;
		if (client is not null)
		{
			client.Disconnected -= OnHeartRateDisconnected;
			await client.DisconnectAsync();
		}
		GameBootstrap.HeartRateClient = null;
		_heartRateName!.Text = "No monitor selected";
		_heartRateStatus!.Text = "Disconnected · optional";
		_heartRateAction!.Text = "Find monitor";
		GameLogger.Log("heart_rate_disconnected", new { intentional = true });
	}

	private void OnHeartRateDisconnected()
	{
		Callable.From(() =>
		{
			GameBootstrap.HeartRateClient = null;
			if (_heartRateStatus is not null) _heartRateStatus.Text = "Disconnected · no fresh heart-rate data";
			if (_heartRateAction is not null) _heartRateAction.Text = "Reconnect";
		}).CallDeferred();
	}

	private void UpdateHeartRateUi()
	{
		if (_heartRateClient?.IsConnected != true) return;
		var bpm = _heartRateClient.GetFreshBpm(DateTimeOffset.UtcNow);
		_heartRateStatus!.Text = bpm.HasValue ? $"{bpm.Value} bpm · live" : "Connected · no fresh reading";
	}

	private OptionButton CreatePeripheralPreference(string name, DeviceProtocolPreference value,
		DeviceProtocolCategory category, Action<long> handler)
	{
		var option = new OptionButton { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		option.AddItem("Auto", (int)DeviceProtocolPreference.Auto);
		option.AddItem("Bluetooth", (int)DeviceProtocolPreference.Bluetooth);
		option.AddItem("ANT+ · unavailable", (int)DeviceProtocolPreference.AntPlus);
		option.SetItemDisabled(2, !DeviceProtocolPreferencePolicy.IsSupported(DeviceProtocolPreference.AntPlus, category));
		var normalized = DeviceProtocolPreferencePolicy.Normalize(value, category);
		option.Select((int)normalized);
		option.ItemSelected += index => handler(index);
		return option;
	}

	private void OnHeartRateProtocolSelected(long itemIndex)
	{
		var selected = (DeviceProtocolPreference)_heartRateProtocolOption!.GetItemId((int)itemIndex);
		if (!DeviceProtocolPreferencePolicy.IsSupported(selected, DeviceProtocolCategory.HeartRate)) return;
		GameBootstrap.Settings.OptionalDeviceProtocols.Set(DeviceProtocolCategory.HeartRate, selected);
		SavePeripheralPreference("heart_rate", selected);
		// Preference changes apply to the next action; an active monitor remains connected.
	}

	private void OnSteeringProtocolSelected(long itemIndex)
	{
		var selected = (DeviceProtocolPreference)_steeringProtocolOption!.GetItemId((int)itemIndex);
		if (!DeviceProtocolPreferencePolicy.IsSupported(selected, DeviceProtocolCategory.Steering)) return;
		GameBootstrap.Settings.OptionalDeviceProtocols.Set(DeviceProtocolCategory.Steering, selected);
		SavePeripheralPreference("steering", selected);
	}

	private void OnControllerDeviceTypeSelected(long itemIndex)
	{
		if (_steeringDeviceTypeOption is null || _steeringScanInProgress ||
			_steeringClient?.IsConnected == true || _steeringReconnectTask is not null) return;
		var selected = (ControllerDeviceTypePreference)_steeringDeviceTypeOption.GetItemId((int)itemIndex);
		if (!Enum.IsDefined(selected)) return;
		GameBootstrap.Settings.ControllerDeviceType = selected;
		try { GameBootstrap.Settings.Save(); }
		catch (Exception ex) { GameLogger.Log("controller_device_type_save_failed", new { exceptionType = ex.GetType().Name }); }
	}

	private static void SavePeripheralPreference(string category, DeviceProtocolPreference selected)
	{
		try { GameBootstrap.Settings.Save(); }
		catch (Exception ex) { GameLogger.Log("device_protocol_preference_save_failed", new { category, exceptionType = ex.GetType().Name }); }
	}

	private void OnSteeringActionPressed()
	{
		if (_steeringScanInProgress) { _steeringScanCancellation?.Cancel(); return; }
		if (_steeringClient?.IsConnected == true && !_steeringStaleReconnectAttempted && _steeringAction!.Text == "Disconnect") { _ = DisconnectSteeringAsync(); return; }
		if (_selectedSteeringDevice is not null && _steeringAction!.Text.Contains("Retry", StringComparison.OrdinalIgnoreCase))
		{
			if (_steeringReconnectTask is null) _steeringReconnectTask = ReconnectSteeringAsync();
			return;
		}
		if (_steeringDiscovered.Length > 1 && _steeringPicker?.Selected >= 0)
		{
			var index = (int)_steeringPicker.Selected;
			if (index < _steeringDiscovered.Length) _ = ConnectSteeringAsync(_steeringDiscovered[index]);
			return;
		}
		_ = ScanForSteeringAsync();
	}

	private async Task ScanForSteeringAsync()
	{
		if (_steeringScanInProgress || _steeringClient?.IsConnected == true || _steeringConnectionCancellation is not null) return;
		_steeringScanInProgress = true;
		_steeringAction!.Text = "Cancel search";
		_steeringStatus!.Text = "Searching for Elite Sterzo Smart…";
		var cancellation = new CancellationTokenSource();
		_steeringScanCancellation?.Cancel();
		_steeringScanCancellation = cancellation;
		GameLogger.Log("steering_discovery_started", new { model = "Elite Sterzo Smart", protocol = "Bluetooth LE", timeoutMs = 7000 });
		try
		{
			var client = _steeringClient ??= CreateSteeringClient();
			var found = await client.ScanAsync(TimeSpan.FromSeconds(7), cancellation.Token);
			if (cancellation.IsCancellationRequested) return;
			var selection = SteeringDiscoveryPolicy.Select(found, GameBootstrap.Settings.LastSteeringBluetoothAddress);
			_steeringDiscovered = selection.Candidates.ToArray();
			GameLogger.Log("steering_discovery_completed", new { discoveredCount = found.Count, compatibleCount = selection.Candidates.Count, outcome = selection.Outcome.ToString() });
			if (selection.Outcome == SteeringDiscoveryOutcome.None)
			{
				_steeringName!.Text = "Elite Sterzo Smart";
				_steeringStatus!.Text = "Not found · move the steering plate to wake it";
				_steeringAction!.Text = "Connect";
				return;
			}
			if (selection.Outcome == SteeringDiscoveryOutcome.ConnectAutomatically) await ConnectSteeringAsync(selection.Selected!, cancellation.Token);
			else
			{
				_steeringPicker!.Clear();
				foreach (var device in _steeringDiscovered) _steeringPicker.AddItem($"{device.Name} · {device.Rssi} dBm");
				_steeringPicker.Select(0);
				_steeringPicker.Show();
				_steeringName!.Text = "Choose a Sterzo Smart";
				_steeringStatus!.Text = $"{_steeringDiscovered.Length} devices found";
				_steeringAction!.Text = "Connect selected";
			}
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			GameLogger.Log("steering_discovery_cancelled", new { model = "Elite Sterzo Smart" });
			if (ReferenceEquals(_steeringScanCancellation, cancellation))
			{
				_steeringStatus!.Text = "Search cancelled · optional";
				_steeringAction!.Text = "Connect";
			}
		}
		catch (Exception ex)
		{
			if (ReferenceEquals(_steeringScanCancellation, cancellation))
			{
				_steeringStatus!.Text = "Could not search for Sterzo Smart. Trainer connection is unaffected.";
				_steeringAction!.Text = "Retry search";
			}
			GameLogger.Log("steering_scan_failed", new { exceptionType = ex.GetType().Name });
		}
		finally
		{
			if (ReferenceEquals(_steeringScanCancellation, cancellation))
			{
				_steeringScanInProgress = false;
				_steeringScanCancellation = null;
			}
			cancellation.Dispose();
		}
	}

	private async Task ConnectSteeringAsync(BleDiscoveredDevice device, CancellationToken cancellationToken = default)
	{
		if (_steeringConnectionCancellation is not null) return;
		var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		_steeringConnectionCancellation = operation;
		_steeringAction!.Disabled = true;
		_steeringName!.Text = device.Name;
		_steeringStatus!.Text = "Connecting to Sterzo Smart…";
		GameLogger.Log("steering_connection_started", new { model = "Elite Sterzo Smart", deviceName = device.Name, protocol = "Bluetooth LE" });
			var client = _steeringClient ??= CreateSteeringClient();
		try
		{
			await client.ConnectAsync(device, operation.Token);
			if (operation.IsCancellationRequested)
			{
				await client.DisconnectAsync();
				return;
			}
			_selectedSteeringDevice = device;
			GameBootstrap.Settings.LastSteeringBluetoothAddress = device.BluetoothAddress;
			try { GameBootstrap.Settings.Save(); }
			catch (Exception settingsError) { GameLogger.Log("device_preference_save_failed", new { category = "steering", exceptionType = settingsError.GetType().Name }); }
			client.Disconnected -= OnSteeringDisconnected;
			client.Disconnected += OnSteeringDisconnected;
			_steeringPicker!.Hide();
			_steeringCenterAction!.Show();
			_steeringStaleReconnectAttempted = false;
			_steeringStatus!.Text = "Connected · waiting for steering input";
			_steeringAction!.Text = "Disconnect";
			GameLogger.Log("steering_device_connected", new { model = "Elite Sterzo Smart", protocol = "Bluetooth LE" });
		}
		catch (OperationCanceledException) when (operation.IsCancellationRequested)
		{
			client.Disconnected -= OnSteeringDisconnected;
			await client.DisconnectAsync();
			if (ReferenceEquals(_steeringConnectionCancellation, operation))
			{
				_steeringStatus!.Text = "Connection cancelled · optional";
				_steeringAction!.Text = "Connect";
			}
			GameLogger.Log("steering_connection_cancelled", new { model = "Elite Sterzo Smart" });
		}
		catch (Exception ex)
		{
			await client.DisconnectAsync();
			if (ReferenceEquals(_steeringConnectionCancellation, operation))
			{
				_steeringStatus!.Text = "Connection failed · wake the unit and retry";
				_steeringAction!.Text = "Retry";
			}
			GameLogger.Log("steering_device_connection_failed", new { exceptionType = ex.GetType().Name });
		}
		finally
		{
			if (ReferenceEquals(_steeringConnectionCancellation, operation))
			{
				_steeringConnectionCancellation = null;
				_steeringAction!.Disabled = false;
			}
			operation.Dispose();
		}
	}

	private async Task DisconnectSteeringAsync()
	{
		_intentionalSteeringDisconnect = true;
		_steeringReconnectCancellation?.Cancel();
		if (_steeringClient is not null)
		{
			_steeringClient.Disconnected -= OnSteeringDisconnected;
			await _steeringClient.DisconnectAsync();
		}
		GameLogger.Log("steering_device_disconnected", new { intentional = true });
		_steeringCenterAction!.Hide();
		_steeringStatus!.Text = "Disconnected · optional";
		_steeringAction!.Text = "Connect";
		_intentionalSteeringDisconnect = false;
	}

	private void OnSteeringDisconnected()
	{
		Callable.From(() =>
		{
			if (_intentionalSteeringDisconnect) return;
			_steeringStatus!.Text = "Connection lost · reconnecting";
			_steeringAction!.Text = "Retry connection";
			if (_steeringReconnectTask is null) _steeringReconnectTask = ReconnectSteeringAsync();
		}).CallDeferred();
	}

	private async Task ReconnectSteeringAsync()
	{
		var cancellation = new CancellationTokenSource();
		_steeringReconnectCancellation?.Cancel();
		_steeringReconnectCancellation?.Dispose();
		_steeringReconnectCancellation = cancellation;
		try
		{
			for (var attempt = 1; attempt <= 3 && _selectedSteeringDevice is not null; attempt++)
			{
				await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellation.Token);
				_steeringStatus!.Text = $"Reconnecting · attempt {attempt} of 3";
				try { await ConnectSteeringAsync(_selectedSteeringDevice); if (_steeringClient?.IsConnected == true) return; }
				catch (Exception ex) { GameLogger.Log("steering_reconnect_attempt_failed", new { attempt, exceptionType = ex.GetType().Name }); }
			}
			_steeringStatus!.Text = "Connection lost · select Retry to reconnect";
			_steeringAction!.Text = "Retry connection";
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
		finally
		{
			if (ReferenceEquals(_steeringReconnectCancellation, cancellation)) { _steeringReconnectCancellation = null; cancellation.Dispose(); }
			_steeringReconnectTask = null;
		}
	}

	private void UpdateSteeringUi()
	{
		if (_steeringDeviceTypeOption is not null)
			_steeringDeviceTypeOption.Disabled = _steeringScanInProgress || _steeringClient?.IsConnected == true || _steeringReconnectTask is not null;
		if (_steeringClient?.IsConnected != true) return;
		if (_steeringClient.LatestAngle is not { } angle || _steeringClient.LastInputAt is not { } timestamp)
		{
			_steeringStatus!.Text = "Connected · waiting for steering input";
			return;
		}
		if (DateTimeOffset.UtcNow - timestamp > TimeSpan.FromSeconds(3))
		{
			_steeringStatus!.Text = "Steering input is stale · reconnecting";
			_steeringAction!.Text = "Retry connection";
			if (!_steeringStaleReconnectAttempted && _steeringReconnectTask is null)
			{
				_steeringStaleReconnectAttempted = true;
				_steeringReconnectTask = ReconnectSteeringAsync();
			}
			return;
		}
		_steeringStaleReconnectAttempted = false;
		var centeredAngle = angle - _steeringCenterOffset;
		var direction = centeredAngle < -2.72f ? "Left" : centeredAngle > 2.72f ? "Right" : "Centre";
		_steeringName!.Text = _steeringClient.ConnectedDeviceName ?? _selectedSteeringDevice?.Name ?? "Controller";
		_steeringStatus!.Text = $"{direction} · {centeredAngle:+0.0;-0.0;0.0}°";
	}

	public bool TryGetFreshSteeringAngle(out float centeredAngle)
		=> TryGetFreshSteeringAngle(out centeredAngle, out _);

	public bool TryGetFreshSteeringAngle(out float centeredAngle, out DateTimeOffset inputAt)
	{
		centeredAngle = 0;
		inputAt = DateTimeOffset.MinValue;
		if (_steeringClient?.IsConnected != true || _steeringClient.LatestAngle is not { } angle ||
			_steeringClient.LastInputAt is not { } timestamp || DateTimeOffset.UtcNow - timestamp > TimeSpan.FromSeconds(1))
			return false;
		centeredAngle = angle - _steeringCenterOffset;
		inputAt = timestamp;
		return float.IsFinite(centeredAngle);
	}

	public DateTimeOffset? LatestSteeringInputAt => _steeringClient?.LastInputAt;
	public bool HasSteeringController => _steeringClient?.IsConnected == true;

	public void OnSettingsReturned()
	{
		RefreshAntSetupUi();
		var focusTarget = _continueButton is { Disabled: false } ? _continueButton : _connectButton;
		focusTarget?.CallDeferred(Control.MethodName.GrabFocus);
	}

	private async Task ConnectAntFeCAsync(long attemptId, CancellationToken cancellationToken, AntFeCDeviceIdentity? selectedDevice = null, bool forceFreshDiscovery = false)
	{
		_attemptUsingAnt = true;
		if (AntConnectionForTesting is { } antConnectionForTesting)
		{
			await antConnectionForTesting(attemptId, cancellationToken);
			return;
		}
		_selectedTrainer = null;
		if (_antTrainerClient is not null)
		{
			if (_antDisconnectedHandler is not null) _antTrainerClient.Disconnected -= _antDisconnectedHandler;
			await _antTrainerClient.DisconnectAsync();
		}
		var rememberedNumber = GameBootstrap.Settings.Trainer.LastAntDeviceNumber;
		if (selectedDevice is null && (!rememberedNumber.HasValue || forceFreshDiscovery))
		{
			_antDeviceInfo.Clear();
			_overallStatusLabel!.Text = "Scanning nearby ANT+ FE-C trainers…";
			_trainerNameLabel!.Text = "Searching nearby";
			_protocolStatusLabel!.Text = "ANT+ FE-C · Scanning";
			var trainerDataReceivedWithoutIdentity = false;
			var savedDeviceIdentity = GameBootstrap.Settings.Trainer is { LastAntDeviceNumber: { } savedNumber,
				LastAntDeviceType: { } savedType, LastAntTransmissionType: { } savedTransmission }
				? new AntFeCDeviceIdentity(savedNumber, savedType, savedTransmission) : (AntFeCDeviceIdentity?)null;
			var discoveredDevices = await AntFeCTrainerClient.DiscoverAsync(
				cancellationToken, diagnostic =>
				{
					if (diagnostic.Operation == "device_info_received" && diagnostic.DeviceNumber is { } number &&
						diagnostic.DeviceType is { } type && diagnostic.TransmissionType is { } transmission)
					{
						var identity = new AntFeCDeviceIdentity(number, type, transmission);
						var previous = _antDeviceInfo.GetValueOrDefault(identity);
						_antDeviceInfo[identity] = (
							diagnostic.ManufacturerId ?? previous.ManufacturerId,
							diagnostic.ProductId ?? previous.ProductId);
					}
					if (diagnostic.Operation == "scan_window_completed" &&
						diagnostic.Outcome == "trainer_data_received_identification_failed")
						trainerDataReceivedWithoutIdentity = true;
					GameLogger.Log("ant_diagnostic", diagnostic);
				}, elapsed => Callable.From(() =>
				{
					if (!_connectionState.IsCurrent(attemptId) || cancellationToken.IsCancellationRequested) return;
					var elapsedText = elapsed.ToString(@"m\:ss");
					_overallStatusLabel!.Text = $"Searching for ANT+ FE-C trainers… {elapsedText} elapsed. Keep the trainer awake nearby.";
					_trainerNameLabel!.Text = $"Searching · {elapsedText}";
				}).CallDeferred());
			var discovery = AntFeCDiscoveryPolicy.Select(discoveredDevices, savedDeviceIdentity);
			if (!_connectionState.IsCurrent(attemptId)) return;
			if (discovery.Outcome == AntFeCDiscoveryOutcome.None)
			{
				var failureMessage = trainerDataReceivedWithoutIdentity
					? "ANT+ FE-C trainer data arrived, but its identity could not be resolved. Retry the scan."
					: "No compatible ANT+ FE-C trainer was found.";
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.NoTrainer, failureMessage);
				_overallStatusLabel.Text = trainerDataReceivedWithoutIdentity
					? "ANT+ FE-C data received; trainer identification failed. Retry the scan."
					: "No ANT+ FE-C trainer found. Wake the trainer, keep it nearby, then retry.";
				_trainerNameLabel.Text = trainerDataReceivedWithoutIdentity ? "Trainer identity unavailable" : "No trainer found";
				_protocolStatusLabel.Text = trainerDataReceivedWithoutIdentity
					? "ANT+ FE-C · Identification failed" : "ANT+ FE-C · No device detected";
				_connectButton!.Text = "Retry scan";
				_connectButton.Disabled = false;
				_alternativeProtocolButton!.Text = "Try Bluetooth FTMS";
				_alternativeProtocolButton.Show();
				return;
			}
			if (discovery.Outcome == AntFeCDiscoveryOutcome.Choose)
			{
				_antDiscovered = discovery.Candidates.ToArray();
				_trainerPicker!.Clear();
				foreach (var device in _antDiscovered) _trainerPicker.AddItem(AntDeviceDisplayName(device));
				_trainerPicker.Select(0);
				_trainerPicker.Show();
				_awaitingAntDeviceChoice = true;
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Idle);
				_overallStatusLabel.Text = "Several ANT+ FE-C trainers were found. Choose one, then connect.";
				_trainerNameLabel.Text = "Choose your trainer";
				_protocolStatusLabel.Text = "ANT+ FE-C · Multiple devices found";
				_connectButton!.Text = "Connect selected trainer";
				_connectButton.Disabled = false;
				return;
			}
			selectedDevice = discovery.Selected;
		}
		var client = new AntFeCTrainerClient(GameBootstrap.Settings.Trainer, selectedDevice,
			diagnostic =>
			{
				GameLogger.Log("ant_diagnostic", diagnostic);
				if (diagnostic.Operation == "target_search_progress")
				{
					var elapsed = TimeSpan.FromMilliseconds(diagnostic.ElapsedMilliseconds).ToString(@"m\:ss");
					Callable.From(() =>
					{
						if (!_connectionState.IsCurrent(attemptId) || !_attemptInProgress && _recoveryTask is null) return;
						_overallStatusLabel!.Text = $"Waiting for the selected ANT+ trainer… {elapsed} elapsed. Keep it awake nearby.";
						_trainerNameLabel!.Text = $"Connecting · {elapsed}";
					}).CallDeferred();
				}
			});
		_antTrainerClient = client;
		if (_antDisconnectedHandler is not null) client.Disconnected -= _antDisconnectedHandler;
		_antDisconnectedHandler = () => Callable.From(() => HandleAntTrainerDisconnected(attemptId)).CallDeferred();
		client.Disconnected += _antDisconnectedHandler;
		_overallStatusLabel!.Text = "Searching for an ANT+ FE-C trainer… Wake the trainer and keep it nearby.";
		_trainerNameLabel!.Text = "Searching nearby";
		_protocolStatusLabel!.Text = "ANT+ FE-C · Scanning";
		_connectButton!.Text = "Searching…";
		SetPhase(attemptId, TrainerConnectionPhase.Connecting);
		try
		{
			if (selectedDevice is null && rememberedNumber.HasValue && !forceFreshDiscovery)
				await client.ConnectInitialAsync(cancellationToken);
			else
				await client.ConnectAsync(cancellationToken);
		}
		catch (TimeoutException) when (selectedDevice is null && !forceFreshDiscovery &&
			AntFeCInitialConnectionPolicy.ShouldFallbackToDiscovery(rememberedNumber.HasValue, isRecovery: false,
				cancelled: cancellationToken.IsCancellationRequested))
		{
			GameLogger.Log("ant_initial_target_fallback", new
			{
				attemptId,
				savedTarget = new { deviceNumber = rememberedNumber, deviceType = GameBootstrap.Settings.Trainer.LastAntDeviceType,
					transmissionType = GameBootstrap.Settings.Trainer.LastAntTransmissionType },
				outcome = "remembered_target_timed_out_starting_fresh_discovery"
			});
			if (_antDisconnectedHandler is not null) client.Disconnected -= _antDisconnectedHandler;
			await client.DisconnectAsync(CancellationToken.None);
			if (ReferenceEquals(_antTrainerClient, client)) _antTrainerClient = null;
			await ConnectAntFeCAsync(attemptId, cancellationToken, selectedDevice: null, forceFreshDiscovery: true);
			return;
		}
		if (!_connectionState.IsCurrent(attemptId))
		{
			await client.DisconnectAsync();
			return;
		}
		var configuredTarget = client.ConfiguredDeviceIdentity;
		if (AntFeCInitialConnectionPolicy.CanPersistIdentity(client.VerifiedDeviceIdentity, configuredTarget))
		{
			var verified = client.VerifiedDeviceIdentity!.Value;
			GameBootstrap.Settings.Trainer.LastAntDeviceNumber = verified.DeviceNumber;
			GameBootstrap.Settings.Trainer.LastAntDeviceType = verified.DeviceType;
			GameBootstrap.Settings.Trainer.LastAntTransmissionType = verified.TransmissionType;
			try { GameBootstrap.Settings.Save(); }
			catch (Exception ex) { GameLogger.Log("trainer_preference_save_failed", new { message = ex.Message }); }
			GameLogger.Log("ant_trainer_identity_persisted", new { source = selectedDevice is null ? "resolved_channel_or_extended_source" : "verified_discovery_candidate",
				deviceNumber = verified.DeviceNumber, deviceType = verified.DeviceType, transmissionType = verified.TransmissionType });
		}
		else
		{
			GameLogger.Log("ant_trainer_identity_not_persisted", new
			{
				source = client.VerifiedDeviceIdentity is null ? "no_verified_source_identity" : "verified_identity_did_not_match_configured_target",
				configuredTarget = configuredTarget is { } target ? new { target.DeviceNumber, target.DeviceType, target.TransmissionType } : null
			});
		}
		GameBootstrap.ConfigureRealTrainerMode(client);
		GameBootstrap.Settings.Trainer.LastSuccessfulProtocol = TrainerProtocol.AntFeC;
		try { GameBootstrap.Settings.Save(); }
		catch (Exception ex) { GameLogger.Log("trainer_preference_save_failed", new { exceptionType = ex.GetType().Name }); }
		_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Ready);
		ShowReadyUi();
		GameLogger.Log("trainer_ready", new
		{
			mode = "real", protocol = client.ActiveProtocol,
			deviceNumber = client.ConnectedDeviceNumber,
			deviceType = client.ConnectedDeviceType,
			attemptId
		});
	}

	private async Task ConnectSelectedAsync(BleDiscoveredDevice device, long attemptId, CancellationToken cancellationToken)
	{
		_selectedTrainer = device;
		var operationCancellation = _attemptCancellation;
		var client = _realTrainerClient ?? CreateTrainerClient();
		_realTrainerClient = client;
		if (_disconnectedHandler is not null) client.Disconnected -= _disconnectedHandler;
		_disconnectedHandler = () => Callable.From(() => HandleTrainerDisconnected(attemptId)).CallDeferred();
		client.Disconnected += _disconnectedHandler;
		client.DebugEvent -= _trainerDebugEventHandler;
		client.DebugEvent += _trainerDebugEventHandler;
		_trainerPicker!.Hide();
		_overallStatusLabel!.Text = $"Connecting to {DisplayName(device)}…";
		_trainerNameLabel!.Text = DisplayName(device);
		_protocolStatusLabel!.Text = "Bluetooth FTMS · Connecting";
		_connectButton!.Text = "Connecting…";
		SetPhase(attemptId, TrainerConnectionPhase.Connecting);
		try
		{
			await ConfigureClientAsync(client, device.BluetoothAddress, attemptId, cancellationToken);
			if (!_connectionState.IsCurrent(attemptId)) { await ReleaseClientAsync(client); return; }
			client.MarkReady();
			_selectedTrainer = device with { Name = string.IsNullOrWhiteSpace(device.Name) ? client.ConnectedDeviceName ?? device.Name : device.Name };
			try
			{
				GameBootstrap.Settings.LastTrainerBluetoothAddress = device.BluetoothAddress;
				GameBootstrap.Settings.Trainer.LastSuccessfulProtocol = TrainerProtocol.BluetoothFtms;
				GameBootstrap.Settings.Save();
			}
			catch (Exception settingsError) { GameLogger.Log("trainer_preference_save_failed", new { message = settingsError.Message }); }
			GameBootstrap.ConfigureRealTrainerMode(client);
			_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Ready);
			ShowReadyUi();
			GameLogger.Log("trainer_ready", new { mode = "real", protocol = client.ActiveProtocol, name = client.ConnectedDeviceName, attemptId });
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			if (_connectionState.IsCurrent(attemptId))
			{
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Idle);
				_overallStatusLabel!.Text = "Connection cancelled.";
				_connectButton!.Text = "Scan again";
			}
			await ReleaseClientAsync(client);
		}
		catch (Exception ex)
		{
			await ReleaseClientAsync(client);
			var fallback = TrainerProtocolPreferencePolicy.SelectFailureFallback(
				ProtocolPreferenceForTesting ?? GameBootstrap.Settings.Trainer.ProtocolPreference, TrainerProtocol.BluetoothFtms,
				bluetoothAvailable: true, antFeCAvailable: true);
			if (_connectionState.IsCurrent(attemptId) && !cancellationToken.IsCancellationRequested && fallback == TrainerProtocol.AntFeC)
			{
				if (ReferenceEquals(_realTrainerClient, client)) _realTrainerClient = null;
				_alternativeProtocolButton!.Hide();
				GameLogger.Log("trainer_protocol_fallback_started", new { attemptId, selectedPreference = GameBootstrap.Settings.Trainer.ProtocolPreference.ToString(), failedProtocol = "BluetoothFtms", fallbackProtocol = "AntFeC", reason = "ftms_connection_failed" });
				_overallStatusLabel!.Text = "Bluetooth FTMS could not connect. Trying ANT+ FE-C…";
				try
				{
					await ConnectAntFeCAsync(attemptId, cancellationToken);
					if (_connectionState.Phase == TrainerConnectionPhase.Ready || _awaitingAntDeviceChoice) return;
					_alternativeProtocolButton.Text = "Retry Bluetooth FTMS";
					_alternativeProtocolButton.Show();
				}
				catch (Exception fallbackError) when (fallbackError is not OperationCanceledException)
				{
					_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Failed, fallbackError.Message);
					_overallStatusLabel!.Text = $"Bluetooth and ANT+ connection attempts failed. Check trainer power, ANTUSB-m receiver and ANT+ setup, then retry. {fallbackError.Message}";
					_protocolStatusLabel!.Text = "Auto · both trainer protocols unavailable";
					_connectButton!.Text = "Retry connection";
					_alternativeProtocolButton.Text = "Try Bluetooth FTMS";
					_alternativeProtocolButton.Show();
					GameLogger.Log("trainer_protocol_fallback_failed", new { attemptId, failedProtocol = "BluetoothFtms", fallbackProtocol = "AntFeC", exceptionType = fallbackError.GetType().Name, message = fallbackError.Message });
				}
				return;
			}
			if (_connectionState.IsCurrent(attemptId))
			{
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Failed, ex.Message);
				_overallStatusLabel!.Text = $"Could not connect to {DisplayName(device)}: {ex.Message} Retry or choose another protocol above.";
				_protocolStatusLabel!.Text = "Bluetooth FTMS · Setup failed";
				_connectButton!.Text = "Retry";
				_continueButton!.Disabled = true;
				_alternativeProtocolButton!.Text = "Try ANT+ FE-C";
				_alternativeProtocolButton.Show();
			}
			GameLogger.Log("trainer_connection_failed", new { attemptId, message = ex.Message, exceptionType = ex.GetType().FullName });
		}
		finally
		{
			if (ReferenceEquals(_attemptCancellation, operationCancellation) && operationCancellation is not null)
			{
				_attemptInProgress = false;
				_cancelButton!.Hide();
				_changeTrainerButton!.Disabled = false;
				_connectButton!.Disabled = _connectionState.Phase == TrainerConnectionPhase.Ready;
				_attemptCancellation = null;
				operationCancellation.Dispose();
				RefreshAntSetupUi();
			}
		}
	}

	private async Task ConfigureClientAsync(WindowsBleTrainerClient client, ulong address, long attemptId, CancellationToken cancellationToken, bool markReady = true)
	{
		client.SetOperationStage("ble_device_creation_and_ftms_gatt_discovery");
		await client.ConnectToDeviceAsync(address, cancellationToken);
		if (!client.IsConnected) throw new InvalidOperationException("The trainer did not establish a Bluetooth connection.");
		_connectionState.SetPhase(attemptId, TrainerConnectionPhase.SettingUp);
		_overallStatusLabel!.Text = "Bluetooth is connected. Setting up trainer control and live measurements…";
		_protocolStatusLabel!.Text = "Bluetooth FTMS · Configuring";
		client.SetOperationStage("ftms_control_point_subscription");
		await client.SubscribeControlPointAsync(cancellationToken);
		client.SetOperationStage("ftms_control_request_acknowledgement");
		await client.RequestControlAsync(cancellationToken);
		client.SetOperationStage("ftms_telemetry_subscription");
		await client.SubscribeFtmsTelemetryAsync(cancellationToken);
		if (!client.IsConnected) throw new InvalidOperationException("The trainer disconnected during setup.");
		client.SetOperationStage("trainer_ready");
		if (markReady) client.MarkReady();
	}

	private void OnAlternativeProtocolPressed()
	{
		if (_attemptInProgress || _connectionState.Phase == TrainerConnectionPhase.Ready) return;
		var selected = _alternativeProtocolButton?.Text.Contains("ANT+", StringComparison.Ordinal) == true
			? TrainerProtocol.AntFeC : TrainerProtocol.BluetoothFtms;
		_alternativeProtocolButton?.Hide();
		_connectButton!.Disabled = false;
		_attemptTask = StartDiscoveryAsync(protocolOverride: selected);
	}

	private void ShowReadyUi()
	{
		IndoorCycling.Trainer.Abstractions.ITrainerClient? client = _antTrainerClient is not null
			? _antTrainerClient : _realTrainerClient;
		if (client?.IsReady != true || _connectionState.Phase != TrainerConnectionPhase.Ready) return;
		_trainerNameLabel!.Text = client is AntFeCTrainerClient ant
			? ant.ConnectedDeviceName ?? "ANT+ fitness equipment"
			: (_realTrainerClient?.ConnectedDeviceName ?? "Bluetooth trainer");
		_protocolStatusLabel!.Text = _antTrainerClient is not null
			? "ANT+ FE-C · Telemetry connected"
			: "Bluetooth FTMS · Connected and ready";
		_capabilitiesLabel!.Text = client is AntFeCTrainerClient antTrainer
			? $"FE-C modes: {antTrainer.CapabilitiesDescription}\n{antTrainer.ControlEvidenceDescription}"
			: "Trainer capabilities: FTMS control";
		_overallStatusLabel!.Text = _antTrainerClient is not null
			? "Trainer telemetry is connected. Capability metadata may be unavailable; control is checked during the ride. Resistance change must be verified on the trainer."
			: "Trainer ready. Pedal to check live power and cadence; stationary zero readings are normal.";
		_trainerCardName!.Text = _trainerNameLabel.Text;
		_trainerCardStatus!.Text = _protocolStatusLabel.Text;
		_connectButton!.Text = "Connected";
		_connectButton.Disabled = true;
		_connectButton.Show();
		_connectButton.Hide();
		_cancelButton!.Hide();
		_disconnectButton!.Show();
		_disconnectButton!.Disabled = false;
		_changeTrainerButton!.Show();
		_changeTrainerButton!.Disabled = false;
		if (_antTrainerClient is not null) _changeTrainerButton.Text = "Change";
		_protocolPreferenceOption!.Disabled = true;
		_continueButton!.Disabled = _antTrainerClient is { CanStartControlledRide: false };
		if (_antTrainerClient is { CanStartControlledRide: false })
			_overallStatusLabel!.Text = "Telemetry works, but this trainer reports that simulation control is unsupported. Wodra cannot start a controlled ride.";
		RefreshTelemetryUi();
	}

	private void RefreshTelemetryUi()
	{
		UpdateHeartRateUi();
		IndoorCycling.Trainer.Abstractions.ITrainerClient? client = _antTrainerClient is not null
			? _antTrainerClient : _realTrainerClient;
		if (client is not { IsReady: true })
		{
			if (_connectionState.Phase == TrainerConnectionPhase.Ready)
			{
				if (_antTrainerClient is not null) HandleAntTrainerDisconnected(_connectionState.AttemptId);
				else HandleTrainerDisconnected(_connectionState.AttemptId);
			}
			return;
		}
		var telemetry = client.GetLatestTelemetry();
		var protocolName = client is AntFeCTrainerClient ? "ANT+ FE-C" : "Bluetooth FTMS";
		var now = DateTimeOffset.UtcNow;
		var power = TrainerTelemetryPresentation.Power(telemetry, now);
		var cadence = TrainerTelemetryPresentation.Cadence(telemetry, now);
		var stationary = telemetry.HasSpeedMeasurement && telemetry.SpeedKph < 0.3 && cadence.State == TelemetryReadingState.Fresh && cadence.Value == 0;
		_powerStatusLabel!.Text = FormatReading(power, "W", stationary);
		_cadenceStatusLabel!.Text = FormatReading(cadence, "rpm", stationary);
		_trainerCardStatus!.Text = $"{protocolName} · {FormatReading(power, "W", stationary)} / {FormatReading(cadence, "rpm", stationary)}";
		UpdateHeartRateUi();
		if (client is AntFeCTrainerClient ant)
		{
			_capabilitiesLabel!.Text = $"FE-C modes: {ant.CapabilitiesDescription}\n{ant.ControlEvidenceDescription}";
			_continueButton!.Disabled = !ant.CanStartControlledRide;
			if (_connectionState.Phase == TrainerConnectionPhase.Ready && !ant.CanStartControlledRide)
				_overallStatusLabel!.Text = "Telemetry works, but this trainer reports that simulation control is unsupported. Wodra cannot start a controlled ride.";
			else if (_connectionState.Phase == TrainerConnectionPhase.Ready)
				_overallStatusLabel!.Text = ant.CapabilityFlags is null
					? "Telemetry connected; FE-C capability response was not received. Wodra will use a compatibility control attempt during the ride. Verify resistance on the trainer."
					: "Trainer telemetry is connected. Control status is reported separately; verify resistance on the trainer.";
		}
		if (_diagnosticsLabel?.Visible == true)
			_diagnosticsLabel.Text = $"Device: {(client is AntFeCTrainerClient antForDiagnostics ? antForDiagnostics.ConnectedDeviceName : _realTrainerClient?.ConnectedDeviceName) ?? "unknown"}\nProtocol: {protocolName}\nCapabilities: {(client is AntFeCTrainerClient antFeC ? antFeC.CapabilitiesDescription : "FTMS control")}\nLink: {(client.IsConnected ? "connected" : "disconnected")}\nLast telemetry: {(telemetry.HasReceivedMeasurement ? telemetry.Timestamp.ToLocalTime().ToString("T") : "not received")}\nControl ready: {_connectionState.Phase == TrainerConnectionPhase.Ready}";
	}

	private static string FormatReading(TelemetryReading reading, string unit, bool stationary) => reading.State switch
	{
		TelemetryReadingState.Awaiting => "Waiting for the first reading",
		TelemetryReadingState.Unsupported => "Not provided by this trainer",
		TelemetryReadingState.Stale => "No recent data · pedal or reconnect",
		_ when reading.Value == 0 && stationary => $"0 {unit} · stationary",
		_ => $"{reading.Value} {unit}"
	};

	private void HandleTrainerDisconnected(long attemptId)
	{
		if (_intentionalDisconnect || !_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Disconnected, "Trainer connection was lost.")) return;
		if (_realTrainerClient is { } lostClient && _selectedTrainer is null && lostClient.ConnectedBluetoothAddress is { } address)
			_selectedTrainer = new BleDiscoveredDevice(address, lostClient.ConnectedDeviceName ?? "Trainer", [], 0);
		_continueButton!.Disabled = true;
		_connectButton!.Text = "Retry";
		_connectButton.Disabled = true;
		_disconnectButton!.Disabled = true;
		_connectButton.Show();
		_disconnectButton.Hide();
		_changeTrainerButton!.Hide();
		_protocolStatusLabel!.Text = "Bluetooth FTMS · Connection lost";
		_trainerCardStatus!.Text = "Connection lost · reconnecting";
		_powerStatusLabel!.Text = "Connection lost · reconnecting";
		_cadenceStatusLabel!.Text = "Connection lost · reconnecting";
		_overallStatusLabel!.Text = "Trainer connection lost. Trying to reconnect; you can retry manually if needed.";
		(_hudController as HudController)?.SetStatus("Trainer connection lost. Rider input is paused while reconnecting.");
		(_hudController as HudController)?.SetTrainerRecoveryAction("Trainer connection lost. Searching for your trainer…", null);
		if (_recoveryTask is null)
		{
			_recoveryCancellation?.Dispose();
			_recoveryCancellation = new CancellationTokenSource();
			_recoveryTask = RecoverTrainerAsync(attemptId, _recoveryCancellation.Token, manual: false);
		}
		GameLogger.Log("trainer_connection_lost", new { attemptId, selectedAddress = _selectedTrainer?.BluetoothAddress.ToString("X12"), selectedName = _selectedTrainer?.Name, recoveryStartedAt = DateTimeOffset.UtcNow });
	}

	private void HandleAntTrainerDisconnected(long attemptId)
	{
		if (_intentionalDisconnect || _antTrainerClient is null ||
			!_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Disconnected, "ANT+ FE-C trainer connection was lost.")) return;
		_continueButton!.Disabled = true;
		_connectButton!.Text = "Retry";
		_connectButton.Disabled = true;
		_disconnectButton!.Disabled = true;
		_connectButton.Show();
		_disconnectButton.Hide();
		_changeTrainerButton!.Hide();
		_protocolStatusLabel!.Text = "ANT+ FE-C · Connection lost";
		_trainerCardStatus!.Text = "Connection lost · recovering selected trainer";
		_capabilitiesLabel!.Text = "Trainer capabilities · connection lost";
		_powerStatusLabel!.Text = "Connection lost · reconnecting";
		_cadenceStatusLabel!.Text = "Connection lost · reconnecting";
		_overallStatusLabel!.Text = "ANT+ trainer connection lost. Trying the remembered trainer again.";
		(_hudController as HudController)?.SetStatus("ANT+ trainer connection lost. Rider input is paused while reconnecting.");
		if (_recoveryTask is null)
		{
			_recoveryCancellation?.Dispose();
			_recoveryCancellation = new CancellationTokenSource();
			_recoveryTask = RecoverAntTrainerAsync(attemptId, _recoveryCancellation.Token);
		}
		GameLogger.Log("trainer_connection_lost", new { attemptId, protocol = "ANT+ FE-C", recoveryStartedAt = DateTimeOffset.UtcNow });
	}

	private async Task RecoverAntTrainerAsync(long attemptId, CancellationToken cancellationToken)
	{
		var client = _antTrainerClient;
		if (client is null) { CompleteRecovery(); return; }
		var result = await TrainerRecoveryLoop.RunAsync(async (attempt, token) =>
		{
			if (_intentionalDisconnect || !_connectionState.IsCurrent(attemptId)) return false;
			_overallStatusLabel!.Text = $"Searching for the remembered ANT+ trainer ({attempt}/{MaximumAutomaticReconnects})…";
			try
			{
				await client.DisconnectAsync(token);
				await client.ConnectAsync(token);
				if (!_connectionState.IsCurrent(attemptId) || _intentionalDisconnect) return false;
				if (_rideSessionNode is not null) await _rideSessionNode.ReapplyCurrentTrainerSettingsAsync();
				_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Ready);
				ShowReadyUi();
				(_hudController as HudController)?.SetStatus("ANT+ trainer reconnected. Current ride settings were restored.");
				GameLogger.Log("trainer_recovery_restored", new { attemptId, attempt, protocol = "ANT+ FE-C" });
				return true;
			}
			catch (OperationCanceledException) { throw; }
			catch (Exception ex)
			{
				GameLogger.Log("trainer_recovery_attempt_failed", new { attemptId, attempt, protocol = "ANT+ FE-C", message = ex.Message });
				try { await client.DisconnectAsync(CancellationToken.None); } catch { }
				return false;
			}
		}, TrainerRecoveryPolicy.MaximumAutomaticAttempts, TrainerRecoveryPolicy.AutomaticRecoveryWindow,
			TrainerRecoveryPolicy.DelayBeforeAttempt, cancellationToken,
			shouldContinue: () => !_intentionalDisconnect && _connectionState.IsCurrent(attemptId));

		if (result.Outcome == TrainerRecoveryOutcome.Expired && _connectionState.IsCurrent(attemptId))
		{
			_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Failed, "Automatic ANT+ recovery expired.");
			_overallStatusLabel!.Text = "ANT+ trainer was not found. Wake it and retry the connection.";
			_protocolStatusLabel!.Text = "ANT+ FE-C · Retry available";
			_connectButton!.Text = "Retry";
			_connectButton.Disabled = false;
			(_hudController as HudController)?.SetTrainerRecoveryAction("ANT+ trainer was not found. Retry when it is awake.",
				() => { CompleteRecovery(); _ = StartDiscoveryAsync(); });
		}
		CompleteRecovery();
	}

	private async Task RecoverTrainerAsync(long attemptId, CancellationToken cancellationToken, bool manual)
	{
		var client = _realTrainerClient;
		var recoveryStartedAt = DateTimeOffset.UtcNow;
		if (client is null || _selectedTrainer is null)
		{
				CompleteRecovery();
				return;
		}

		var scheduledDelay = TimeSpan.Zero;
		var result = await TrainerRecoveryLoop.RunAsync(
			async (attempt, token) =>
			{
				var attemptStartedAt = DateTimeOffset.UtcNow;
				var elapsedMs = (attemptStartedAt - recoveryStartedAt).TotalMilliseconds;
				var target = _selectedTrainer;
				if (target is null || _intentionalDisconnect || !_connectionState.IsCurrent(attemptId)) return false;
				var identity = new { address = target.BluetoothAddress.ToString("X12"), name = target.Name };
				var stage = "dispose_stale_ble_gatt_resources";
				_overallStatusLabel!.Text = $"Looking for {target.Name} again ({attempt}/{MaximumAutomaticReconnects})…";
				_protocolStatusLabel!.Text = $"Bluetooth FTMS · Rediscovering ({attempt}/{MaximumAutomaticReconnects})";
				GameLogger.Log("trainer_recovery_attempt_started", new { attemptId, attempt, manual, attemptStartedAt, elapsedMs, selectedDevice = identity });
				try
				{
					// Do not reuse the disconnected BluetoothLEDevice or any GATT service/characteristic handles.
					client.SetOperationStage(stage);
					await client.DisconnectAsync(token);
					stage = "trainer_advertisement_discovery";
					client.SetOperationStage(stage);
					var discovered = await client.ScanForDevicesAsync(TrainerRecoveryPolicy.DiscoveryDuration, token);
					var returning = TrainerRecoveryPolicy.SelectReturningTrainer(discovered,
						target.BluetoothAddress, target.Name);
					GameLogger.Log("trainer_recovery_discovery", new
					{
						attemptId, attempt, selectedDevice = identity,
						compatibleCount = discovered.Count,
						candidates = discovered.Select(device => new { address = device.BluetoothAddress.ToString("X12"), device.Name, device.Rssi }).ToArray(),
						selected = returning is null ? null : new { address = returning.BluetoothAddress.ToString("X12"), returning.Name, returning.Rssi },
						discoveryCompletedAt = DateTimeOffset.UtcNow
					});
					if (returning is null)
					{
						_overallStatusLabel.Text = $"Waiting for {target.Name} to power on and advertise…";
						GameLogger.Log("trainer_recovery_attempt_failed", new
						{
							attemptId, attempt, manual, failedAt = DateTimeOffset.UtcNow,
							elapsedMs = (DateTimeOffset.UtcNow - recoveryStartedAt).TotalMilliseconds,
							stage = stage, reason = "selected_trainer_not_advertising", selectedDevice = identity
						});
						return false;
					}

					stage = "fresh_ble_device_and_ftms_gatt_setup";
					await ConfigureClientAsync(client, returning.BluetoothAddress, attemptId, token, markReady: false);
					if (!_connectionState.IsCurrent(attemptId) || _intentionalDisconnect) return false;
					stage = "reapply_current_ride_settings";
					if (_rideSessionNode is not null) await _rideSessionNode.ReapplyCurrentTrainerSettingsAsync();
					if (!_connectionState.IsCurrent(attemptId) || _intentionalDisconnect) return false;

					client.MarkReady();
					_selectedTrainer = returning with { Name = string.IsNullOrWhiteSpace(returning.Name) ? client.ConnectedDeviceName ?? returning.Name : returning.Name };
					try
					{
						GameBootstrap.Settings.LastTrainerBluetoothAddress = returning.BluetoothAddress;
						GameBootstrap.Settings.Save();
					}
					catch (Exception settingsError) { GameLogger.Log("trainer_preference_save_failed", new { message = settingsError.Message }); }
					_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Ready);
					ShowReadyUi();
					(_hudController as HudController)?.SetStatus("Trainer reconnected. Current ride settings were restored.");
					(_hudController as HudController)?.SetTrainerRecoveryAction(null, null);
					GameLogger.Log("trainer_recovery_restored", new
					{
						attemptId, attempt, manual, startedAt = attemptStartedAt,
						restoredAt = DateTimeOffset.UtcNow,
						elapsedMs = (DateTimeOffset.UtcNow - recoveryStartedAt).TotalMilliseconds,
						selectedDevice = identity, address = returning.BluetoothAddress.ToString("X12"), name = _selectedTrainer.Name
					});
					return true;
				}
				catch (OperationCanceledException) { throw; }
				catch (Exception ex)
				{
					GameLogger.Log("trainer_recovery_attempt_failed", new
					{
						attemptId, attempt, manual, failedAt = DateTimeOffset.UtcNow,
						elapsedMs = (DateTimeOffset.UtcNow - recoveryStartedAt).TotalMilliseconds,
						stage = client.LastConnectionFailureStage ?? client.CurrentOperationStage ?? stage,
						selectedDevice = identity, message = ex.Message, exceptionType = ex.GetType().FullName
					});
					try { await client.DisconnectAsync(CancellationToken.None); }
					catch (Exception cleanupError) { GameLogger.Log("trainer_recovery_cleanup_failed", new { attemptId, attempt, message = cleanupError.Message }); }
					return false;
				}
			},
			TrainerRecoveryPolicy.MaximumAutomaticAttempts,
			TrainerRecoveryPolicy.AutomaticRecoveryWindow,
			attempt =>
			{
				scheduledDelay = TrainerRecoveryPolicy.DelayBeforeAttempt(attempt);
				GameLogger.Log("trainer_recovery_attempt_scheduled", new { attemptId, attempt, manual, scheduledAt = DateTimeOffset.UtcNow, delayMs = scheduledDelay.TotalMilliseconds, selectedAddress = _selectedTrainer?.BluetoothAddress.ToString("X12"), selectedName = _selectedTrainer?.Name });
				return scheduledDelay;
			},
			cancellationToken,
			shouldContinue: () => !_intentionalDisconnect && _connectionState.IsCurrent(attemptId));

		if (result.Outcome == TrainerRecoveryOutcome.Expired && _connectionState.IsCurrent(attemptId) && !_intentionalDisconnect)
		{
			_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Failed, "Automatic reconnect attempts were exhausted.");
			_overallStatusLabel!.Text = "Could not reconnect yet. Check trainer power, then Retry to keep searching while your ride continues.";
			_protocolStatusLabel!.Text = "Bluetooth FTMS · Not connected";
			_connectButton!.Text = "Retry";
			_connectButton.Disabled = false;
			_changeTrainerButton!.Disabled = false;
			(_hudController as HudController)?.SetStatus("Trainer disconnected. Ride and recording continue; trainer input is paused.");
			(_hudController as HudController)?.SetTrainerRecoveryAction(
				"Trainer not found yet. Check its power and retry without ending the ride.",
				StartManualRecoveryFromRide);
		}
		else if (result.Outcome == TrainerRecoveryOutcome.Cancelled && !_intentionalDisconnect && _connectionState.IsCurrent(attemptId))
			GameLogger.Log("trainer_recovery_cancelled", new { attemptId, manual, attempts = result.Attempts, completedAt = DateTimeOffset.UtcNow });
		CompleteRecovery();
		GameLogger.Log("trainer_recovery_window_finished", new { attemptId, manual, outcome = result.Outcome.ToString(), attempts = result.Attempts, lastFailure = result.LastFailure, startedAt = recoveryStartedAt, completedAt = DateTimeOffset.UtcNow });
	}

	private void StartManualRecoveryFromRide()
	{
		if (_intentionalDisconnect || _recoveryTask is not null || _realTrainerClient is null || _selectedTrainer is null) return;
		var attemptId = _connectionState.AttemptId;
		_connectionState.SetPhase(attemptId, TrainerConnectionPhase.Disconnected, "Rider requested trainer recovery.");
		_recoveryCancellation?.Dispose();
		_recoveryCancellation = new CancellationTokenSource();
		(_hudController as HudController)?.SetTrainerRecoveryAction("Retrying trainer discovery…", null);
		_recoveryTask = RecoverTrainerAsync(attemptId, _recoveryCancellation.Token, manual: true);
	}

	private void CompleteRecovery()
	{
		_recoveryTask = null;
		_recoveryCancellation?.Dispose();
		_recoveryCancellation = null;
	}

	private void OnCancelPressed()
	{
		_attemptCancellation?.Cancel();
		CancelOptionalDiscovery();
		if (!_attemptInProgress) return;
		_overallStatusLabel!.Text = "Cancelling trainer setup…";
	}

	private void CancelOptionalDiscovery()
	{
		_heartRateScanCancellation?.Cancel();
		_steeringScanCancellation?.Cancel();
		_heartRateConnectionCancellation?.Cancel();
		_steeringConnectionCancellation?.Cancel();
	}

	private void OnChangeTrainerPressed()
	{
		_ = ChangeTrainerAsync();
	}

	private async Task ChangeTrainerAsync()
	{
		if (_attemptInProgress) { OnCancelPressed(); return; }
		(_hudController as HudController)?.SetTrainerRecoveryAction(null, null);
		_intentionalDisconnect = true;
		_connectionState.Invalidate();
		_attemptCancellation?.Cancel();
		if (_attemptTask is { } attempt) { try { await attempt; } catch { } }
		_recoveryCancellation?.Cancel();
		if (_recoveryTask is { } recovery) { try { await recovery; } catch { } }
		if (_realTrainerClient is not null)
		{
			await ReleaseClientAsync(_realTrainerClient);
			if (ReferenceEquals(GameBootstrap.TrainerClient, _realTrainerClient)) GameBootstrap.ResetSession();
			_realTrainerClient = null;
		}
		if (GameBootstrap.Settings.Trainer.ProtocolPreference == TrainerProtocolPreference.AntFeC)
		{
			GameBootstrap.Settings.Trainer.LastAntDeviceNumber = null;
			GameBootstrap.Settings.Trainer.LastAntDeviceType = null;
			GameBootstrap.Settings.Trainer.LastAntTransmissionType = null;
			try { GameBootstrap.Settings.Save(); }
			catch (Exception ex) { GameLogger.Log("trainer_preference_save_failed", new { message = ex.Message }); }
			GameLogger.Log("ant_remembered_identity_cleared", new { reason = "rider_requested_find_another_trainer" });
		}
		if (_antTrainerClient is { } antClient)
		{
			if (_antDisconnectedHandler is not null) antClient.Disconnected -= _antDisconnectedHandler;
			await antClient.DisconnectAsync();
			if (ReferenceEquals(GameBootstrap.TrainerClient, antClient)) GameBootstrap.ResetSession();
			_antTrainerClient = null;
		}
		_intentionalDisconnect = false;
		ResetUi();
		_attemptTask = StartDiscoveryAsync();
		await _attemptTask;
	}

	private async Task DisconnectTrainerAsync()
	{
		(_hudController as HudController)?.SetTrainerRecoveryAction(null, null);
		if (_attemptInProgress) _attemptCancellation?.Cancel();
		_intentionalDisconnect = true;
		_connectionState.Invalidate();
		_attemptCancellation?.Cancel();
		if (_attemptTask is { } attempt) { try { await attempt; } catch { } }
		_recoveryCancellation?.Cancel();
		if (_recoveryTask is { } recovery) { try { await recovery; } catch { } }
		if (_realTrainerClient is { } client)
		{
			await ReleaseClientAsync(client);
			if (ReferenceEquals(GameBootstrap.TrainerClient, client)) GameBootstrap.ResetSession();
		}
		if (_antTrainerClient is { } antClient)
		{
			if (_antDisconnectedHandler is not null) antClient.Disconnected -= _antDisconnectedHandler;
			await antClient.DisconnectAsync();
			if (ReferenceEquals(GameBootstrap.TrainerClient, antClient)) GameBootstrap.ResetSession();
		}
		_realTrainerClient = null;
		_antTrainerClient = null;
		_recoveryCancellation?.Dispose();
		_recoveryCancellation = null;
		_intentionalDisconnect = false;
		_attemptInProgress = false;
		_awaitingDeviceChoice = false;
		_awaitingAntDeviceChoice = false;
		_discovered = [];
		_antDiscovered = [];
		ResetUi();
		_connectionState.SetPhase(_connectionState.AttemptId, TrainerConnectionPhase.IntentionalDisconnect);
		_overallStatusLabel!.Text = "Trainer disconnected. Connect again whenever you are ready.";
		_protocolStatusLabel!.Text = $"{ProtocolPreferenceLabel(GameBootstrap.Settings.Trainer.ProtocolPreference)} · Disconnected by rider";
	}

	/// <summary>Called by ride shutdown so the panel owner can suppress recovery and release its client.</summary>
	public async Task DisconnectForMainMenuAsync(WindowsBleTrainerClient client)
	{
		(_hudController as HudController)?.SetTrainerRecoveryAction(null, null);
		_intentionalDisconnect = true;
		_connectionState.Invalidate();
		_attemptCancellation?.Cancel();
		if (_attemptTask is { } attempt) { try { await attempt; } catch { } }
		_recoveryCancellation?.Cancel();
		if (_recoveryTask is { } recovery) { try { await recovery; } catch { } }
		await ReleaseClientAsync(client);
		if (ReferenceEquals(_realTrainerClient, client)) _realTrainerClient = null;
		_attemptInProgress = false;
		_connectionState.SetPhase(_connectionState.AttemptId, TrainerConnectionPhase.IntentionalDisconnect);
		_intentionalDisconnect = false;
	}

	public async Task DisconnectForMainMenuAsync(AntFeCTrainerClient client)
	{
		_intentionalDisconnect = true;
		_connectionState.Invalidate();
		_attemptCancellation?.Cancel();
		if (_attemptTask is { } attempt) { try { await attempt; } catch { } }
		_recoveryCancellation?.Cancel();
		if (_recoveryTask is { } recovery) { try { await recovery; } catch { } }
		await client.DisconnectAsync();
		if (_antDisconnectedHandler is not null) client.Disconnected -= _antDisconnectedHandler;
		if (ReferenceEquals(_antTrainerClient, client)) _antTrainerClient = null;
		_attemptInProgress = false;
		_connectionState.SetPhase(_connectionState.AttemptId, TrainerConnectionPhase.IntentionalDisconnect);
		_intentionalDisconnect = false;
	}

	private async Task ReleaseClientAsync(WindowsBleTrainerClient client)
	{
		try { await client.DisconnectAsync(); }
		catch (Exception ex) { GameLogger.Log("trainer_client_cleanup_failed", new { message = ex.Message }); }
	}

	private void OnContinuePressed()
	{
		if (!_connectionState.CanContinue || _connectionState.Phase != TrainerConnectionPhase.Ready || (_antTrainerClient?.IsReady != true && _realTrainerClient?.IsReady != true))
		{
			_continueButton!.Disabled = true;
			_overallStatusLabel!.Text = "Trainer is not ready. Select Retry to reconnect before continuing.";
			_connectButton!.Disabled = false;
			return;
		}
		if (_antTrainerClient is { CanStartControlledRide: false })
		{
			_continueButton!.Disabled = true;
			_overallStatusLabel!.Text = "This trainer reports that simulation control is unsupported, so a controlled ride cannot start.";
			return;
		}
		if (_routeSelectionPanel is null) { _overallStatusLabel!.Text = "Route selection is unavailable."; return; }
		Hide();
		_routeSelectionPanel.ShowRouteSelection();
	}

	private void OnBackPressed()
	{
		_attemptCancellation?.Cancel();
		CancelOptionalDiscovery();
		if (_connectionState.Phase is TrainerConnectionPhase.Scanning or TrainerConnectionPhase.Connecting or TrainerConnectionPhase.SettingUp)
			_connectionState.Invalidate();
		_hudController?.Hide();
		Hide();
		_startPanel?.Show();
	}

	private void ToggleDiagnostics()
	{
		var show = !_diagnosticsLabel!.Visible;
		_diagnosticsLabel.Visible = show;
		_diagnosticsButton!.Text = show ? "Hide technical details" : "Technical details";
		RefreshTelemetryUi();
	}

	private bool SetPhase(long attemptId, TrainerConnectionPhase phase) => _connectionState.SetPhase(attemptId, phase);
	public override void _ExitTree()
	{
		_attemptCancellation?.Cancel();
		_heartRateScanCancellation?.Cancel();
		_steeringScanCancellation?.Cancel();
		_heartRateConnectionCancellation?.Cancel();
		_steeringConnectionCancellation?.Cancel();
		_steeringReconnectCancellation?.Cancel();
		_heartRateClient?.Dispose();
		if (_steeringClient is not null) _ = _steeringClient.DisposeAsync();
		if (ReferenceEquals(GameBootstrap.HeartRateClient, _heartRateClient)) GameBootstrap.HeartRateClient = null;
	}
	private static string DisplayName(BleDiscoveredDevice device) => string.IsNullOrWhiteSpace(device.Name) ? "Bluetooth trainer" : device.Name;

	private string AntDeviceDisplayName(AntFeCDeviceIdentity device)
	{
		if (!_antDeviceInfo.TryGetValue(device, out var info)) return device.DisplayName;
		var details = new System.Collections.Generic.List<string>();
		if (info.ManufacturerId is > 0 and < ushort.MaxValue) details.Add($"manufacturer {info.ManufacturerId}");
		if (info.ProductId is > 0 and < ushort.MaxValue) details.Add($"product {info.ProductId}");
		return details.Count == 0 ? device.DisplayName : $"{string.Join(", ", details)} · {device.DisplayName}";
	}
}
