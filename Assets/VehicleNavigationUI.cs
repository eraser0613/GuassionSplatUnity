using System;
using System.IO;
using UnityEngine;

public class VehicleNavigationUI : MonoBehaviour
{
    public enum VehicleControlMode
    {
        ViewerCamera,
        Vehicle
    }

    [Header("References")]
    public GSViewerUI viewerUI;
    public SimpleVehicleController vehicle;
    public Camera onboardCamera;
    public CameraTrajectoryRecorder trajectoryRecorder;

    [Header("Vehicle Feed")]
    public bool feedVisible = true;
    [Range(160, 1280)] public int feedWidth = 960;
    [Range(90, 720)] public int feedHeight = 540;
    [Range(1f, 30f)] public float feedFrameRate = 10f;
    public bool flipFeedVertically = false;

    [Header("Trajectory")]
    public string trajectoryOutputDirectory = "";

    public VehicleControlMode CurrentMode => currentMode;

    VehicleControlMode currentMode = VehicleControlMode.ViewerCamera;
    RenderTexture vehicleRenderTexture;
    string statusText = "就绪";
    bool initialized;
    float nextFeedRenderTime;

    void Start()
    {
        ResolveReferences();
        SetupOnboardCamera();
        ApplyControlMode(VehicleControlMode.ViewerCamera);
        initialized = true;
    }

    void OnEnable()
    {
        if (!initialized)
            return;

        SetupOnboardCamera();
        ApplyControlMode(currentMode);
    }

    void Update()
    {
        if (vehicle != null)
            vehicle.SetInputEnabled(currentMode == VehicleControlMode.Vehicle && (viewerUI == null || !viewerUI.IsTextEntryActive));
        if (Input.GetKeyDown(KeyCode.L) && viewerUI != null && !viewerUI.IsTextEntryActive && viewerUI.sceneLighting != null)
            viewerUI.sceneLighting.headlights = !viewerUI.sceneLighting.headlights;
        if (Input.GetKeyDown(KeyCode.Tab) && (viewerUI == null || !viewerUI.IsTextEntryActive))
        {
            ApplyControlMode(currentMode == VehicleControlMode.ViewerCamera
                ? VehicleControlMode.Vehicle
                : VehicleControlMode.ViewerCamera);
        }

        if (feedVisible && (viewerUI == null || viewerUI.IsNavigationPanelOpen) && onboardCamera != null && vehicleRenderTexture != null &&
            Time.unscaledTime >= nextFeedRenderTime)
        {
            onboardCamera.Render();
            nextFeedRenderTime = Time.unscaledTime + 1f / Mathf.Max(1f, feedFrameRate);
        }
    }

