using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class GalaxisUIValidator
{
    private const string PrefabPath = "Assets/Resources/Main.prefab";
    private const string ScenePath = "Assets/Main.unity";
    private const string PreviewPath = "/tmp/galaxis-vr-teleop-ui.png";

    public static void ValidateAndCapture()
    {
        GameObject instance = null;
        GameObject cameraObject = null;
        GameObject previewCanvasObject = null;
        RenderTexture renderTexture = null;
        Texture2D image = null;

        try
        {
            ValidateSceneBindings();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) throw new InvalidOperationException("Main prefab was not found.");

            instance = UnityEngine.Object.Instantiate(prefab);
            UIOperate backend = instance.GetComponentInChildren<UIOperate>(true);
            Canvas canvas = backend != null ? backend.GetComponentInChildren<Canvas>(true) : null;
            if (backend == null || canvas == null) throw new InvalidOperationException("UI backend or Canvas was not found.");

            GalaxisTeleopUI ui = instance.AddComponent<GalaxisTeleopUI>();
            MethodInfo start = typeof(GalaxisTeleopUI).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            if (start == null) throw new InvalidOperationException("Galaxis UI start method was not found.");
            start.Invoke(ui, null);
            Canvas.ForceUpdateCanvases();

            RectTransform root = canvas.transform.Find("Galaxis VR Control Center") as RectTransform;
            if (root == null) throw new InvalidOperationException("Generated Galaxis UI root was not found.");
            RectTransform collapsed = canvas.transform.Find("Panel Handle") as RectTransform;
            if (collapsed == null) throw new InvalidOperationException("Galaxis panel handle was not found.");

            ValidateCanvas(canvas);
            ValidateBounds(root);
            ValidateBoundsInsideCanvas((RectTransform)canvas.transform, collapsed);
            ValidatePrimaryRegions(root);
            ValidateControls(root);
            ValidateReadableText(root);
            UISurroundDrag handleDrag = collapsed.GetComponent<UISurroundDrag>();
            if (handleDrag == null || handleDrag.Target == null || handleDrag.ToggleAction == null)
                throw new InvalidOperationException("Panel handle is not connected to drag/click behavior.");
            ValidateStateAdapterPresentationHidden(canvas, root, collapsed);
            ValidateCollapseBehavior(ui, root, collapsed);

            cameraObject = new GameObject("Galaxis UI Preview Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.72f, 0.78f, 0.84f, 1f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 10f;
            camera.cullingMask = 1 << 30;

            previewCanvasObject = new GameObject("Galaxis Preview Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            previewCanvasObject.layer = 30;
            Canvas previewCanvas = previewCanvasObject.GetComponent<Canvas>();
            previewCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            previewCanvas.worldCamera = camera;
            previewCanvas.planeDistance = 1f;
            CanvasScaler scaler = previewCanvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(GalaxisTeleopUI.CanvasWidth, GalaxisTeleopUI.CanvasHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            root.SetParent(previewCanvasObject.transform, false);
            collapsed.SetParent(previewCanvasObject.transform, false);
            SetLayerRecursively(root.gameObject, 30);
            SetLayerRecursively(collapsed.gameObject, 30);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            Canvas.ForceUpdateCanvases();

            image = new Texture2D(1440, 810, TextureFormat.RGBA32, false);
            MethodInfo showPage = typeof(GalaxisTeleopUI).GetMethod("ShowPage", BindingFlags.Instance | BindingFlags.NonPublic);
            if (showPage == null) throw new InvalidOperationException("Page switching handler was not found.");
            RenderTexture previous = RenderTexture.active;
            for (int page = 0; page < 3; page++)
            {
                renderTexture = new RenderTexture(1440, 810, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = renderTexture;
                showPage.Invoke(ui, new object[] { page });
                Canvas.ForceUpdateCanvases();
                RenderTexture.active = renderTexture;
                GL.Clear(true, true, camera.backgroundColor);
                RenderTexture.active = previous;
                camera.Render();
                camera.Render();
                RenderTexture.active = renderTexture;
                image.ReadPixels(new Rect(0, 0, 1440, 810), 0, 0);
                image.Apply();
                string path = page == 0 ? PreviewPath : "/tmp/galaxis-vr-teleop-ui-page-" + (page + 1) + ".png";
                File.WriteAllBytes(path, image.EncodeToPNG());
                camera.targetTexture = null;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(renderTexture);
                renderTexture = null;
            }
            RenderTexture.active = previous;

            Debug.Log("Galaxis UI validation passed. Preview: " + PreviewPath);
            EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorApplication.Exit(1);
        }
        finally
        {
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            if (renderTexture != null) UnityEngine.Object.DestroyImmediate(renderTexture);
            if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (previewCanvasObject != null) UnityEngine.Object.DestroyImmediate(previewCanvasObject);
            if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
        }
    }

    private static void SetLayerRecursively(GameObject target, int layer)
    {
        target.layer = layer;
        foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
    }

    private static void ValidateBounds(RectTransform root)
    {
        Bounds rootBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, root);
        foreach (RectTransform child in root.GetComponentsInChildren<RectTransform>(true).Where(item => item != root))
        {
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, child);
            const float tolerance = 0.5f;
            if (bounds.min.x < rootBounds.min.x - tolerance || bounds.max.x > rootBounds.max.x + tolerance ||
                bounds.min.y < rootBounds.min.y - tolerance || bounds.max.y > rootBounds.max.y + tolerance)
            {
                throw new InvalidOperationException("UI element is outside the canvas: " + child.name);
            }
        }
    }

    private static void ValidateCanvas(Canvas canvas)
    {
        RectTransform rect = (RectTransform)canvas.transform;
        if (Mathf.Abs(rect.rect.width - GalaxisTeleopUI.CanvasWidth) > 0.5f ||
            Mathf.Abs(rect.rect.height - GalaxisTeleopUI.CanvasHeight) > 0.5f)
        {
            throw new InvalidOperationException(
                $"Expected a {GalaxisTeleopUI.CanvasWidth}x{GalaxisTeleopUI.CanvasHeight} canvas, got {rect.rect.width}x{rect.rect.height}.");
        }
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null || scaler.dynamicPixelsPerUnit < GalaxisTeleopUI.DynamicPixelsPerUnit - 0.01f)
            throw new InvalidOperationException("World-space dynamic font sampling is below the required 3x density.");
    }

    private static void ValidatePrimaryRegions(RectTransform root)
    {
        string[] names = { "Header", "Navigation", "Content", "Safety" };
        Rect[] regions = names.Select(name =>
        {
            RectTransform child = root.Find(name) as RectTransform;
            if (child == null) throw new InvalidOperationException("Primary UI region was not found: " + name);
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, child);
            return new Rect(bounds.min.x, bounds.min.y, bounds.size.x, bounds.size.y);
        }).ToArray();

        for (int left = 0; left < regions.Length; left++)
        {
            for (int right = left + 1; right < regions.Length; right++)
            {
                if (regions[left].Overlaps(regions[right]))
                {
                    throw new InvalidOperationException(names[left] + " overlaps " + names[right]);
                }
            }
        }
    }

    private static void ValidateControls(RectTransform root)
    {
        Button[] buttons = root.GetComponentsInChildren<Button>(true);
        if (buttons.Length < 10)
            throw new InvalidOperationException("The VR dashboard does not contain the expected interactive controls.");

        string[] required =
        {
            "Reconnect", "Wi-Fi Connection", "USB ADB Connection", "Tracker Mode None", "Tracker Mode Body",
            "Tracker Mode Motion", "Galaxis Native Modal Host", "Video Source",
            "Listen", "Request PC Camera", "Save Camera Parameters", "Start Recording",
            "Extra Devices", "Reconnect Service", "Quit Application", "Emergency Stop",
            "Header Quit", "Page Tab 0", "Page Tab 1", "Page Tab 2"
        };
        foreach (string control in required)
        {
            if (!root.GetComponentsInChildren<RectTransform>(true).Any(item => item.name == control))
                throw new InvalidOperationException("Required VR control was not found: " + control);
        }
        if (root.GetComponentsInChildren<Button>(true).Count(button => button.name.StartsWith("Toggle Switch")) < 8)
            throw new InvalidOperationException("Not all tracking and recording toggles were migrated.");
    }

    private static void ValidateReadableText(RectTransform root)
    {
        foreach (Text label in root.GetComponentsInChildren<Text>(true))
        {
            if (label.fontSize < 11)
                throw new InvalidOperationException("Generated text is too small for headset viewing: " + label.text);
            if (string.IsNullOrWhiteSpace(label.text)) continue;

            RectTransform rect = (RectTransform)label.transform;
            if (label.preferredHeight > rect.rect.height + 1.5f)
            {
                throw new InvalidOperationException(
                    "Generated text is vertically clipped: '" + label.text + "' needs " +
                    label.preferredHeight + " but has " + rect.rect.height + ".");
            }
        }
    }

    private static void ValidateBoundsInsideCanvas(RectTransform canvas, RectTransform target)
    {
        Bounds canvasBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, canvas);
        Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, target);
        if (bounds.min.x < canvasBounds.min.x - 0.5f || bounds.max.x > canvasBounds.max.x + 0.5f ||
            bounds.min.y < canvasBounds.min.y - 0.5f || bounds.max.y > canvasBounds.max.y + 0.5f)
            throw new InvalidOperationException(target.name + " is outside the world-space canvas.");
    }

    private static void ValidateStateAdapterPresentationHidden(Canvas canvas, RectTransform root, RectTransform collapsed)
    {
        foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(true))
        {
            Transform candidate = graphic.transform;
            bool isNew = candidate == root || candidate.IsChildOf(root) ||
                         candidate == collapsed || candidate.IsChildOf(collapsed);
            if (!isNew && graphic.enabled)
                throw new InvalidOperationException("A serialized scene graphic remains enabled behind the Galaxis UI: " + graphic.name);
        }
    }

    private static void ValidateCollapseBehavior(GalaxisTeleopUI ui, RectTransform root, RectTransform collapsed)
    {
        MethodInfo collapse = typeof(GalaxisTeleopUI).GetMethod("CollapseInterface", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo expand = typeof(GalaxisTeleopUI).GetMethod("ExpandInterface", BindingFlags.Instance | BindingFlags.NonPublic);
        if (collapse == null || expand == null)
            throw new InvalidOperationException("Collapse or expand handler was not found.");

        collapse.Invoke(ui, null);
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        CanvasGroup collapsedGroup = collapsed.GetComponent<CanvasGroup>();
        if (group == null || group.alpha > 0.001f || group.blocksRaycasts || group.interactable ||
            collapsedGroup == null || collapsedGroup.alpha < 0.999f || !collapsedGroup.blocksRaycasts ||
            !collapsedGroup.interactable)
            throw new InvalidOperationException("Collapsing did not hide the dashboard while retaining the panel handle.");

        expand.Invoke(ui, null);
        if (!root.gameObject.activeSelf || group.alpha < 0.999f || !group.blocksRaycasts || !group.interactable ||
            collapsedGroup.alpha < 0.999f || !collapsedGroup.blocksRaycasts || !collapsedGroup.interactable)
            throw new InvalidOperationException("Expanding did not restore the full dashboard.");
    }

    private static void ValidateSceneBindings()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            UIOperate backend = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<UIOperate>(true)).FirstOrDefault();
            UICameraCtrl camera = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<UICameraCtrl>(true)).FirstOrDefault();

            if (backend == null || backend.HeadTog == null || backend.ControllerTog == null ||
                backend.SendTog == null || backend.NetshareTog == null || backend.TcpHandler == null)
                throw new InvalidOperationException("Main scene teleoperation bindings are incomplete.");

            if (camera == null || camera.listenBtn == null || camera.RecordBtn == null ||
                camera.visionToggle == null || camera.trackingToggle == null)
                throw new InvalidOperationException("Main scene vision/recording bindings are incomplete.");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
