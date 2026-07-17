using System;
using System.Collections.Generic;
using System.Net;
using Robot;
using Robot.Conf;
using Unity.XR.PICO.TOBSupport;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class UIOperate : MonoBehaviour
{
    private const string ConnectionTransportPreference = "galaxis.connection.transport";

    public Text SN;
    public Text LocalIP;
    public Text TargetIP;
    public Text TrackNum;
    public Toggle HeadTog;
    public Toggle ControllerTog;
    public Toggle HandTrackingTog;
    public Toggle SendTog;
    public Toggle AcontrolerTog;
    public Dropdown bodyModeDrop;
    public TcpHandler TcpHandler;
    public Text BodyInfo;
    public Toggle HighAccuracy;
    public Text Version;
    public Button ReconnectBtn;
    public Toggle NetshareTog;

    public GameObject Simulator;
    public GameObject CameraObj;
    public InputActionProperty SendDataAction;

    private bool _enterpriseServiceBound;

    public event Action WifiConnectionRequested;
    public event Action ExtraDevicesRequested;

    public bool IsHighAccuracyAvailable => bodyModeDrop != null &&
                                            (TrackingData.TrackingType)bodyModeDrop.value ==
                                            TrackingData.TrackingType.Body;

    [Space(30)] [Header("Refactoring")] public VideoSourceManager videoSource;
    public VideoSourceConfigManager sourceConfig => videoSource.videoSourceConfigManager;

    public Dropdown videoSourceDropdown;

    // Start is called before the first frame update
    private void Awake()
    {
#if UNITY_EDITOR
        if (Simulator != null)
        {
            Simulator.SetActive(true);
        }
#endif
        // ReconnectBtn.gameObject.SetActive(false);

        bodyModeDrop.onValueChanged.AddListener(OnBodyModeDrop);
        HeadTog.onValueChanged.AddListener(OnHeadTog);
        ControllerTog.onValueChanged.AddListener(OnControllerTog);
        HandTrackingTog.onValueChanged.AddListener(OnHandTrackingTog);

        SendTog.onValueChanged.AddListener(OnSendTog);
        Version.text = "v: " + Application.version;
        HighAccuracy.gameObject.SetActive(IsHighAccuracyAvailable);
        NetshareTog.onValueChanged.AddListener(OnNetShareTog);
        HighAccuracy.onValueChanged.AddListener(OnHighAccuracy);
        ReconnectBtn.onClick.AddListener(OnReconnectBtn);
        // Consumer devices use this toggle for an ADB reverse tunnel. Enterprise
        // devices switch it back to the native USB tethering behavior after binding.
        NetshareTog.gameObject.SetActive(true);
        NetshareTog.SetIsOnWithoutNotify(false);
        SetUsbToggleLabel("USB connection (ADB; connect cable first)");
        // Bypass getting sn via enterprise service to enable data transport
        SetDeviceSN("TestDevice");
        bool intEnterprise = PXR_Enterprise.InitEnterpriseService();
        Debug.Log("---InitEnterpriseService :" + intEnterprise);
        PXR_Enterprise.BindEnterpriseService(OnBindEnterpriseService);

        // if (CameraObj != null)
        // {
        //     CameraObj.SetActive(false);
        // }

        AndroidProxy.CallBack += OnAndroidCallBack;
#if UNITY_EDITOR
        SetDeviceSN("TestDevice");
#endif
        // Refactoring
        sourceConfig.OnInitialized += OnSourceConfigOnOnInitialized;
        // Initialize video source configuration
        sourceConfig.Initialize();
    }

    private void Start()
    {
        if (!_enterpriseServiceBound &&
            PlayerPrefs.GetInt(ConnectionTransportPreference, (int)ConnectionTransport.UsbAdb) ==
            (int)ConnectionTransport.UsbAdb)
        {
            ConnectUsbAdb();
        }
    }

    private void OnSourceConfigOnOnInitialized()
    {
        // Update videoSourceDropdown options
        print("OnSourceConfigOnOnInitialized");
        videoSourceDropdown.ClearOptions();
        videoSourceDropdown.AddOptions(sourceConfig.GetVideoSourceNames());
    }

    private void OnAndroidCallBack(string key, string value)
    {
        if (key == "RequestPermissionsBack")
        {
            if (value == "0")
            {
                if (CameraObj != null)
                {
                    CameraObj.SetActive(true);
                }
            }
            else
            {
                LogWindow.Error("Camera or microphone permission denied.");
            }
        }
    }

    private void OnReconnectBtn()
    {
        TcpHandler.Reconnect();
    }

    public void ConnectUsbAdb()
    {
        if (TcpHandler == null)
        {
            LogWindow.Error("USB ADB connection is unavailable: TcpHandler is missing.");
            return;
        }

        if (NetshareTog != null)
        {
            NetshareTog.SetIsOnWithoutNotify(true);
        }

        TargetIP.text = "PC Service: USB (ADB)";
        ReconnectBtn.gameObject.SetActive(true);
        PlayerPrefs.SetInt(ConnectionTransportPreference, (int)ConnectionTransport.UsbAdb);
        PlayerPrefs.Save();
        LogWindow.Info("USB ADB selected; connecting to 127.0.0.1:63901.");
        TcpHandler.ConnectUsb();
    }

    public void TcpConnect(string ip)
    {
        if (ip != Robot.TcpHandler.USB_ADB_ADDRESS)
        {
            NetshareTog.SetIsOnWithoutNotify(false);
            PlayerPrefs.SetInt(ConnectionTransportPreference, (int)ConnectionTransport.Wifi);
            PlayerPrefs.Save();
        }

        TargetIP.text = "PC Service: " + ip;
        ReconnectBtn.gameObject.SetActive(true);
        TcpHandler.Connect(ip);
        ConnectSuccess();
    }

    public void ConnectSuccess()
    {
        TargetIP.text = "PC Service: " + TcpHandler.GetTargetIP;
    }

    private void OnBindEnterpriseService(bool bind)
    {
        Debug.Log("OnBindEnterpriseService " + bind);
        if (bind)
        {
            _enterpriseServiceBound = true;
            //The shared network function is only available on B-end devices.
            NetshareTog.gameObject.SetActive(true);
            SetUsbToggleLabel("USB network sharing (connect cable first)");
            PXR_Enterprise.GetSwitchSystemFunctionStatus(SystemFunctionSwitchEnum.SFS_USB_TETHERING,
                (value) => { NetshareTog.SetIsOnWithoutNotify(value == 1); });

            string sn = PXR_Enterprise.StateGetDeviceInfo(SystemInfoEnum.EQUIPMENT_SN);
            SetDeviceSN(sn);
        }
    }

    private void SetDeviceSN(string sn)
    {
        TcpHandler.SetDeviceSn(sn);
        Debug.Log("SN: " + sn);
        SN.text = "SN: " + sn;
    }

    private void OnNetShareTog(bool ison)
    {
        Debug.Log("OnNetShareTog:" + ison);
        if (_enterpriseServiceBound)
        {
            if (ison)
                PXR_Enterprise.SwitchSystemFunction(SystemFunctionSwitchEnum.SFS_USB_TETHERING, SwitchEnum.S_ON);
            else
                PXR_Enterprise.SwitchSystemFunction(SystemFunctionSwitchEnum.SFS_USB_TETHERING, SwitchEnum.S_OFF);

            PXR_Enterprise.GetSwitchSystemFunctionStatus(SystemFunctionSwitchEnum.SFS_USB_TETHERING,
                (value) => { Debug.Log("SFS_USB_TETHERING:" + value); });
            return;
        }

        if (ison)
        {
            TargetIP.text = "PC Service: USB (ADB)";
            ReconnectBtn.gameObject.SetActive(true);
            PlayerPrefs.SetInt(ConnectionTransportPreference, (int)ConnectionTransport.UsbAdb);
            PlayerPrefs.Save();
            TcpHandler.ConnectUsb();
        }
        else if (TcpHandler.Transport == ConnectionTransport.UsbAdb)
        {
            PlayerPrefs.SetInt(ConnectionTransportPreference, (int)ConnectionTransport.Wifi);
            PlayerPrefs.Save();
            TcpHandler.Disconnect();
            TargetIP.text = "PC Service: disconnected";
        }
    }

    private void SetUsbToggleLabel(string label)
    {
        Text toggleText = NetshareTog.GetComponentInChildren<Text>(true);
        if (toggleText != null)
        {
            toggleText.text = label;
        }
    }

    public void OnQuit()
    {
        Application.Quit();
    }

    public void OnExtraDevBtn()
    {
        if (ExtraDevicesRequested != null) ExtraDevicesRequested.Invoke();
        else LogWindow.Warn("Galaxis extra-device panel is not ready.");
    }

    public void OnWriteIpBtn()
    {
        if (WifiConnectionRequested != null) WifiConnectionRequested.Invoke();
        else LogWindow.Warn("Galaxis Wi-Fi panel is not ready.");
    }

    private void OnBodyModeDrop(int index)
    {
        TrackingData.TrackingType tType = (TrackingData.TrackingType)bodyModeDrop.value;
        int res = 0;
        bool support = false;

        if (tType == TrackingData.TrackingType.None)
        {
            HighAccuracy.SetIsOnWithoutNotify(false);
            HighAccuracy.gameObject.SetActive(false);
            BodyInfo.color = Color.white;
            BodyInfo.text = "Motion tracker output disabled.";
            UpdateBodyTracking();
            return;
        }

        MotionTrackerMode trackingMode = PXR_MotionTracking.GetMotionTrackerMode();
        if (tType == TrackingData.TrackingType.Body)
        {
            if (trackingMode != MotionTrackerMode.BodyTracking)
            {
                res = PXR_MotionTracking.CheckMotionTrackerModeAndNumber(MotionTrackerMode.BodyTracking,
                    MotionTrackerNum.TWO);
            }

            PXR_MotionTracking.GetBodyTrackingSupported(ref support);
        }
        else if (tType == TrackingData.TrackingType.Motion)
        {
            if (trackingMode != MotionTrackerMode.MotionTracking)
            {
                res = PXR_MotionTracking.CheckMotionTrackerModeAndNumber(MotionTrackerMode.MotionTracking,
                    MotionTrackerNum.ONE);
            }

            support = true;
        }

        if (!support || res != 0)
        {
            BodyInfo.text = tType == TrackingData.TrackingType.Body
                ? "Full-body tracking unavailable: connect and calibrate two motion trackers."
                : "Motion tracking unavailable: connect and calibrate a motion tracker.";
            BodyInfo.color = Color.red;

            bodyModeDrop.SetValueWithoutNotify(0);
            HighAccuracy.SetIsOnWithoutNotify(false);
            HighAccuracy.gameObject.SetActive(false);
            TrackingData.SetTrackingType(TrackingData.TrackingType.None);
            return;
        }

        bool bodyTracking = tType == TrackingData.TrackingType.Body;
        if (!bodyTracking)
        {
            HighAccuracy.SetIsOnWithoutNotify(false);
        }
        HighAccuracy.gameObject.SetActive(bodyTracking);

        BodyInfo.color = Color.white;
        BodyInfo.text = bodyTracking
            ? "Full-body trackers ready; high accuracy can now be enabled."
            : "Motion tracker ready; high accuracy applies only to full-body mode.";

        UpdateBodyTracking();
    }


    public void OnOpenCameraOperate()
    {
        if (CameraObj != null)
        {
            if (Permission.HasUserAuthorizedPermission(Permission.Camera) &&
                Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                CameraObj.SetActive(!CameraObj.activeSelf);
            }
            else if (!CameraObj.activeSelf)
            {
                var permissionCallbacks = new PermissionCallbacks();
                permissionCallbacks.PermissionGranted += PermissionGranted;
                permissionCallbacks.PermissionDenied += PermissionDenied;

                string[] permissions = { Permission.Camera, Permission.Microphone };
                Permission.RequestUserPermissions(permissions, permissionCallbacks);
            }

            if (!Permission.HasUserAuthorizedPermission(Permission.ExternalStorageRead))
            {
                Permission.RequestUserPermission(Permission.ExternalStorageRead);
            }

            if (!Permission.HasUserAuthorizedPermission(Permission.ExternalStorageWrite))
            {
                Permission.RequestUserPermission(Permission.ExternalStorageWrite);
            }
        }
    }

    private void PermissionDenied(string obj)
    {
        LogWindow.Error("Camera or microphone permission denied.");
    }

    private void PermissionGranted(string obj)
    {
        if (CameraObj != null)
        {
            CameraObj.SetActive(true);
        }
    }

    private void RefreshLocalIP()
    {
        string localIP = Utils.GetLocalIPv4();
        LocalIP.text = localIP;
    }

    // Obtain the local IPv6 address
    private string GetLocalIPv6()
    {
        string localIP = "Not found";
        foreach (IPAddress ip in Dns.GetHostAddresses(Dns.GetHostName()))
        {
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                localIP = ip.ToString();
                break;
            }
        }

        return localIP;
    }


    private void OnHeadTog(bool on)
    {
        TrackingData.SetHeadOn(on);
    }

    private void OnControllerTog(bool on)
    {
        TrackingData.SetControllerOn(on);
    }

    private void OnHandTrackingTog(bool on)
    {
        TrackingData.SetHandTrackingOn(on);
    }

    private void OnSendTog(bool on)
    {
        TcpHandler.SendTrackingData = on;
        // Reset FPS
        if (!on)
        {
            FPSDisplay.Reset();
        }
    }

    private void OnHighAccuracy(bool on)
    {
        if (!IsHighAccuracyAvailable)
        {
            HighAccuracy.SetIsOnWithoutNotify(false);
            BodyInfo.color = Color.yellow;
            BodyInfo.text = "High accuracy is available only in full-body tracking mode.";
            return;
        }

        UpdateBodyTracking();
    }

    private void UpdateBodyTracking()
    {
        TrackingData.TrackingType tType = (TrackingData.TrackingType)bodyModeDrop.value;
        HighAccuracy.gameObject.SetActive(tType == TrackingData.TrackingType.Body);
        Debug.Log("UpdateBodyTracking " + tType);
        TrackNum.text = "";
        // Set bone length
        BodyTrackingBoneLength boneLength = new BodyTrackingBoneLength();
        if (bodyModeDrop.value <= 0)
        {
            int ret = PXR_MotionTracking.StopBodyTracking();
            BodyInfo.text = "BodyTracking close";
        }
        else
        {
            MotionTrackerConnectState state = new MotionTrackerConnectState();
            PXR_MotionTracking.GetMotionTrackerConnectStateWithSN(ref state);
            //  PXR_MotionTracking.GetMotionTrackerConnectStateWithSN(ref state);
            TrackNum.text = "Num: " + state.trackerSum;

            if (tType == TrackingData.TrackingType.Body)
            {
                BodyTrackingMode mode = BodyTrackingMode.BTM_FULL_BODY_LOW;
                if (HighAccuracy.isOn)
                {
                    mode = BodyTrackingMode.BTM_FULL_BODY_HIGH;
                }

                // Enable full body motion capture default mode
                int ret = PXR_MotionTracking.StartBodyTracking(mode, boneLength);
                BodyInfo.color = ret == 0 ? Color.white : Color.red;
                BodyInfo.text = ret == 0
                    ? "Body tracking active: " + (HighAccuracy.isOn ? "HIGH accuracy" : "STANDARD")
                    : "Body tracking failed (SDK code " + ret + "). Recalibrate the trackers.";
                Debug.Log(" UpdateBodyTracking :" + ret + " trackerSum:" + state.trackerSum);
            }
            else if (tType == TrackingData.TrackingType.Motion)
            {
                BodyInfo.text = "Start MotionTracking";
            }
        }

        TrackingData.SetTrackingType(tType);
    }

    private float _lastTime = 0;

    // Update is called once per frame
    void Update()
    {
        if (TcpHandler.State != SocketState.WORKING)
        {
            if (Time.time - _lastTime > 2)
            {
                _lastTime = Time.time;
                RefreshLocalIP();
            }
        }

        if (AcontrolerTog != null && AcontrolerTog.isOn)
        {
            if (SendDataAction.action != null && SendDataAction.action.WasReleasedThisFrame())
            {
                SendTog.isOn = !SendTog.isOn;
                LogWindow.Info("Sending data: " + SendTog.isOn);
            }
        }
    }

    public void OnQuitBtn()
    {
        Application.Quit();
    }
}
