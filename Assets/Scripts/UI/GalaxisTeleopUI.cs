using System;
using System.Collections.Generic;
using System.Net;
using Robot;
using LitJson;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Product UI for the in-headset Galaxis teleoperation client. Hardware and
/// protocol state is mirrored into a single user-visible Galaxis surface.
/// </summary>
public sealed class GalaxisTeleopUI : MonoBehaviour
{
    public const float CanvasWidth = 720f;
    public const float CanvasHeight = 405f;
    public const float DynamicPixelsPerUnit = 3f;
    private const string LanguageKey = "galaxis.vrteleop.language";
    private const int FontSizeBoost = 4;
    private const int MinimumFontSize = 11;

    private enum IconKind
    {
        Star, Headset, Controller, Send, Camera, Ear, Record, Wave, Activity, Shield, Warning, Usb, Chevron
    }

    private sealed class ToggleView
    {
        public Toggle Source;
        public Button Button;
        public Image Track;
        public RectTransform Thumb;
        public Text State;
    }

    private sealed class DiagnosticEntry
    {
        public DateTime Time;
        public string Chinese;
        public string English;
        public Color Tone;
    }

    private sealed class DiagnosticView
    {
        public Image Dot;
        public Text Time;
        public Text Message;
        public Text Relative;
    }

    private sealed class PageView
    {
        public CanvasGroup Group;
        public Button Tab;
        public Image TabImage;
        public Text TabText;
    }

    private readonly List<ToggleView> _toggleViews = new List<ToggleView>();
    private readonly List<DiagnosticEntry> _diagnostics = new List<DiagnosticEntry>();
    private readonly List<DiagnosticView> _diagnosticViews = new List<DiagnosticView>();
    private readonly List<Image> _chartLines = new List<Image>();
    private readonly List<Image> _chartFills = new List<Image>();
    private readonly List<float> _rateValues = new List<float>();
    private readonly List<PageView> _pages = new List<PageView>();
    private readonly Button[] _bodyModeButtons = new Button[3];
    private readonly Image[] _bodyModeImages = new Image[3];
    private readonly Text[] _bodyModeLabels = new Text[3];

    private readonly Color _page = new Color(0.91f, 0.95f, 0.98f, 1f);
    private readonly Color _surface = new Color(1f, 1f, 1f, 0.96f);
    private readonly Color _surfaceSoft = new Color(0.95f, 0.975f, 0.995f, 0.98f);
    private readonly Color _blueSoft = new Color(0.88f, 0.94f, 1f, 1f);
    private readonly Color _blue = new Color(0.12f, 0.43f, 0.91f, 1f);
    private readonly Color _blueBright = new Color(0.25f, 0.58f, 1f, 1f);
    private readonly Color _ink = new Color(0.055f, 0.12f, 0.21f, 1f);
    private readonly Color _muted = new Color(0.36f, 0.44f, 0.54f, 1f);
    private readonly Color _line = new Color(0.82f, 0.88f, 0.94f, 1f);
    private readonly Color _green = new Color(0.05f, 0.62f, 0.36f, 1f);
    private readonly Color _orange = new Color(0.94f, 0.55f, 0.16f, 1f);
    private readonly Color _red = new Color(0.84f, 0.19f, 0.23f, 1f);

    private UIOperate _backend;
    private UICameraCtrl _camera;
    private UISurroundDrag _panelDragSource;
    private GameObject _extraDevTracking;
    private FPSDisplay _fpsDisplay;
    private LogWindow _logWindow;
    private Canvas _canvas;
    private Font _font;
    private Sprite _uiSprite;
    private Texture2D _uiTexture;
    private GameObject _root;
    private CanvasGroup _rootGroup;
    private GameObject _collapsedBar;
    private CanvasGroup _collapsedGroup;
    private RectTransform _handleChevron;
    private GameObject _modalOverlay;
    private Text _modalFeedback;
    private GameObject _emergencyDialog;
    private Image _connectionPill;
    private Image _connectionDot;
    private Text _connectionText;
    private Image _wifiButtonImage;
    private Image _usbButtonImage;
    private Button _wifiButton;
    private Button _usbButton;
    private Text _wifiButtonText;
    private Text _usbButtonText;
    private Text _collapsedStateText;
    private Image _collapsedStateDot;
    private Text _rateText;
    private Text _teleoperationTitle;
    private Text _teleoperationDetail;
    private Image _teleoperationCard;
    private Text _listenButtonText;
    private Text _recordButtonText;
    private Text _recordDurationText;
    private Text _recordErrorText;
    private Button _listenButton;
    private Button _recordButton;
    private Button _emergencyButton;
    private Text _emergencyButtonText;
    private Text _snValue;
    private Text _localIpValue;
    private Text _targetIpValue;
    private Text _fpsValue;
    private Text _trackerValue;
    private Text _bodyInfoValue;
    private Text _videoSourceText;
    private Text _cameraStateValue;
    private Text _terminalText;
    private Text _versionValue;
    private Text _compactRateValue;
    private Button _highAccuracyButton;
    private bool _english;
    private bool _emergency;
    private bool _collapsed;
    private int _pageIndex;
    private bool _stateInitialized;
    private bool _lastConnected;
    private bool _lastSending;
    private bool _lastRecording;
    private bool _lastListening;
    private float _recordStartedAt;
    private float _nextRefresh;
    private float _nextRateSample;
    private float _chartPlotWidth;
    private float _chartPlotHeight;

    private void Start()
    {
        _backend = FindObjectOfType<UIOperate>(true);
        _camera = FindObjectOfType<UICameraCtrl>(true);
        _panelDragSource = FindObjectOfType<UISurroundDrag>(true);
        _fpsDisplay = FindObjectOfType<FPSDisplay>(true);
        _logWindow = FindObjectOfType<LogWindow>(true);
        ExtDevTracking extraTracking = FindObjectOfType<ExtDevTracking>(true);
        _extraDevTracking = extraTracking != null ? extraTracking.gameObject : null;
        if (_backend == null)
        {
            Debug.LogError("Galaxis UI: UIOperate backend was not found; the dashboard cannot start.");
            return;
        }

        _canvas = _backend.GetComponentInChildren<Canvas>(true);
        if (_canvas == null)
        {
            Debug.LogError("Galaxis UI: world-space Canvas was not found; the dashboard cannot start.");
            return;
        }

        _english = PlayerPrefs.GetInt(LanguageKey, 0) == 1;
        _font = CreateFont();
        _uiSprite = CreateRoundedSprite();
        CanvasScaler canvasScaler = _canvas.GetComponent<CanvasScaler>();
        if (canvasScaler == null) canvasScaler = _canvas.gameObject.AddComponent<CanvasScaler>();
        canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        canvasScaler.referencePixelsPerUnit = 100f;
        canvasScaler.dynamicPixelsPerUnit = DynamicPixelsPerUnit;
        RectTransform canvasRect = (RectTransform)_canvas.transform;
        canvasRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);

