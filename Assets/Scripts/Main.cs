using System;
using Unity.XR.PICO.TOBSupport;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

public class Main : MonoBehaviour
{
    private void Awake()
    {
        DebugManager.instance.enableRuntimeUI = false;
        Application.logMessageReceived += OnLogMessageReceived;

        // Create the product UI before calling optional headset services. Some
        // consumer PICO models do not ship the ToB native library; those calls
        // must never be able to abort the UI bootstrap.
        if (GetComponent<GalaxisTeleopUI>() == null)
        {
            gameObject.AddComponent<GalaxisTeleopUI>();
        }

        XRSettings.eyeTextureResolutionScale = 1.5f;
        PXR_Manager.EnableVideoSeeThrough = true;
        TrySetSecurityZone(SwitchEnum.S_OFF);
    }

    private void OnLogMessageReceived(string condition, string stackTrace, LogType type)
    {
        LogView.Push(condition, stackTrace, type);
        if (type == LogType.Error)
        {
            GalaxisTeleopUI ui = GetComponent<GalaxisTeleopUI>();
            if (ui != null) ui.ReportRuntimeError(condition);
        }
    }

    private void OnEnable()
    {
        if (Application.platform == RuntimePlatform.Android)
        {
            Debug.Log("OnEnable");
            TryOpenVstCamera();
        }
    }

    private void OnDisable()
    {
        if (Application.platform == RuntimePlatform.Android)
        {
            Debug.Log("OnDisable");
            TryCloseVstCamera();
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        Debug.Log("OnApplicationPause " + pauseStatus);
        if (pauseStatus)
        {
            TryCloseVstCamera();
            TrySetSecurityZone(SwitchEnum.S_ON);
        }
        else
        {
            PXR_Manager.EnableVideoSeeThrough = true;
            TrySetSecurityZone(SwitchEnum.S_OFF);
            TryOpenVstCamera();
        }
    }

    private static void TrySetSecurityZone(SwitchEnum state)
    {
        TryEnterpriseCall(
            () => PXR_Enterprise.SwitchSystemFunction(
                SystemFunctionSwitchEnum.SFS_SECURITY_ZONE_PERMANENTLY, state),
            "security-zone control");
    }

    private static void TryOpenVstCamera()
    {
        TryEnterpriseCall(
            () => Debug.Log("openVstRes:" + PXR_Enterprise.OpenVSTCamera()),
            "VST camera open");
    }

    private static void TryCloseVstCamera()
    {
        TryEnterpriseCall(() => { PXR_Enterprise.CloseVSTCamera(); }, "VST camera close");
    }

    private static void TryEnterpriseCall(Action operation, string label)
    {
        if (Application.platform != RuntimePlatform.Android) return;

        try
        {
            operation();
        }
        catch (DllNotFoundException exception)
        {
            Debug.LogWarning($"Optional PICO ToB {label} is unavailable on this headset: {exception.Message}");
        }
        catch (EntryPointNotFoundException exception)
        {
            Debug.LogWarning($"Optional PICO ToB {label} is unsupported by this runtime: {exception.Message}");
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Optional PICO ToB {label} failed without blocking startup: {exception.Message}");
        }
    }
}