    public void DrawDockedControls(ViewerUIStyle style)
    {
        GUILayout.Label("控制模式", style.Section);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("自由相机", currentMode == VehicleControlMode.ViewerCamera ? style.Selected : GUI.skin.button))
            ApplyControlMode(VehicleControlMode.ViewerCamera);
        if (GUILayout.Button("操控机器狗", currentMode == VehicleControlMode.Vehicle ? style.Selected : GUI.skin.button))
            ApplyControlMode(VehicleControlMode.Vehicle);
        GUILayout.EndHorizontal();
        GUILayout.Label($"当前速度  {(vehicle != null ? vehicle.SignedSpeed : 0f):F1} m/s", style.Muted);
        GUILayout.Label("Go2 巡检画面", style.Section);
        bool requestedFeed = GUILayout.Toggle(feedVisible, "显示实时预览");
        if (requestedFeed != feedVisible) SetFeedVisible(requestedFeed);
        if (feedVisible)
        {
            Rect rect = GUILayoutUtility.GetAspectRect(16f / 9f, GUILayout.ExpandWidth(true));
            ViewerUIStyle.Fill(rect, style.Background);
            if (vehicleRenderTexture != null)
                GUI.DrawTextureWithTexCoords(rect, vehicleRenderTexture,
                    flipFeedVertically ? new Rect(0, 1, 1, -1) : new Rect(0, 0, 1, 1), false);
        }
        if (GUILayout.Button("重置机器狗") && vehicle != null)
        {
            vehicle.ResetVehicle();
            statusText = "机器狗已重置";
        }
        GaussianSceneLighting lighting = viewerUI != null ? viewerUI.sceneLighting : null;
        if (lighting != null)
        {
            GUILayout.Label("巡检灯光", style.Section);
            lighting.headlights = GUILayout.Toggle(lighting.headlights, "开启前照灯  ·  L");
            if (lighting.headlights)
            {
                GUILayout.Label($"灯光亮度  {lighting.headlightIntensity:F2}", style.Muted);
                lighting.headlightIntensity = GUILayout.HorizontalSlider(lighting.headlightIntensity, 0f, 2f);
                GUILayout.Label($"照射距离  {lighting.headlightRange:F0} m", style.Muted);
                lighting.headlightRange = GUILayout.HorizontalSlider(lighting.headlightRange, 3f, 60f);
            }
        }
        GUILayout.Label("轨迹记录", style.Section);
        bool recording = trajectoryRecorder != null && trajectoryRecorder.IsRecording;
        if (GUILayout.Button(recording ? "停止记录" : "开始记录", recording ? style.Selected : GUI.skin.button) && trajectoryRecorder != null)
        {
            if (recording) trajectoryRecorder.StopRecording();
            else { trajectoryRecorder.targetCamera = onboardCamera; trajectoryRecorder.StartRecording(); }
            statusText = recording ? "记录已停止" : "正在记录巡检轨迹";
        }
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && trajectoryRecorder != null && trajectoryRecorder.FrameCount > 0;
        if (GUILayout.Button("保存轨迹")) SaveTrajectory();
        GUI.enabled = enabled;
        GUILayout.Label($"已记录 {(trajectoryRecorder != null ? trajectoryRecorder.FrameCount : 0)} 帧", style.Muted);
        GUILayout.Space(12);
        GUILayout.Label("W / S 前后  ·  A / D 转向\nSpace 制动  ·  Tab 切换模式", style.Muted);
        GUILayout.Label(statusText, style.Muted);
    }
    void ResolveReferences()
    {
        if (viewerUI == null)
            viewerUI = FindObjectOfType<GSViewerUI>();
        if (vehicle == null)
            vehicle = FindObjectOfType<SimpleVehicleController>();
    }

    void SetupOnboardCamera()
    {
        if (vehicle == null)
            return;

        bool createdCamera = false;
        if (onboardCamera == null)
        {
            Transform cameraTransform = vehicle.CameraMount.Find("VehicleCamera");
            if (cameraTransform == null)
            {
                var cameraObject = new GameObject("VehicleCamera");
                cameraTransform = cameraObject.transform;
                cameraTransform.SetParent(vehicle.CameraMount, false);
            }

            onboardCamera = cameraTransform.GetComponent<Camera>();
            if (onboardCamera == null)
            {
                onboardCamera = cameraTransform.gameObject.AddComponent<Camera>();
                createdCamera = true;
            }
        }

        if (onboardCamera == Camera.main)
        {
            statusText = "巡检相机不能使用 Main Camera";
            Debug.LogError("[VehicleNavigationUI] Onboard camera must be a dedicated untagged Camera.");
            onboardCamera = null;
            return;
        }

        if (createdCamera)
        {
            onboardCamera.tag = "Untagged";
            onboardCamera.fieldOfView = 60f;
            onboardCamera.nearClipPlane = 0.05f;
            onboardCamera.farClipPlane = 1000f;
            onboardCamera.depth = -2f;
            onboardCamera.clearFlags = CameraClearFlags.SolidColor;
            onboardCamera.backgroundColor = Color.black;
        }
        onboardCamera.enabled = false;

        if (trajectoryRecorder == null)
            trajectoryRecorder = onboardCamera.GetComponent<CameraTrajectoryRecorder>();
        bool createdRecorder = trajectoryRecorder == null;
        if (createdRecorder)
            trajectoryRecorder = onboardCamera.gameObject.AddComponent<CameraTrajectoryRecorder>();
        trajectoryRecorder.targetCamera = onboardCamera;
        if (createdRecorder)
        {
            trajectoryRecorder.exportWidth = feedWidth;
            trajectoryRecorder.exportHeight = feedHeight;
        }

        SetFeedVisible(feedVisible);
    }

    void ApplyControlMode(VehicleControlMode mode)
    {
        currentMode = mode;
        if (viewerUI != null)
            viewerUI.CameraRoamEnabled = mode == VehicleControlMode.ViewerCamera;
        if (vehicle != null)
            vehicle.SetInputEnabled(mode == VehicleControlMode.Vehicle);
        statusText = mode == VehicleControlMode.Vehicle ? "机器狗操控已启用" : "自由相机已启用";
    }

    void SetFeedVisible(bool visible)
    {
        feedVisible = visible;
        if (onboardCamera == null)
            return;

        onboardCamera.enabled = false;
        if (feedVisible)
        {
            EnsureRenderTexture();
            onboardCamera.targetTexture = vehicleRenderTexture;
            nextFeedRenderTime = 0f;
        }
        else
        {
            onboardCamera.targetTexture = null;
            ReleaseRenderTexture();
        }
    }

    void EnsureRenderTexture()
    {
        int width = Mathf.Clamp(feedWidth, 160, 1280);
        int height = Mathf.Clamp(feedHeight, 90, 720);
        if (vehicleRenderTexture != null && vehicleRenderTexture.width == width && vehicleRenderTexture.height == height)
            return;

        ReleaseRenderTexture();
        vehicleRenderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
        {
            name = "Vehicle Camera Feed"
        };
        vehicleRenderTexture.Create();
    }

    void ReleaseRenderTexture()
    {
        if (vehicleRenderTexture == null)
            return;

        vehicleRenderTexture.Release();
        Destroy(vehicleRenderTexture);
        vehicleRenderTexture = null;
    }

    void SaveTrajectory()
    {
        if (trajectoryRecorder == null || trajectoryRecorder.FrameCount <= 0)
            return;

        if (trajectoryRecorder.IsRecording)
            trajectoryRecorder.StopRecording();

        string outputDirectory = string.IsNullOrWhiteSpace(trajectoryOutputDirectory)
            ? Path.Combine(Application.persistentDataPath, "VehicleTrajectories")
            : trajectoryOutputDirectory;

        try
        {
            string path = trajectoryRecorder.SaveRecording(outputDirectory);
            statusText = $"轨迹已保存: {Path.GetFileName(path)}";
            Debug.Log($"[VehicleNavigationUI] Saved trajectory: {path}");
        }
        catch (Exception exception)
        {
            statusText = $"轨迹保存失败: {exception.Message}";
            Debug.LogException(exception);
        }
    }

    void OnDisable()
    {
        if (viewerUI != null)
        {
            viewerUI.ClearExternalUiRect();
            viewerUI.CameraRoamEnabled = true;
        }
        if (vehicle != null)
            vehicle.SetInputEnabled(false);
        if (trajectoryRecorder != null && trajectoryRecorder.IsRecording)
            trajectoryRecorder.StopRecording();
        if (onboardCamera != null)
        {
            onboardCamera.enabled = false;
            onboardCamera.targetTexture = null;
        }
        ReleaseRenderTexture();
    }
}