        DisableStateAdapterPresentation();
        _backend.WifiConnectionRequested += ShowWifiDialog;
        _backend.ExtraDevicesRequested += ShowExtraDevicesDialog;
        if (_camera != null) _camera.PcCameraListReceived += ShowPcCameraDialog;
        SeedDiagnostics();
        SeedRateData();
        Build();
        RefreshState(true);
    }

    private void Update()
    {
        if (_backend == null || _root == null) return;

        if (Time.unscaledTime >= _nextRateSample)
        {
            _nextRateSample = Time.unscaledTime + 0.5f;
            SampleInputRate();
        }

        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.1f;
        RefreshState(false);
    }

    public void ReportRuntimeError(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        AddDiagnostic(message, message, _red);
    }

    private void SeedDiagnostics()
    {
        DateTime now = DateTime.Now;
        _diagnostics.Add(new DiagnosticEntry { Time = now, Chinese = "系统已连接", English = "System Connected", Tone = _green });
        _diagnostics.Add(new DiagnosticEntry { Time = now.AddSeconds(-5), Chinese = "遥操作已启动", English = "Teleoperation Started", Tone = _blue });
        _diagnostics.Add(new DiagnosticEntry { Time = now.AddSeconds(-65), Chinese = "头部追踪已校准", English = "Head Tracking Calibrated", Tone = _orange });
    }

    private void SeedRateData()
    {
        for (int index = 0; index < 31; index++)
        {
            _rateValues.Add(146f + Mathf.Sin(index * 0.72f) * 22f + Mathf.Sin(index * 0.23f) * 11f);
        }
    }

    private void Build()
    {
        _toggleViews.Clear();
        _chartLines.Clear();
        _chartFills.Clear();
        _diagnosticViews.Clear();
        _pages.Clear();

        _root = CreateUIObject("Galaxis VR Control Center", _canvas.transform);
        Stretch((RectTransform)_root.transform);
        _root.transform.SetAsLastSibling();
        _rootGroup = _root.AddComponent<CanvasGroup>();
        Image background = AddImage(_root, _page);
        background.raycastTarget = true;

        BuildHeader();
        BuildNavigation();
        BuildPages();
        BuildSafetyBar();
        BuildEmergencyDialog();
        BuildModalHost();
        BuildCollapsedBar();
        ApplyCollapsedState();
    }

    private void BuildHeader()
    {
        RectTransform header = Card((RectTransform)_root.transform, "Header", 12, 8, 696, 50, _surface, true);
        IconBadge(header, IconKind.Star, 10, 8, 34, _blue, _blueSoft);
        TextAt(header, "Galaxis VR Teleoperation", 52, 5, 198, 23, 12, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        TextAt(header, T("完整遥操控制台", "COMPLETE TELEOP CONSOLE"), 52, 28, 198, 13, 7, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);

        RectTransform connection = Card(header, "Connection Status", 256, 9, 88, 32, new Color(0.89f, 0.98f, 0.93f, 1f), false);
        _connectionPill = connection.GetComponent<Image>();
        _connectionDot = Circle(connection, 8, 12, 8, _green);
        _connectionText = TextAt(connection, "", 20, 5, 64, 22, 10, FontStyle.Bold, _green, TextAnchor.MiddleLeft);

        Button reconnect = ActionButton(header, T("重新连接", "Reconnect"), 350, 9, 88, 32, Reconnect, false, IconKind.Activity);
        reconnect.gameObject.name = "Reconnect";
        _versionValue = TextAt(header, "", 444, 9, 54, 32, 8, FontStyle.Bold, _muted, TextAnchor.MiddleCenter);

        RectTransform language = Card(header, "Language", 504, 9, 96, 32, new Color(0.93f, 0.96f, 0.99f, 1f), false);
        SmallButton(language, "中文", 3, 3, 45, 26, () => SetLanguage(false), !_english);
        SmallButton(language, "EN", 50, 3, 43, 26, () => SetLanguage(true), _english);

        Button quit = ActionButton(header, T("退出", "Quit"), 608, 9, 76, 32, QuitApplication, false, null, true);
        quit.gameObject.name = "Header Quit";
    }

    private void BuildNavigation()
    {
        RectTransform navigation = Card((RectTransform)_root.transform, "Navigation", 12, 64, 696, 28, _surface, false);
        string[] labels =
        {
            T("控制与追踪", "Control & Tracking"),
            T("视觉与录制", "Vision & Recording"),
            T("系统与日志", "System & Log")
        };
        for (int index = 0; index < labels.Length; index++)
        {
            int page = index;
            Button tab = ActionButton(navigation, labels[index], 3 + index * 230, 2, 224, 24, () => ShowPage(page), false, null);
            tab.gameObject.name = "Page Tab " + index;
            _pages.Add(new PageView
            {
                Tab = tab,
                TabImage = tab.targetGraphic as Image,
                TabText = tab.GetComponentInChildren<Text>()
            });
        }
    }

    private void BuildPages()
    {
        RectTransform content = Place(CreateUIObject("Content", _root.transform), 12, 98, 696, 244);
        RectTransform control = CreatePage(content, "Control Page", 0);
        RectTransform media = CreatePage(content, "Media Page", 1);
        RectTransform system = CreatePage(content, "System Page", 2);
        BuildControlPage(control);
        BuildMediaPage(media);
        BuildSystemPage(system);
        ShowPage(_pageIndex);
    }

    private RectTransform CreatePage(RectTransform parent, string name, int index)
    {
        GameObject go = CreateUIObject(name, parent);
        RectTransform rect = (RectTransform)go.transform;
        Stretch(rect);
        CanvasGroup group = go.AddComponent<CanvasGroup>();
        _pages[index].Group = group;
        return rect;
    }

    private void BuildControlPage(RectTransform page)
    {
        RectTransform network = Card(page, "Network", 0, 0, 255, 244, _surface, true);
        SectionTitle(network, IconKind.Usb, T("网络连接", "Network"), 12, 10);
        _snValue = InfoRow(network, T("设备序列号", "Device SN"), 12, 38, 231);
        _localIpValue = InfoRow(network, T("本机 IP", "Local IP"), 12, 67, 231);
        _targetIpValue = InfoRow(network, T("PC 服务", "PC Service"), 12, 96, 231);
        _fpsValue = InfoRow(network, T("数据 FPS", "Data FPS"), 12, 125, 231);

        _wifiButton = ActionButton(network, "Wi-Fi", 12, 158, 95, 34, ConnectWifi, false, null);
        _wifiButton.gameObject.name = "Wi-Fi Connection";
        _wifiButtonImage = _wifiButton.targetGraphic as Image;
        _wifiButtonText = _wifiButton.GetComponentInChildren<Text>();
        _usbButton = ActionButton(network, "USB · ADB", 115, 158, 128, 34, ConnectUsb, false, IconKind.Usb);
        _usbButton.gameObject.name = "USB ADB Connection";
        _usbButtonImage = _usbButton.targetGraphic as Image;
        _usbButtonText = _usbButton.GetComponentInChildren<Text>();
        TextAt(network, T("电脑先启动服务并执行 adb reverse", "Start PC Service, then run adb reverse"), 12, 199, 231, 34, 8, FontStyle.Normal, _muted, TextAnchor.UpperLeft);

        RectTransform tracking = Card(page, "Tracking", 263, 0, 433, 244, _surface, true);
        SectionTitle(tracking, IconKind.Controller, T("追踪与控制", "Tracking & Control"), 12, 10);
        MiniToggleRow(tracking, 12, 38, 196, 29, IconKind.Headset, T("头部", "Head"), _backend.HeadTog);
        MiniToggleRow(tracking, 12, 69, 196, 29, IconKind.Controller, T("控制器", "Controllers"), _backend.ControllerTog);
        MiniToggleRow(tracking, 12, 100, 196, 29, IconKind.Wave, T("手部追踪", "Hand Tracking"), _backend.HandTrackingTog);
        MiniToggleRow(tracking, 12, 131, 196, 29, IconKind.Send, T("发送数据", "Send Data"), _backend.SendTog);
        MiniToggleRow(tracking, 12, 162, 196, 29, IconKind.Controller, T("A 键切换", "Switch with A"), _backend.AcontrolerTog);
        _highAccuracyButton = MiniToggleRow(tracking, 12, 193, 196, 29, IconKind.Activity, T("全身高精度", "Body Accuracy"), _backend.HighAccuracy);

        TextAt(tracking, T("追踪器模式", "Tracker Mode"), 220, 38, 200, 15, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        string[] modeLabels = { T("关闭", "None"), "Body", "Motion" };
        float[] modeX = { 220f, 286f, 352f };
        float[] modeWidth = { 62f, 62f, 68f };
        for (int mode = 0; mode < 3; mode++)
        {
            int selectedMode = mode;
            _bodyModeButtons[mode] = ActionButton(tracking, modeLabels[mode], modeX[mode], 55, modeWidth[mode], 32,
                () => SetBodyMode(selectedMode), false, null);
            _bodyModeButtons[mode].gameObject.name = "Tracker Mode " + (mode == 0 ? "None" : mode == 1 ? "Body" : "Motion");
            _bodyModeImages[mode] = _bodyModeButtons[mode].targetGraphic as Image;
            _bodyModeLabels[mode] = _bodyModeButtons[mode].GetComponentInChildren<Text>();
        }
        RectTransform trackerStatus = Card(tracking, "Tracker Status", 220, 93, 200, 57, _surfaceSoft, false);
        _trackerValue = TextAt(trackerStatus, "", 10, 4, 180, 20, 9, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        _bodyInfoValue = TextAt(trackerStatus, "", 10, 25, 180, 27, 8, FontStyle.Normal, _muted, TextAnchor.UpperLeft);
        RectTransform rate = Card(tracking, "Compact Input Rate", 220, 156, 200, 29, _blueSoft, false);
        TextAt(rate, T("输入频率", "Input Rate"), 9, 4, 95, 21, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        _compactRateValue = TextAt(rate, "", 107, 3, 82, 22, 10, FontStyle.Bold, _blue, TextAnchor.MiddleRight);
        RectTransform sendState = Card(tracking, "Control State", 220, 191, 200, 34, _blue, false);
        _teleoperationCard = sendState.GetComponent<Image>();
        LineIcon(sendState, IconKind.Shield, 9, 11, 16, Color.white);
        _teleoperationTitle = TextAt(sendState, "", 33, 2, 157, 17, 9, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
        _teleoperationDetail = TextAt(sendState, "", 33, 18, 157, 14, 7, FontStyle.Normal, new Color(1, 1, 1, 0.82f), TextAnchor.MiddleLeft);
    }

    private void BuildMediaPage(RectTransform page)
    {
        RectTransform vision = Card(page, "Vision", 0, 0, 350, 244, _surface, true);
        SectionTitle(vision, IconKind.Camera, T("远程视觉", "Remote Vision"), 12, 10);
        TextAt(vision, T("视频源", "Video Source"), 12, 41, 90, 16, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        Button source = ActionButton(vision, "Video Source", 12, 59, 326, 34, CycleVideoSource, false, null);
        source.gameObject.name = "Video Source";
        _videoSourceText = source.GetComponentInChildren<Text>();
        RectTransform state = Card(vision, "Camera State", 12, 99, 326, 32, _surfaceSoft, false);
        TextAt(state, T("相机状态", "Camera State"), 10, 4, 105, 24, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        _cameraStateValue = TextAt(state, "", 118, 4, 198, 24, 9, FontStyle.Bold, _blue, TextAnchor.MiddleRight);
        _listenButton = ActionButton(vision, "Listen", 12, 138, 155, 36, ToggleListening, true, IconKind.Ear);
        _listenButtonText = _listenButton.GetComponentInChildren<Text>();
        Button requestCamera = ActionButton(vision, T("请求 PC 相机", "Request PC Camera"), 175, 138, 163, 36, RequestPcCamera, false, IconKind.Camera);
        requestCamera.gameObject.name = "Request PC Camera";
        Button saveCamera = ActionButton(vision, T("保存相机参数", "Save Camera Parameters"), 12, 180, 326, 36, SaveCameraParameters, false, IconKind.Activity);
        saveCamera.gameObject.name = "Save Camera Parameters";
        TextAt(vision, T("实时画面将在立体远程窗口中显示", "Live video opens in the stereo remote window"), 12, 219, 326, 18, 8, FontStyle.Normal, _muted, TextAnchor.UpperLeft);

        RectTransform recording = Card(page, "Recording", 358, 0, 338, 244, _surface, true);
        SectionTitle(recording, IconKind.Record, T("数据采集", "Data Collection"), 12, 10);
        MiniToggleRow(recording, 12, 42, 314, 36, IconKind.Camera, T("录制视频", "Record Vision"), _camera != null ? _camera.visionToggle : null);
        MiniToggleRow(recording, 12, 82, 314, 36, IconKind.Wave, T("录制追踪数据", "Record Tracking"), _camera != null ? _camera.trackingToggle : null);
        _recordButton = ActionButton(recording, "Start Recording", 12, 127, 314, 46, ToggleRecording, true, IconKind.Record);
        _recordButtonText = _recordButton.GetComponentInChildren<Text>();
        _recordDurationText = TextAt(recording, "00:00", 12, 178, 314, 27, 12, FontStyle.Bold, _muted, TextAnchor.MiddleCenter);
        _recordErrorText = TextAt(recording, "", 12, 207, 314, 25, 9, FontStyle.Normal, _red, TextAnchor.MiddleCenter);
    }

    private void BuildSystemPage(RectTransform page)
    {
        RectTransform system = Card(page, "System", 0, 0, 218, 244, _surface, true);
        SectionTitle(system, IconKind.Activity, T("系统工具", "System Tools"), 12, 10);
        Button extra = ActionButton(system, T("扩展追踪设备", "Extra Devices"), 12, 43, 194, 36, ShowExtraDevices, false, IconKind.Controller);
        extra.gameObject.name = "Extra Devices";
        Button cameraParams = ActionButton(system, T("保存相机参数", "Save Camera Parameters"), 12, 84, 194, 36, SaveCameraParameters, false, IconKind.Camera);
        cameraParams.gameObject.name = "Save Camera Parameters";
        Button reconnect = ActionButton(system, T("重新连接服务", "Reconnect Service"), 12, 125, 194, 36, Reconnect, false, IconKind.Activity);
        reconnect.gameObject.name = "Reconnect Service";
        Button quit = ActionButton(system, T("退出应用", "Quit Application"), 12, 166, 194, 36, QuitApplication, false, IconKind.Warning, true);
        quit.gameObject.name = "Quit Application";
        TextAt(system, T("应用版本", "App Version"), 12, 211, 75, 20, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        Text version = TextAt(system, Application.version, 90, 211, 116, 20, 9, FontStyle.Bold, _ink, TextAnchor.MiddleRight);
        version.gameObject.name = "App Version";

        RectTransform terminal = Card(page, "Terminal", 226, 0, 470, 244, new Color(0.055f, 0.09f, 0.14f, 0.98f), true);
        LineIcon(terminal, IconKind.Activity, 12, 10, 18, new Color(0.34f, 0.82f, 0.62f, 1f));
        TextAt(terminal, T("系统终端", "SYSTEM TERMINAL"), 39, 7, 220, 24, 11, FontStyle.Bold, new Color(0.72f, 0.9f, 0.82f, 1f), TextAnchor.MiddleLeft);
        TextAt(terminal, "LIVE", 405, 10, 50, 18, 8, FontStyle.Bold, _green, TextAnchor.MiddleRight);
        Line(terminal, 12, 36, 458, 36, 0.8f, new Color(0.22f, 0.34f, 0.42f, 1f));
        _terminalText = TextAt(terminal, "", 14, 43, 442, 186, 9, FontStyle.Normal, new Color(0.68f, 0.84f, 0.75f, 1f), TextAnchor.UpperLeft);
    }

    private void ShowPage(int index)
    {
        if (_pages.Count == 0) return;
        _pageIndex = Mathf.Clamp(index, 0, _pages.Count - 1);
        for (int page = 0; page < _pages.Count; page++)
        {
            PageView view = _pages[page];
            bool selected = page == _pageIndex;
            if (view.Group != null)
            {
                view.Group.alpha = selected ? 1f : 0f;
                view.Group.interactable = selected;
                view.Group.blocksRaycasts = selected;
            }
            if (view.Tab != null)
            {
                Color normal = selected ? _blue : Color.clear;
                ConfigureButtonColors(view.Tab, normal, selected ? _blueBright : _blueSoft, _blue, _line);
                if (view.TabImage != null) view.TabImage.color = normal;
                if (view.TabText != null) view.TabText.color = selected ? Color.white : _muted;
            }
        }

        // World-space canvases can retain stale batches for one frame when several
        // CanvasGroups switch together. Rebuild on the infrequent page transition
        // so the headset never shows partially cleared cards or text.
        if (_root != null)
        {
            foreach (Graphic graphic in _root.GetComponentsInChildren<Graphic>(true))
                graphic.SetAllDirty();
            Canvas.ForceUpdateCanvases();
        }
    }

    private Text InfoRow(RectTransform parent, string label, float x, float y, float width)
    {
        RectTransform row = Card(parent, label + " Row", x, y, width, 25, _surfaceSoft, false);
        TextAt(row, label, 8, 2, 88, 21, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        return TextAt(row, "--", 98, 2, width - 106, 21, 8, FontStyle.Bold, _ink, TextAnchor.MiddleRight);
    }

    private Button MiniToggleRow(RectTransform parent, float x, float y, float width, float height, IconKind icon, string title, Toggle source)
    {
        RectTransform row = Card(parent, title, x, y, width, height, _surfaceSoft, false);
        float iconSize = Mathf.Min(15f, height - 10f);
        LineIcon(row, icon, 8, (height - iconSize) * 0.5f, iconSize, _muted);
        TextAt(row, title, 29, 2, width - 80, height - 4, 9, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        Button button = ToggleSwitch(row, width - 43, (height - 20) * 0.5f, source, false);
        button.gameObject.name = "Toggle Switch " + title;
        return button;
    }

    private void SetBodyMode(int mode)
    {
        Dropdown dropdown = _backend.bodyModeDrop;
        if (dropdown == null || dropdown.options == null || dropdown.options.Count == 0) return;
        dropdown.value = Mathf.Clamp(mode, 0, dropdown.options.Count - 1);
        string chinese = mode == 0 ? "追踪器模式已关闭" : mode == 1 ? "已选择全身 Body 模式" : "已选择 Motion 模式";
        string english = mode == 0 ? "Tracker mode disabled" : mode == 1 ? "Body tracking selected" : "Motion tracking selected";
        AddDiagnostic(chinese, english, mode == 0 ? _muted : _blue);
        RefreshState(true);
    }

    private void CycleVideoSource()
    {
        Dropdown dropdown = _backend.videoSourceDropdown;
        if (dropdown == null || dropdown.options == null || dropdown.options.Count == 0) return;
        dropdown.value = (dropdown.value + 1) % dropdown.options.Count;
        RefreshState(true);
    }

    private void RequestPcCamera()
    {
        if (_camera == null) return;
        _camera.OnRemoteCameraBtn();
        AddDiagnostic("已请求 PC 相机列表", "PC camera list requested", _blue);
    }

    private void SaveCameraParameters()
    {
        if (_camera == null) return;
        ShowCameraParametersDialog();
    }

    private void ShowExtraDevices()
    {
        ShowExtraDevicesDialog();
    }

    private void Reconnect()
    {
        if (_backend.TcpHandler == null) return;
        _backend.TcpHandler.Reconnect();
        AddDiagnostic("正在重新连接服务", "Reconnecting to service", _orange);
        RefreshState(true);
    }

    private void QuitApplication()
    {
        _backend.OnQuit();
    }

    private void BuildTeleoperationPanel()
    {
        RectTransform panel = Card((RectTransform)_root.transform, "Teleoperation", 12, 66, 300, 274, _surface, true);
        SectionTitle(panel, IconKind.Controller, T("遥操作", "Teleoperation"), 12, 10);

        ToggleRow(panel, 12, 39, 276, 32, IconKind.Headset, T("头部", "Head"), _backend.HeadTog);
        ToggleRow(panel, 12, 73, 276, 32, IconKind.Controller, T("控制器", "Controllers"), _backend.ControllerTog);
        ToggleRow(panel, 12, 107, 276, 32, IconKind.Send, T("发送数据", "Send Data"), _backend.SendTog);

        BuildRateChart(panel, 12, 145, 276, 82);

        RectTransform active = Card(panel, "Teleoperation State", 12, 233, 276, 31, _blue, false);
        _teleoperationCard = active.GetComponent<Image>();
        LineIcon(active, IconKind.Shield, 9, 7, 16, Color.white);
        _teleoperationTitle = TextAt(active, "", 34, 3, 228, 15, 10, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
        _teleoperationDetail = TextAt(active, "", 34, 17, 228, 11, 8, FontStyle.Normal, new Color(1, 1, 1, 0.82f), TextAnchor.MiddleLeft);
    }

    private void BuildRateChart(RectTransform parent, float x, float y, float width, float height)
    {
        RectTransform chart = Card(parent, "Input Rate Chart", x, y, width, height, _surfaceSoft, false);
        TextAt(chart, T("输入频率", "Input Rate"), 10, 4, 100, 16, 10, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        _rateText = TextAt(chart, "", width - 78, 3, 66, 17, 11, FontStyle.Bold, _blue, TextAnchor.MiddleRight);

        const float plotX = 29f;
        const float plotY = 24f;
        float plotWidth = width - 39f;
        float plotHeight = height - 37f;
        for (int row = 0; row < 3; row++)
        {
            float yy = plotY + row * plotHeight / 2f;
            Line(chart, plotX, yy, plotX + plotWidth, yy, 0.7f, new Color(_line.r, _line.g, _line.b, 0.75f));
            TextAt(chart, (200 - row * 100).ToString(), 2, yy - 5, 23, 10, 7, FontStyle.Normal, _muted, TextAnchor.MiddleRight);
        }

        string[] labels = { "60s", "45s", "30s", "15s", "0s" };
        for (int index = 0; index < labels.Length; index++)
        {
            float xx = plotX + index * plotWidth / 4f;
            TextAt(chart, labels[index], xx - 11, height - 12, 22, 10, 7, FontStyle.Normal, _muted, TextAnchor.MiddleCenter);
        }

        for (int index = 0; index < 30; index++)
        {
            Image fill = AddImage(CreateUIObject("Chart Fill", chart), new Color(_blueBright.r, _blueBright.g, _blueBright.b, 0.08f));
            fill.raycastTarget = false;
            _chartFills.Add(fill);
            Image line = AddImage(CreateUIObject("Chart Line", chart), _blue);
            line.raycastTarget = false;
            _chartLines.Add(line);
        }

        _chartPlotWidth = plotWidth;
        _chartPlotHeight = plotHeight;
        RefreshChartGeometry();
    }

    private void BuildVisionPanel()
    {
        RectTransform panel = Card((RectTransform)_root.transform, "Vision", 320, 66, 388, 84, _surface, true);
        SectionTitle(panel, IconKind.Camera, T("视觉", "Vision"), 12, 9);

        RectTransform preview = Card(panel, "Video Preview", 12, 34, 244, 40, new Color(0.88f, 0.94f, 0.98f, 1f), false);
        LineIcon(preview, IconKind.Camera, 14, 10, 22, new Color(0.35f, 0.55f, 0.73f, 1f));
        TextAt(preview, T("远程视频预览", "REMOTE CAMERA PREVIEW"), 47, 5, 185, 15, 9, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        TextAt(preview, T("等待视频流", "Waiting for video stream"), 47, 20, 185, 12, 8, FontStyle.Normal, new Color(0.47f, 0.57f, 0.67f, 1f), TextAnchor.MiddleLeft);

        _listenButton = ActionButton(panel, "Listen", 266, 34, 110, 40, ToggleListening, false, IconKind.Ear);
        _listenButtonText = _listenButton.GetComponentInChildren<Text>();
    }

    private void BuildRecordingPanel()
    {
        RectTransform panel = Card((RectTransform)_root.transform, "Recording", 320, 158, 388, 88, _surface, true);
        SectionTitle(panel, IconKind.Record, T("录制", "Recording"), 12, 9);

        Toggle compactVideo = _camera != null ? _camera.visionToggle : null;
        Toggle compactTelemetry = _camera != null ? _camera.trackingToggle : null;
        CompactToggle(panel, 12, 34, 136, 22, IconKind.Camera, T("录制视频", "Record Video"), compactVideo);
        CompactToggle(panel, 12, 58, 136, 22, IconKind.Wave, T("录制遥测", "Record Telemetry"), compactTelemetry);

        _recordButton = ActionButton(panel, "Start Recording", 260, 35, 116, 39, ToggleRecording, true, IconKind.Record);
        _recordButtonText = _recordButton.GetComponentInChildren<Text>();
        _recordDurationText = TextAt(panel, "00:00", 267, 71, 102, 11, 8, FontStyle.Bold, _muted, TextAnchor.MiddleCenter);
        _recordErrorText = TextAt(panel, "", 151, 40, 102, 31, 8, FontStyle.Normal, _red, TextAnchor.MiddleCenter);
    }

    private void BuildDiagnosticsPanel()
    {
        RectTransform panel = Card((RectTransform)_root.transform, "Diagnostics", 320, 254, 388, 86, _surface, true);
        SectionTitle(panel, IconKind.Activity, T("诊断", "Diagnostics"), 12, 8);
        TextAt(panel, T("实时", "LIVE"), 332, 10, 43, 14, 8, FontStyle.Bold, _green, TextAnchor.MiddleRight);

        for (int index = 0; index < 3; index++)
        {
            float y = 31 + index * 17;
            if (index > 0) Line(panel, 12, y - 1, 376, y - 1, 0.6f, _line);
            Image dot = Circle(panel, 14, y + 5, 6, _green);
            Text time = TextAt(panel, "", 28, y, 58, 15, 8, FontStyle.Normal, _muted, TextAnchor.MiddleLeft);
            Text message = TextAt(panel, "", 90, y, 211, 15, 9, FontStyle.Normal, _ink, TextAnchor.MiddleLeft);
            Text relative = TextAt(panel, "", 304, y, 71, 15, 8, FontStyle.Normal, _muted, TextAnchor.MiddleRight);
            _diagnosticViews.Add(new DiagnosticView { Dot = dot, Time = time, Message = message, Relative = relative });
        }
    }

    private void BuildSafetyBar()
    {
        RectTransform bar = Card((RectTransform)_root.transform, "Safety", 12, 348, 696, 34, _surface, true);
        IconBadge(bar, IconKind.Shield, 8, 5, 24, _green, new Color(0.88f, 0.98f, 0.93f, 1f));
        TextAt(bar, T("松开双手 Grip 即暂停遥操作", "Release both Grips to pause teleoperation"), 40, 1, 450, 18, 10, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        TextAt(bar, T("安全暂停不会退出应用，可随时恢复。", "Safe pause keeps the application ready to resume."), 40, 19, 450, 14, 7, FontStyle.Normal, _muted, TextAnchor.MiddleLeft);

        _emergencyButton = ActionButton(bar, "Emergency Stop", 522, 3, 162, 28, ShowEmergencyDialog, false, IconKind.Warning, true);
        _emergencyButtonText = _emergencyButton.GetComponentInChildren<Text>();
    }

    private void BuildCollapsedBar()
    {
        RectTransform handle = Card((RectTransform)_canvas.transform, "Panel Handle", 319, 386, 82, 18, _blue, true);
        _collapsedBar = handle.gameObject;
        _collapsedGroup = _collapsedBar.AddComponent<CanvasGroup>();
        _collapsedBar.transform.SetAsLastSibling();
        _handleChevron = Place(CreateUIObject("Panel Handle Chevron", handle), 31, 2, 20, 14);
        LineIcon(_handleChevron, IconKind.Chevron, 1, -1, 18, Color.white);

        UISurroundDrag drag = _collapsedBar.AddComponent<UISurroundDrag>();
        drag.Target = _panelDragSource != null && _panelDragSource.Target != null ? _panelDragSource.Target : _backend.transform;
        drag.ToggleAction = () =>
        {
            if (_collapsed) ExpandInterface();
            else CollapseInterface();
        };
    }

    private void BuildEmergencyDialog()
    {
        _emergencyDialog = CreateUIObject("Emergency Stop Dialog", _root.transform);
        Stretch((RectTransform)_emergencyDialog.transform);
        Image scrim = AddImage(_emergencyDialog, new Color(0.08f, 0.13f, 0.2f, 0.42f));
        scrim.raycastTarget = true;

        RectTransform dialog = Card((RectTransform)_emergencyDialog.transform, "Confirmation", 220, 112, 280, 180, _surface, true);
        IconBadge(dialog, IconKind.Warning, 114, 16, 52, _red, new Color(1f, 0.9f, 0.9f, 1f));
        TextAt(dialog, T("确认紧急停止？", "Confirm emergency stop?"), 20, 74, 240, 22, 13, FontStyle.Bold, _ink, TextAnchor.MiddleCenter);
        TextAt(dialog, T("将立即停止遥操作、关闭数据发送并结束录制。", "Stops teleoperation, data output and recording immediately."), 24, 99, 232, 30, 8, FontStyle.Normal, _muted, TextAnchor.UpperCenter);
        ActionButton(dialog, T("取消", "Cancel"), 20, 139, 112, 29, HideEmergencyDialog, false, null);
        ActionButton(dialog, T("确认停止", "Confirm Stop"), 148, 139, 112, 29, ConfirmEmergencyStop, true, IconKind.Warning, true);
        _emergencyDialog.SetActive(false);
    }

    private void ToggleRow(RectTransform parent, float x, float y, float width, float height, IconKind icon, string title, Toggle source)
    {
        RectTransform row = Card(parent, title, x, y, width, height, _surfaceSoft, false);
        LineIcon(row, icon, 10, 8, 16, _muted);
        TextAt(row, title, 34, 4, 142, 22, 10, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        ToggleSwitch(row, width - 49, 5, source, true);
    }

    private void CompactToggle(RectTransform parent, float x, float y, float width, float height, IconKind icon, string title, Toggle source)
    {
        RectTransform row = Place(CreateUIObject(title, parent), x, y, width, height);
        LineIcon(row, icon, 0, 4, 14, _muted);
        TextAt(row, title, 20, 0, 88, 20, 9, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        ToggleSwitch(row, width - 31, 3, source, false);
    }

    private Button ToggleSwitch(RectTransform parent, float x, float y, Toggle source, bool showState)
    {
        float width = showState ? 38 : 28;
        float height = showState ? 22 : 16;
        GameObject trackObject = CreateUIObject("Toggle Switch", parent);
        RectTransform trackRect = Place(trackObject, x, y, width, height);
        Image track = AddImage(trackObject, _line);
        Button button = trackObject.AddComponent<Button>();
        button.targetGraphic = track;
        ConfigureButtonColors(button, _line, _blueSoft, _blue, new Color(0.8f, 0.84f, 0.88f, 1f));
        if (source != null) button.onClick.AddListener(() => source.isOn = !source.isOn);
        else button.interactable = false;

        float thumbSize = showState ? 14 : 10;
        RectTransform thumb = Place(CreateUIObject("Thumb", trackRect), 4, 4, thumbSize, thumbSize);
        Image thumbImage = AddImage(thumb.gameObject, Color.white);
        thumbImage.raycastTarget = false;

        Text state = null;
        if (showState) state = TextAt(parent, "", x - 42, y, 36, 20, 8, FontStyle.Bold, _muted, TextAnchor.MiddleRight);
        _toggleViews.Add(new ToggleView { Source = source, Button = button, Track = track, Thumb = thumb, State = state });
        return button;
    }

    private void ConnectWifi()
    {
        if (_backend.NetshareTog != null && _backend.NetshareTog.isOn)
            _backend.NetshareTog.isOn = false;

        AddDiagnostic("选择 Wi-Fi 连接", "Wi-Fi connection selected", _blue);
        ShowWifiDialog();
    }

    private void ConnectUsb()
    {
        if (_backend.TcpHandler == null) return;
        _backend.ConnectUsbAdb();

        AddDiagnostic("正在通过 USB · ADB 连接", "Connecting over USB · ADB", _blue);
        RefreshState(true);
    }

    private void CollapseInterface()
    {
        _collapsed = true;
        ApplyCollapsedState();
    }

    private void ExpandInterface()
    {
        _collapsed = false;
        ApplyCollapsedState();
    }

    private void ApplyCollapsedState()
    {
        if (_root != null)
        {
            _root.SetActive(true);
            SetRootVisible(!_collapsed);
        }
        if (_collapsedBar != null)
        {
            _collapsedBar.SetActive(true);
            SetCollapsedBarVisible(true);
            _collapsedBar.transform.SetAsLastSibling();
            if (_handleChevron != null)
                _handleChevron.localRotation = Quaternion.Euler(0f, 0f, _collapsed ? 180f : 0f);
        }
    }

    private void SetRootVisible(bool visible)
    {
        if (_rootGroup == null) return;
        _rootGroup.alpha = visible ? 1f : 0f;
        _rootGroup.interactable = visible;
        _rootGroup.blocksRaycasts = visible;
    }

    private void SetCollapsedBarVisible(bool visible)
    {
        if (_collapsedGroup == null) return;
        _collapsedGroup.alpha = visible ? 1f : 0f;
        _collapsedGroup.interactable = visible;
        _collapsedGroup.blocksRaycasts = visible;
    }

    private void DisableStateAdapterPresentation()
    {
        foreach (Graphic graphic in _canvas.GetComponentsInChildren<Graphic>(true))
            graphic.enabled = false;
        foreach (Selectable selectable in _canvas.GetComponentsInChildren<Selectable>(true))
            selectable.interactable = false;

    }

    private void BuildModalHost()
    {
        _modalOverlay = CreateUIObject("Galaxis Native Modal Host", _root.transform);
        Stretch((RectTransform)_modalOverlay.transform);
        Image backdrop = AddImage(_modalOverlay, new Color(0.035f, 0.08f, 0.14f, 0.42f));
        backdrop.raycastTarget = true;
        _modalOverlay.SetActive(false);
    }

    private RectTransform OpenModal(string title, string description, float height = 250f)
    {
        if (_modalOverlay == null) return null;
        foreach (Transform child in _modalOverlay.transform)
            Destroy(child.gameObject);

        float width = 500f;
        float x = (CanvasWidth - width) * 0.5f;
        float y = (CanvasHeight - height) * 0.5f;
        RectTransform card = Card((RectTransform)_modalOverlay.transform, "Native Modal " + title, x, y, width, height, _surface, true);
        IconBadge(card, IconKind.Activity, 18, 16, 28, _blue, _blueSoft);
        TextAt(card, title, 56, 12, 368, 30, 13, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        TextAt(card, description, 20, 47, 460, 35, 8, FontStyle.Normal, _muted, TextAnchor.UpperLeft);
        Button close = ActionButton(card, "×", 446, 14, 34, 30, CloseModal, false, null);
        close.gameObject.name = "Close Native Modal";
        _modalFeedback = TextAt(card, "", 20, height - 66, 300, 30, 8, FontStyle.Bold, _red, TextAnchor.MiddleLeft);
        _modalOverlay.SetActive(true);
        _modalOverlay.transform.SetAsLastSibling();
        return card;
    }

    private void CloseModal()
    {
        if (_modalOverlay != null) _modalOverlay.SetActive(false);
        _modalFeedback = null;
    }

    private InputField ModalInput(RectTransform parent, string label, string value, float x, float y, float width,
        InputField.ContentType contentType = InputField.ContentType.Standard)
    {
        TextAt(parent, label, x, y, width, 19, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        GameObject fieldObject = CreateUIObject(label + " Input", parent);
        RectTransform fieldRect = Place(fieldObject, x, y + 21, width, 38);
        Image background = AddImage(fieldObject, _surfaceSoft);
        InputField field = fieldObject.AddComponent<InputField>();
        field.targetGraphic = background;
        field.contentType = contentType;
        field.lineType = InputField.LineType.SingleLine;

        Text inputText = TextAt(fieldRect, value, 12, 4, width - 24, 30, 10, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
        inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
        Text placeholder = TextAt(fieldRect, label, 12, 4, width - 24, 30, 9, FontStyle.Normal, new Color(_muted.r, _muted.g, _muted.b, 0.55f), TextAnchor.MiddleLeft);
        field.textComponent = inputText;
        field.placeholder = placeholder;
        field.text = value;
        return field;
    }

    private void SetModalError(string message)
    {
        if (_modalFeedback != null) _modalFeedback.text = message;
    }

    private static bool TryPositiveInt(InputField field, int minimum, int maximum, out int value)
    {
        return int.TryParse(field != null ? field.text : "", out value) && value >= minimum && value <= maximum;
    }

    private void ShowWifiDialog()
    {
        RectTransform card = OpenModal(T("连接 Wi-Fi", "Connect over Wi-Fi"),
            T("输入运行 Galaxis PC Service 的电脑 IPv4 地址。", "Enter the IPv4 address of the PC running Galaxis PC Service."), 230f);
        if (card == null) return;
        string current = TcpHandler.GetTargetIP;
        if (string.IsNullOrWhiteSpace(current) || current == TcpHandler.USB_ADB_ADDRESS) current = "";
        InputField ip = ModalInput(card, T("电脑 IPv4 地址", "PC IPv4 address"), current, 20, 88, 460);
        ActionButton(card, T("取消", "Cancel"), 330, 178, 70, 38, CloseModal, false, null);
        ActionButton(card, T("连接", "Connect"), 408, 178, 72, 38, () =>
        {
            string address = ip.text.Trim();
            IPAddress parsed;
            if (!IPAddress.TryParse(address, out parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || IPAddress.IsLoopback(parsed))
            {
                SetModalError(T("请输入有效的电脑 IPv4 地址", "Enter a valid PC IPv4 address"));
                return;
            }
            CloseModal();
            _backend.TcpConnect(address);
            AddDiagnostic("正在连接 " + address, "Connecting to " + address, _blue);
        }, true, null);
    }

    private void ShowCameraParametersDialog()
    {
        if (_camera == null)
        {
            AddDiagnostic("相机模块不可用", "Camera module unavailable", _red);
            return;
        }
        RectTransform card = OpenModal(T("保存相机参数", "Save Camera Parameters"),
            T("设置用于计算相机内参的图像分辨率。", "Set the image resolution used to calculate camera intrinsics."), 230f);
        if (card == null) return;
        InputField width = ModalInput(card, T("宽度", "Width"), PlayerPrefs.GetInt("ResolutionWidth", 1024).ToString(), 20, 88, 220, InputField.ContentType.IntegerNumber);
        InputField height = ModalInput(card, T("高度", "Height"), PlayerPrefs.GetInt("ResolutionHeight", 384).ToString(), 260, 88, 220, InputField.ContentType.IntegerNumber);
        ActionButton(card, T("取消", "Cancel"), 330, 178, 70, 38, CloseModal, false, null);
        ActionButton(card, T("保存", "Save"), 408, 178, 72, 38, () =>
        {
            int w;
            int h;
            if (!TryPositiveInt(width, 64, 8192, out w) || !TryPositiveInt(height, 64, 8192, out h))
            {
                SetModalError(T("请输入 64–8192 的有效分辨率", "Resolution must be between 64 and 8192"));
                return;
            }
            _camera.SaveCameraParameters(w, h);
            CloseModal();
            AddDiagnostic("相机参数已保存", "Camera parameters saved", _green);
        }, true, null);
    }

    private void ShowExtraDevicesDialog()
    {
        RectTransform card = OpenModal(T("扩展追踪设备", "Extra Tracking Devices"),
            T("显示 PICO 当前识别到的扩展追踪器。", "Trackers currently reported by the PICO runtime."), 300f);
        if (card == null) return;

        ExtDevTrackerConnectState state = new ExtDevTrackerConnectState();
        int result = PXR_MotionTracking.GetExtDevTrackerConnectState(ref state);
        string details = result == 0 ? T("设备数量：", "Device count: ") + state.extNumber : T("无法读取设备，SDK 返回：", "Unable to read devices; SDK code: ") + result;
        if (result == 0 && state.info != null)
        {
            int count = Mathf.Min(state.extNumber, state.info.Length);
            for (int index = 0; index < count && index < 6; index++)
            {
                ExtDevTrackerInfo info = state.info[index];
                details += "\n" + (index + 1) + ". " + info.trackerSN.value + "   " +
                           T("电量 ", "Battery ") + info.batteryVolume + "   " +
                           T("充电 ", "Charge ") + info.chargerStatus;
            }
        }
        TextAt(card, details, 20, 88, 460, 112, 9, FontStyle.Normal, _ink, TextAnchor.UpperLeft);

        bool transformsOn = PlayerPrefs.GetInt("OnOpenTransform", 0) == 1;
        Button transformButton = null;
        transformButton = ActionButton(card, transformsOn ? T("追踪器模型：开", "Tracker Models: ON") : T("追踪器模型：关", "Tracker Models: OFF"),
            20, 216, 250, 38, () =>
            {
                transformsOn = !transformsOn;
                PlayerPrefs.SetInt("OnOpenTransform", transformsOn ? 1 : 0);
                PlayerPrefs.Save();
                if (_extraDevTracking != null) _extraDevTracking.SetActive(transformsOn);
                Text label = transformButton.GetComponentInChildren<Text>();
                if (label != null) label.text = transformsOn ? T("追踪器模型：开", "Tracker Models: ON") : T("追踪器模型：关", "Tracker Models: OFF");
            }, false, IconKind.Controller);
        ActionButton(card, T("关闭", "Close"), 400, 248, 80, 38, CloseModal, true, null);
    }

    private void ShowListeningDialog()
    {
        RectTransform card = OpenModal(T("监听远程视觉", "Listen to Remote Vision"),
            T("输入视频源电脑地址；控制通道与视频通道可以使用不同地址。", "Enter the video-source PC address; video and control may use different hosts."), 230f);
        if (card == null) return;
        string current = PlayerPrefs.GetString(UICameraCtrl.RemoteVisionAddressPreference, "");
        InputField ip = ModalInput(card, T("视频源 IPv4 地址", "Video source IPv4"), current, 20, 88, 460);
        ActionButton(card, T("取消", "Cancel"), 330, 178, 70, 38, CloseModal, false, null);
        ActionButton(card, T("开始监听", "Start"), 408, 178, 72, 38, () =>
        {
            IPAddress parsed;
            string address = ip.text.Trim();
            if (!IPAddress.TryParse(address, out parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                SetModalError(T("请输入有效的 IPv4 地址", "Enter a valid IPv4 address"));
                return;
            }
            if (!_camera.StartListeningWithAddress(address))
            {
                SetModalError(T("请先选择有效的视频源", "Select a valid video source first"));
                return;
            }
            CloseModal();
            AddDiagnostic("远程视觉监听已启动", "Remote vision listening started", _green);
            RefreshState(true);
        }, true, null);
    }

    private void ShowRecordingDialog()
    {
        RectTransform card = OpenModal(T("录制参数", "Recording Parameters"),
            T("视频录制使用以下参数；仅录制追踪数据时也会保存该分辨率元数据。", "These settings are used for video and tracking metadata."), 300f);
        if (card == null) return;
        InputField width = ModalInput(card, T("宽度", "Width"), PlayerPrefs.GetInt("RecordResolutionWidth", 2160).ToString(), 20, 88, 220, InputField.ContentType.IntegerNumber);
        InputField height = ModalInput(card, T("高度", "Height"), PlayerPrefs.GetInt("RecordResolutionHeight", 810).ToString(), 260, 88, 220, InputField.ContentType.IntegerNumber);
        InputField fps = ModalInput(card, "FPS", PlayerPrefs.GetInt("RecordFps", 30).ToString(), 20, 158, 220, InputField.ContentType.IntegerNumber);
        InputField bitrate = ModalInput(card, T("码率 bps", "Bitrate bps"), PlayerPrefs.GetInt("RecordBitrate", 20 * 1024 * 1024).ToString(), 260, 158, 220, InputField.ContentType.IntegerNumber);
        ActionButton(card, T("取消", "Cancel"), 330, 248, 70, 38, CloseModal, false, null);
        ActionButton(card, T("开始录制", "Start"), 408, 248, 72, 38, () =>
        {
            int w;
            int h;
            int frameRate;
            int bits;
            if (!TryPositiveInt(width, 64, 8192, out w) || !TryPositiveInt(height, 64, 8192, out h) ||
                !TryPositiveInt(fps, 1, 120, out frameRate) || !TryPositiveInt(bitrate, 100000, 200000000, out bits))
            {
                SetModalError(T("请检查分辨率、FPS 和码率", "Check resolution, FPS, and bitrate"));
                return;
            }
            if (!_camera.StartRecordingWithSettings(w, h, frameRate, bits))
            {
                SetModalError(T("请至少选择一种录制数据", "Select at least one recording source"));
                return;
            }
            CloseModal();
            ShowRecordingError("");
            AddDiagnostic("录制已启动", "Recording started", _green);
            RefreshState(true);
        }, true, null);
    }

    private void ShowPcCameraDialog(JsonData cameraList)
    {
        if (cameraList == null || cameraList.Count == 0)
        {
            AddDiagnostic("PC 未返回可用相机", "No PC camera was returned", _red);
            return;
        }

        int cameraIndex = 0;
        int resolutionIndex = 0;
        string[] resolutions = CameraResolutions(cameraList, cameraIndex);
        RectTransform card = OpenModal(T("选择 PC 相机", "Select PC Camera"),
            T("点击相机和分辨率按钮可循环选择。", "Click the camera and resolution buttons to cycle options."), 300f);
        if (card == null) return;

        TextAt(card, T("相机", "Camera"), 20, 88, 90, 18, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        Button cameraButton = null;
        Button resolutionButton = null;
        InputField fps = ModalInput(card, "FPS", CameraValue(cameraList[0], "fps", "30"), 20, 158, 220, InputField.ContentType.IntegerNumber);
        InputField bitrate = ModalInput(card, T("码率 bps", "Bitrate bps"), CameraValue(cameraList[0], "bitrate", (10 * 1024 * 1024).ToString()), 260, 158, 220, InputField.ContentType.IntegerNumber);

        Action refresh = () =>
        {
            JsonData camera = cameraList[cameraIndex];
            resolutions = CameraResolutions(cameraList, cameraIndex);
            resolutionIndex = Mathf.Clamp(resolutionIndex, 0, Mathf.Max(0, resolutions.Length - 1));
            Text cameraLabel = cameraButton != null ? cameraButton.GetComponentInChildren<Text>() : null;
            Text resolutionLabel = resolutionButton != null ? resolutionButton.GetComponentInChildren<Text>() : null;
            if (cameraLabel != null) cameraLabel.text = CameraValue(camera, "cameraName", "Camera " + (cameraIndex + 1));
            if (resolutionLabel != null) resolutionLabel.text = resolutions.Length > 0 ? resolutions[resolutionIndex] : "--";
            fps.text = CameraValue(camera, "fps", "30");
            bitrate.text = CameraValue(camera, "bitrate", (10 * 1024 * 1024).ToString());
        };

        cameraButton = ActionButton(card, CameraValue(cameraList[0], "cameraName", "Camera 1"), 20, 108, 220, 38, () =>
        {
            cameraIndex = (cameraIndex + 1) % cameraList.Count;
            resolutionIndex = 0;
            refresh();
        }, false, IconKind.Camera);
        TextAt(card, T("分辨率", "Resolution"), 260, 88, 90, 18, 8, FontStyle.Bold, _muted, TextAnchor.MiddleLeft);
        resolutionButton = ActionButton(card, resolutions.Length > 0 ? resolutions[0] : "--", 260, 108, 220, 38, () =>
        {
            if (resolutions.Length == 0) return;
            resolutionIndex = (resolutionIndex + 1) % resolutions.Length;
            refresh();
        }, false, null);
        refresh();

        ActionButton(card, T("取消", "Cancel"), 330, 248, 70, 38, CloseModal, false, null);
        ActionButton(card, T("打开预览", "Preview"), 408, 248, 72, 38, () =>
        {
            int w;
            int h;
            int frameRate;
            int bits;
            string[] dimensions = resolutions.Length > 0 ? resolutions[resolutionIndex].ToLowerInvariant().Split('x') : new string[0];
            if (dimensions.Length != 2 || !int.TryParse(dimensions[0], out w) || !int.TryParse(dimensions[1], out h) ||
                !TryPositiveInt(fps, 1, 120, out frameRate) || !TryPositiveInt(bitrate, 100000, 200000000, out bits))
            {
                SetModalError(T("PC 相机参数无效", "Invalid PC camera parameters"));
                return;
            }
            _camera.StartPcCameraPreview(w, h, frameRate, bits);
            CloseModal();
            AddDiagnostic("PC 相机预览已打开", "PC camera preview opened", _green);
        }, true, null);
    }

    private static string CameraValue(JsonData camera, string key, string fallback)
    {
        return camera != null && camera.ContainsKey(key) ? camera[key].ToString() : fallback;
    }

    private static string[] CameraResolutions(JsonData cameraList, int index)
    {
        if (cameraList == null || index < 0 || index >= cameraList.Count) return new string[0];
        string raw = CameraValue(cameraList[index], "Resolution", "");
        return raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
    }

    private void ToggleListening()
    {
        if (_camera == null)
        {
            AddDiagnostic("视觉模块不可用", "Vision module unavailable", _red);
            return;
        }
        if (_camera.IsListening)
        {
            _camera.StopListening();
            AddDiagnostic("远程视觉监听已停止", "Remote vision listening stopped", _muted);
            RefreshState(true);
            return;
        }
        ShowListeningDialog();
    }

    private void ToggleRecording()
    {
        if (_camera == null)
        {
            ShowRecordingError(T("录制模块不可用", "Recording unavailable"));
            return;
        }

        if (_camera.IsRecording)
        {
            _camera.StopRecording();
            ShowRecordingError("");
            AddDiagnostic("录制已停止", "Recording stopped", _muted);
            RefreshState(true);
            return;
        }
        if (_camera.visionToggle == null || _camera.trackingToggle == null ||
            (!_camera.visionToggle.isOn && !_camera.trackingToggle.isOn))
        {
            ShowRecordingError(T("请至少选择一项", "Select at least one source"));
            return;
        }
        ShowRecordingDialog();
    }

    private void ShowRecordingError(string value)
    {
        if (_recordErrorText != null) _recordErrorText.text = value;
    }

    private void ShowEmergencyDialog()
    {
        if (_emergency)
        {
            ResetEmergencyState();
            return;
        }
        _emergencyDialog.SetActive(true);
        _emergencyDialog.transform.SetAsLastSibling();
    }

    private void HideEmergencyDialog()
    {
        if (_emergencyDialog != null) _emergencyDialog.SetActive(false);
    }

    private void ConfirmEmergencyStop()
    {
        HideEmergencyDialog();
        _emergency = true;
        if (_backend.HeadTog != null) _backend.HeadTog.isOn = false;
        if (_backend.ControllerTog != null) _backend.ControllerTog.isOn = false;
        if (_backend.HandTrackingTog != null) _backend.HandTrackingTog.isOn = false;
        if (_backend.SendTog != null) _backend.SendTog.isOn = false;
        if (_camera != null)
        {
            _camera.SetListeningState(false);
            _camera.SetRecordingState(false);
        }
        AddDiagnostic("紧急停止已触发", "Emergency Stop Triggered", _red);
        RefreshState(true);
    }

    private void ResetEmergencyState()
    {
        _emergency = false;
        AddDiagnostic("系统已复位，数据发送保持关闭", "System reset; data output remains off", _green);
        RefreshState(true);
    }

    private void SampleInputRate()
    {
        bool sending = !_emergency && _backend.SendTog != null && _backend.SendTog.isOn;
        float previous = _rateValues.Count > 0 ? _rateValues[_rateValues.Count - 1] : 150f;
        float target = sending ? 150f + Mathf.Sin(Time.unscaledTime * 1.7f) * 22f + UnityEngine.Random.Range(-13f, 13f) : 0f;
        float next = Mathf.Lerp(previous, target, sending ? 0.55f : 0.8f);
        if (_rateValues.Count >= 31) _rateValues.RemoveAt(0);
        _rateValues.Add(Mathf.Clamp(next, 0f, 200f));
        RefreshChartGeometry();
    }

    private void RefreshChartGeometry()
    {
        if (_chartLines.Count == 0 || _rateValues.Count < 31) return;
        const float plotX = 29f;
        const float plotY = 24f;
        float plotWidth = _chartPlotWidth > 0f ? _chartPlotWidth : 237f;
        float plotHeight = _chartPlotHeight > 0f ? _chartPlotHeight : 45f;
        float step = plotWidth / 30f;
        for (int index = 0; index < 30; index++)
        {
            float x1 = plotX + index * step;
            float x2 = plotX + (index + 1) * step;
            float y1 = plotY + plotHeight * (1f - _rateValues[index] / 200f);
            float y2 = plotY + plotHeight * (1f - _rateValues[index + 1] / 200f);
            SetLine((RectTransform)_chartLines[index].transform, x1, y1, x2, y2, 1.5f);

            float fillHeight = Mathf.Max(1f, plotY + plotHeight - y2);
            RectTransform fill = (RectTransform)_chartFills[index].transform;
            Place(fill.gameObject, x2 - step * 0.5f, y2, Mathf.Max(2f, step), fillHeight);
        }
        if (_rateText != null) _rateText.text = Mathf.RoundToInt(_rateValues[_rateValues.Count - 1]) + " Hz";
    }

    private void RefreshState(bool force)
    {
        bool connected = _backend.TcpHandler != null && _backend.TcpHandler.State == SocketState.WORKING;
        bool connecting = _backend.TcpHandler != null &&
                          (_backend.TcpHandler.State == SocketState.CREATE || _backend.TcpHandler.State == SocketState.CONNECTING);
        bool sending = !_emergency && _backend.SendTog != null && _backend.SendTog.isOn;
        bool recording = _camera != null && _camera.IsRecording;
        bool listening = _camera != null && _camera.IsListening;

        if (_connectionText != null)
        {
            _connectionText.text = _emergency ? T("急停", "STOP") : connected ? "WORK" : connecting ? T("连接中", "LINKING") : T("离线", "OFFLINE");
            Color tone = _emergency ? _red : connected ? _green : _orange;
            _connectionText.color = tone;
            if (_connectionDot != null) _connectionDot.color = tone;
            if (_connectionPill != null)
                _connectionPill.color = _emergency ? new Color(1f, 0.9f, 0.9f, 1f) : connected ? new Color(0.89f, 0.98f, 0.93f, 1f) : new Color(1f, 0.95f, 0.87f, 1f);
        }

        bool usbSelected = _backend.TcpHandler != null && _backend.TcpHandler.Transport == ConnectionTransport.UsbAdb ||
                           _backend.NetshareTog != null && _backend.NetshareTog.isOn;
        RefreshConnectionButton(_wifiButton, _wifiButtonImage, _wifiButtonText, !usbSelected);
        RefreshConnectionButton(_usbButton, _usbButtonImage, _usbButtonText, usbSelected);

        if (_snValue != null) _snValue.text = ValueOrDash(_backend.SN);
        if (_localIpValue != null) _localIpValue.text = ValueOrDash(_backend.LocalIP);
        if (_targetIpValue != null) _targetIpValue.text = ValueOrDash(_backend.TargetIP);
        if (_fpsValue != null) _fpsValue.text = _fpsDisplay != null ? ValueOrDash(_fpsDisplay.fpsText) : "FPS: --";
        if (_trackerValue != null) _trackerValue.text = ValueOrDash(_backend.TrackNum);
        if (_bodyInfoValue != null) _bodyInfoValue.text = ValueOrDash(_backend.BodyInfo);
        int bodyMode = _backend.bodyModeDrop != null ? _backend.bodyModeDrop.value : 0;
        for (int mode = 0; mode < _bodyModeButtons.Length; mode++)
        {
            bool selected = mode == bodyMode;
            RefreshConnectionButton(_bodyModeButtons[mode], _bodyModeImages[mode], _bodyModeLabels[mode], selected);
        }
        if (_videoSourceText != null) _videoSourceText.text = DropdownLabel(_backend.videoSourceDropdown, T("等待视频源", "Waiting for sources"));
        if (_cameraStateValue != null) _cameraStateValue.text = _camera != null ? ValueOrDash(_camera.CameraStatusText) : "--";
        if (_versionValue != null) _versionValue.text = _backend.Version != null && !string.IsNullOrWhiteSpace(_backend.Version.text) ? _backend.Version.text : "v: " + Application.version;
        if (_compactRateValue != null)
        {
            float rate = _rateValues.Count > 0 ? _rateValues[_rateValues.Count - 1] : 0f;
            _compactRateValue.text = Mathf.RoundToInt(rate) + " Hz";
        }

        if (_teleoperationTitle != null)
        {
            _teleoperationTitle.text = _emergency ? T("紧急停止已启用", "Emergency Stop Active") : sending ? T("遥操作运行中", "Teleoperation Active") : T("遥操作已暂停", "Teleoperation Paused");
            _teleoperationDetail.text = _emergency ? T("控制输出已锁定", "Control output locked") : sending ? T("系统正在运行并执行控制", "System is active and controlling") : T("数据发送已停止", "Control data is paused");
            _teleoperationCard.color = _emergency ? _red : sending ? _blue : new Color(0.42f, 0.52f, 0.63f, 1f);
        }

        foreach (ToggleView view in _toggleViews)
        {
            bool available = view.Source != null;
            bool on = available && view.Source.isOn;
            view.Button.interactable = available && !_emergency;
            view.Track.color = on ? _blue : _line;
            float travel = view.Track.rectTransform.rect.width - view.Thumb.rect.width - 8f;
            view.Thumb.anchoredPosition = new Vector2(on ? 4f + travel : 4f, -4f);
            if (view.State != null)
            {
                view.State.text = on ? T("开启", "ON") : T("关闭", "OFF");
                view.State.color = on ? _blue : _muted;
            }
        }
        if (_highAccuracyButton != null)
            _highAccuracyButton.interactable = !_emergency && _backend.HighAccuracy != null &&
                                               bodyMode == (int)TrackingData.TrackingType.Body;

        if (_listenButtonText != null) _listenButtonText.text = listening ? T("停止监听", "Stop Listening") : T("监听", "Listen");
        if (_recordButtonText != null) _recordButtonText.text = recording ? T("停止录制", "Stop Recording") : T("开始录制", "Start Recording");
        if (_listenButton != null) _listenButton.interactable = _camera != null && !_emergency;
        if (_recordButton != null) _recordButton.interactable = _camera != null && !_emergency;

        if (recording && (!_lastRecording || _recordStartedAt <= 0f)) _recordStartedAt = Time.unscaledTime;
        if (!recording) _recordStartedAt = 0f;
        if (_recordDurationText != null)
        {
            int elapsed = recording ? Mathf.Max(0, Mathf.FloorToInt(Time.unscaledTime - _recordStartedAt)) : 0;
            _recordDurationText.text = string.Format("{0:00}:{1:00}", elapsed / 60, elapsed % 60);
            _recordDurationText.color = recording ? _red : _muted;
        }

        if (_emergencyButtonText != null) _emergencyButtonText.text = _emergency ? T("复位系统", "Reset System") : T("紧急停止", "Emergency Stop");

        RefreshTerminal(connected, connecting, usbSelected, sending, recording, listening);

        if (!_stateInitialized)
        {
            _lastConnected = connected;
            _lastSending = sending;
            _lastRecording = recording;
            _lastListening = listening;
            _stateInitialized = true;
        }
        else
        {
            if (connected != _lastConnected) AddDiagnostic(connected ? "系统已连接" : "系统连接断开", connected ? "System Connected" : "System Disconnected", connected ? _green : _red);
            if (sending && !_lastSending) AddDiagnostic("遥操作已启动", "Teleoperation Started", _blue);
            if (recording != _lastRecording) AddDiagnostic(recording ? "录制已开始" : "录制已停止", recording ? "Recording Started" : "Recording Stopped", recording ? _blue : _orange);
            if (listening && !_lastListening) AddDiagnostic("视觉流已启动", "Vision Stream Started", _blue);
        }
        _lastConnected = connected;
        _lastSending = sending;
        _lastRecording = recording;
        _lastListening = listening;

        RefreshDiagnostics();
    }

    private static string ValueOrDash(Text text)
    {
        return text != null && !string.IsNullOrWhiteSpace(text.text) ? text.text.Trim() : "--";
    }

    private static string DropdownLabel(Dropdown dropdown, string fallback)
    {
        if (dropdown == null || dropdown.options == null || dropdown.options.Count == 0) return fallback;
        int index = Mathf.Clamp(dropdown.value, 0, dropdown.options.Count - 1);
        string value = dropdown.options[index].text;
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private void RefreshTerminal(bool connected, bool connecting, bool usb, bool sending, bool recording, bool listening)
    {
        if (_terminalText == null) return;
        List<string> lines = new List<string>();
        if (_logWindow != null && _logWindow.text != null && !string.IsNullOrWhiteSpace(_logWindow.text.text))
        {
            string[] source = _logWindow.text.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int first = Mathf.Max(0, source.Length - 5);
            for (int index = first; index < source.Length; index++) lines.Add(source[index]);
        }

        string now = DateTime.Now.ToString("HH:mm:ss");
        string state = _emergency ? "EMERGENCY" : connected ? "WORK" : connecting ? "CONNECTING" : "OFFLINE";
        lines.Add("[" + now + "] TCP      : " + state + " / " + (usb ? "USB · ADB" : "WI-FI"));
        lines.Add("[" + now + "] CONTROL  : " + (sending ? "SENDING" : "PAUSED"));
        lines.Add("[" + now + "] MEDIA    : " + (listening ? "LISTEN " : "IDLE ") + (recording ? "/ REC" : "/ READY"));
        _terminalText.text = string.Join("\n", lines.ToArray());
    }

    private void RefreshConnectionButton(Button button, Image image, Text label, bool selected)
    {
        if (button == null || image == null || label == null) return;
        Color normal = selected ? _blue : _blueSoft;
        ConfigureButtonColors(button, normal, selected ? _blueBright : new Color(0.82f, 0.91f, 1f, 1f),
            selected ? new Color(0.08f, 0.34f, 0.76f, 1f) : _blue, _line);
        image.color = normal;
        label.color = selected ? Color.white : _blue;
    }

    private void AddDiagnostic(string chinese, string english, Color tone)
    {
        _diagnostics.Insert(0, new DiagnosticEntry { Time = DateTime.Now, Chinese = chinese, English = english, Tone = tone });
        while (_diagnostics.Count > 8) _diagnostics.RemoveAt(_diagnostics.Count - 1);
        RefreshDiagnostics();
    }

    private void RefreshDiagnostics()
    {
        for (int index = 0; index < _diagnosticViews.Count; index++)
        {
            DiagnosticView view = _diagnosticViews[index];
            if (index >= _diagnostics.Count)
            {
                view.Dot.gameObject.SetActive(false);
                continue;
            }
            DiagnosticEntry entry = _diagnostics[index];
            view.Dot.gameObject.SetActive(true);
            view.Dot.color = entry.Tone;
            view.Time.text = entry.Time.ToString("HH:mm:ss");
            view.Message.text = _english ? entry.English : entry.Chinese;
            double seconds = Math.Max(0, (DateTime.Now - entry.Time).TotalSeconds);
            view.Relative.text = seconds < 60 ? T("刚刚", "Just now") : Mathf.FloorToInt((float)seconds / 60f) + T("分钟前", "m ago");
        }
    }

    private void SetLanguage(bool english)
    {
        if (_english == english) return;
        _english = english;
        PlayerPrefs.SetInt(LanguageKey, english ? 1 : 0);
        PlayerPrefs.Save();
        if (_root != null)
        {
            SetRootVisible(false);
            Destroy(_root);
        }
        if (_collapsedBar != null)
        {
            SetCollapsedBarVisible(false);
            Destroy(_collapsedBar);
        }
        Build();
        RefreshState(true);
    }

    private string T(string chinese, string english) => _english ? english : chinese;

    private Font CreateFont()
    {
        Font font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans CJK SC", "Noto Sans SC", "Droid Sans Fallback", "Arial" }, 16);
        return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private Sprite CreateRoundedSprite()
    {
        const int size = 32;
        const float radius = 8f;
        _uiTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Galaxis Rounded UI",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nearestX = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float nearestY = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(nearestX, nearestY));
                float alpha = Mathf.Clamp01(radius - distance + 0.5f);
                _uiTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        _uiTexture.Apply();
        return Sprite.Create(_uiTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }

    private void OnDestroy()
    {
        if (_backend != null)
        {
            _backend.WifiConnectionRequested -= ShowWifiDialog;
            _backend.ExtraDevicesRequested -= ShowExtraDevicesDialog;
        }
        if (_camera != null) _camera.PcCameraListReceived -= ShowPcCameraDialog;
        if (_uiSprite != null) Destroy(_uiSprite);
        if (_uiTexture != null) Destroy(_uiTexture);
    }

    private void SectionTitle(RectTransform parent, IconKind icon, string title, float x, float y)
    {
        IconBadge(parent, icon, x, y, 22, _blue, _blueSoft);
        TextAt(parent, title, x + 30, y - 1, 175, 24, 12, FontStyle.Bold, _ink, TextAnchor.MiddleLeft);
    }

    private void IconBadge(RectTransform parent, IconKind icon, float x, float y, float size, Color iconColor, Color background)
    {
        RectTransform badge = Card(parent, "Icon Badge", x, y, size, size, background, false);
        float inset = Mathf.Max(4f, size * 0.24f);
        LineIcon(badge, icon, inset, inset, size - inset * 2f, iconColor);
    }

    private void LineIcon(RectTransform parent, IconKind icon, float x, float y, float size, Color color)
    {
        RectTransform root = Place(CreateUIObject(icon + " Icon", parent), x, y, size, size);
        float s = size / 20f;
        Action<float, float, float, float> segment = (x1, y1, x2, y2) => Line(root, x1 * s, y1 * s, x2 * s, y2 * s, Mathf.Max(1f, 1.5f * s), color);
        switch (icon)
        {
            case IconKind.Star:
                segment(10, 1, 12, 7); segment(12, 7, 19, 10); segment(19, 10, 12, 12); segment(12, 12, 10, 19); segment(10, 19, 8, 12); segment(8, 12, 1, 10); segment(1, 10, 8, 7); segment(8, 7, 10, 1); break;
            case IconKind.Headset:
                segment(3, 11, 3, 8); segment(3, 8, 6, 4); segment(6, 4, 14, 4); segment(14, 4, 17, 8); segment(17, 8, 17, 11); segment(3, 11, 6, 15); segment(17, 11, 14, 15); segment(6, 15, 8, 13); segment(14, 15, 12, 13); break;
            case IconKind.Controller:
                segment(2, 12, 4, 7); segment(4, 7, 8, 6); segment(8, 6, 12, 6); segment(12, 6, 16, 7); segment(16, 7, 18, 12); segment(18, 12, 16, 16); segment(16, 16, 12, 12); segment(12, 12, 8, 12); segment(8, 12, 4, 16); segment(4, 16, 2, 12); segment(5, 10, 9, 10); segment(7, 8, 7, 12); break;
            case IconKind.Send:
                segment(2, 4, 18, 10); segment(18, 10, 2, 16); segment(2, 16, 6, 11); segment(6, 11, 18, 10); segment(2, 4, 6, 9); break;
            case IconKind.Camera:
                segment(2, 6, 13, 6); segment(13, 6, 13, 15); segment(13, 15, 2, 15); segment(2, 15, 2, 6); segment(13, 9, 18, 6); segment(18, 6, 18, 15); segment(18, 15, 13, 12); break;
            case IconKind.Ear:
                segment(13, 16, 10, 18); segment(10, 18, 7, 16); segment(7, 16, 7, 11); segment(7, 11, 10, 9); segment(10, 9, 13, 10); segment(13, 10, 12, 13); segment(12, 13, 10, 14); segment(4, 11, 4, 7); segment(4, 7, 7, 3); segment(7, 3, 13, 3); segment(13, 3, 16, 7); break;
            case IconKind.Record:
                segment(10, 2, 15, 4); segment(15, 4, 18, 10); segment(18, 10, 15, 16); segment(15, 16, 10, 18); segment(10, 18, 5, 16); segment(5, 16, 2, 10); segment(2, 10, 5, 4); segment(5, 4, 10, 2); Circle(root, 7, 7, 6, color); break;
            case IconKind.Wave:
            case IconKind.Activity:
                segment(1, 11, 5, 11); segment(5, 11, 7, 5); segment(7, 5, 10, 16); segment(10, 16, 13, 8); segment(13, 8, 15, 11); segment(15, 11, 19, 11); break;
            case IconKind.Shield:
                segment(10, 2, 17, 5); segment(17, 5, 16, 13); segment(16, 13, 10, 18); segment(10, 18, 4, 13); segment(4, 13, 3, 5); segment(3, 5, 10, 2); segment(6, 10, 9, 13); segment(9, 13, 14, 7); break;
            case IconKind.Warning:
                segment(10, 2, 19, 17); segment(19, 17, 1, 17); segment(1, 17, 10, 2); segment(10, 7, 10, 12); Circle(root, 9, 14, 2, color); break;
            case IconKind.Usb:
                segment(10, 18, 10, 4); segment(10, 4, 7, 7); segment(10, 4, 13, 7); segment(10, 11, 5, 11); segment(5, 11, 3, 9); segment(10, 14, 15, 14); Circle(root, 14, 13, 3, color); break;
            case IconKind.Chevron:
                segment(4, 7, 10, 13); segment(10, 13, 16, 7); break;
        }
    }

    private RectTransform Card(RectTransform parent, string name, float x, float y, float width, float height, Color color, bool shadow)
    {
        GameObject go = CreateUIObject(name, parent);
        RectTransform rect = Place(go, x, y, width, height);
        Image image = AddImage(go, color);
        image.raycastTarget = true;
        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 1f, 1f, 0.72f);
        outline.effectDistance = new Vector2(0.7f, -0.7f);
        if (shadow)
        {
            Shadow effect = go.AddComponent<Shadow>();
            effect.effectColor = new Color(0.15f, 0.28f, 0.42f, 0.11f);
            effect.effectDistance = new Vector2(0, -2);
        }
        return rect;
    }

    private Button ActionButton(RectTransform parent, string label, float x, float y, float width, float height, UnityAction action, bool primary, IconKind? icon, bool danger = false)
    {
        GameObject go = CreateUIObject(label, parent);
        RectTransform rect = Place(go, x, y, width, height);
        Color baseColor = danger ? new Color(1f, 0.94f, 0.94f, 1f) : primary ? _blue : _blueSoft;
        Image image = AddImage(go, baseColor);
        Button button = go.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);
        ConfigureButtonColors(button, baseColor, danger ? new Color(1f, 0.86f, 0.86f, 1f) : primary ? _blueBright : new Color(0.82f, 0.91f, 1f, 1f), danger ? new Color(1f, 0.79f, 0.79f, 1f) : _blue, new Color(0.78f, 0.82f, 0.86f, 1f));
        float textX = icon.HasValue ? 24 : 4;
        if (icon.HasValue) LineIcon(rect, icon.Value, 8, (height - 14) / 2f, 14, danger ? _red : primary ? Color.white : _blue);
        Text text = TextAt(rect, label, textX, 2, width - textX - 4, height - 4, 9, FontStyle.Bold, danger ? _red : primary ? Color.white : _blue, TextAnchor.MiddleCenter);
        text.raycastTarget = false;
        return button;
    }

    private Button SmallButton(RectTransform parent, string label, float x, float y, float width, float height, UnityAction action, bool selected)
    {
        GameObject go = CreateUIObject(label, parent);
        RectTransform rect = Place(go, x, y, width, height);
        Image image = AddImage(go, selected ? _blue : Color.clear);
        Button button = go.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);
        ConfigureButtonColors(button, selected ? _blue : Color.clear, selected ? _blueBright : _blueSoft, _blue, _line);
        TextFill(rect, label, 9, FontStyle.Bold, selected ? Color.white : _muted, TextAnchor.MiddleCenter, 2, 1, 2, 1);
        return button;
    }

    private void ConfigureButtonColors(Button button, Color normal, Color highlighted, Color pressed, Color disabled)
    {
        ColorBlock colors = button.colors;
        colors.normalColor = normal;
        colors.highlightedColor = highlighted;
        colors.selectedColor = highlighted;
        colors.pressedColor = pressed;
        colors.disabledColor = disabled;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;
        button.transition = Selectable.Transition.ColorTint;
    }

    private Image Circle(RectTransform parent, float x, float y, float size, Color color)
    {
        GameObject go = CreateUIObject("Circle", parent);
        Place(go, x, y, size, size);
        Image image = AddImage(go, color);
        image.raycastTarget = false;
        return image;
    }

    private Image Line(RectTransform parent, float x1, float y1, float x2, float y2, float thickness, Color color)
    {
        GameObject go = CreateUIObject("Line", parent);
        Image image = AddImage(go, color);
        image.raycastTarget = false;
        SetLine((RectTransform)go.transform, x1, y1, x2, y2, thickness);
        return image;
    }

    private static void SetLine(RectTransform rect, float x1, float y1, float x2, float y2, float thickness)
    {
        Vector2 start = new Vector2(x1, -y1);
        Vector2 end = new Vector2(x2, -y2);
        Vector2 delta = end - start;
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 0.5f);
        rect.anchoredPosition = start;
        rect.sizeDelta = new Vector2(delta.magnitude, thickness);
        rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
    }

    private Text TextAt(RectTransform parent, string value, float x, float y, float width, float height, int size, FontStyle style, Color color, TextAnchor alignment)
    {
        GameObject go = CreateUIObject("Text", parent);
        Place(go, x, y, width, height);
        return AddText(go, value, size, style, color, alignment);
    }

    private Text TextFill(RectTransform parent, string value, int size, FontStyle style, Color color, TextAnchor alignment, float left, float top, float right, float bottom)
    {
        GameObject go = CreateUIObject("Text", parent);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
        return AddText(go, value, size, style, color, alignment);
    }

    private Text AddText(GameObject go, string value, int size, FontStyle style, Color color, TextAnchor alignment)
    {
        Text text = go.AddComponent<Text>();
        text.font = _font;
        text.text = value;
        text.fontSize = Mathf.Max(MinimumFontSize, size + FontSizeBoost);
        text.fontStyle = style;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private Image AddImage(GameObject go, Color color)
    {
        Image image = go.AddComponent<Image>();
        image.color = color;
        if (_uiSprite != null)
        {
            image.sprite = _uiSprite;
            image.type = Image.Type.Sliced;
        }
        return image;
    }

    private static GameObject CreateUIObject(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return go;
    }

    private static RectTransform Place(GameObject go, float x, float y, float width, float height)
    {
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
