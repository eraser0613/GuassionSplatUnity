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
    public Rect vehicleWindowRect = new Rect(10f, 10f, 430f, 430f);

    [Header("Trajectory")]
    public string trajectoryOutputDirectory = "";

    public VehicleControlMode CurrentMode => currentMode;

    VehicleControlMode currentMode = VehicleControlMode.ViewerCamera;
    RenderTexture vehicleRenderTexture;
    string statusText = "就绪";
    bool initialized;
    float nextFeedRenderTime;
    GUIStyle centeredLabelStyle;

    void Start()
    {
        ResolveReferences();
        SetupOnboardCamera();
        ApplyControlMode(VehicleControlMode.ViewerCamera);
        NormalizeWindowRect();
        vehicleWindowRect.x = Mathf.Max(10f, Screen.width - vehicleWindowRect.width - 10f);
        vehicleWindowRect.y = Mathf.Max(10f, Screen.height - vehicleWindowRect.height - 10f);
        if (viewerUI != null)
            viewerUI.SetExternalUiRect(vehicleWindowRect);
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
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            ApplyControlMode(currentMode == VehicleControlMode.ViewerCamera
                ? VehicleControlMode.Vehicle
                : VehicleControlMode.ViewerCamera);
        }

        if (feedVisible && onboardCamera != null && vehicleRenderTexture != null &&
            Time.unscaledTime >= nextFeedRenderTime)
        {
            onboardCamera.Render();
            nextFeedRenderTime = Time.unscaledTime + 1f / Mathf.Max(1f, feedFrameRate);
        }
    }

    void OnGUI()
    {
        vehicleWindowRect = GUI.Window(GetInstanceID(), vehicleWindowRect, DrawVehicleWindow, "虚拟导航 / 车载视角");
        if (viewerUI != null)
            viewerUI.SetExternalUiRect(vehicleWindowRect);
    }

    void DrawVehicleWindow(int windowId)
    {
        GUILayout.BeginVertical();
        GUILayout.Space(4f);
        GUILayout.Label($"控制模式: {(currentMode == VehicleControlMode.Vehicle ? "车辆驾驶" : "自由相机")}");
        GUILayout.Label($"车辆速度: {(vehicle != null ? vehicle.SignedSpeed : 0f):F2} m/s");

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("自由相机", GUILayout.Height(28f)))
            ApplyControlMode(VehicleControlMode.ViewerCamera);
        if (GUILayout.Button("驾驶车辆", GUILayout.Height(28f)))
            ApplyControlMode(VehicleControlMode.Vehicle);
        if (GUILayout.Button("重置车辆", GUILayout.Height(28f)) && vehicle != null)
        {
            vehicle.ResetVehicle();
            statusText = "车辆已重置";
        }
        GUILayout.EndHorizontal();

        bool requestedFeedVisible = GUILayout.Toggle(feedVisible, "显示车载实时画面");
        if (requestedFeedVisible != feedVisible)
            SetFeedVisible(requestedFeedVisible);

        Rect feedRect = GUILayoutUtility.GetRect(400f, 225f, GUILayout.ExpandWidth(true));
        GUI.Box(feedRect, GUIContent.none);
        if (feedVisible && vehicleRenderTexture != null)
        {
            Rect textureCoords = flipFeedVertically
                ? new Rect(0f, 1f, 1f, -1f)
                : new Rect(0f, 0f, 1f, 1f);
            GUI.DrawTextureWithTexCoords(feedRect, vehicleRenderTexture, textureCoords, false);
        }
        else
            GUI.Label(feedRect, "车载画面已关闭", CenteredLabelStyle());

        GUILayout.BeginHorizontal();
        if (trajectoryRecorder != null && trajectoryRecorder.IsRecording)
        {
            GUI.color = Color.red;
            if (GUILayout.Button("停止记录", GUILayout.Height(28f)))
            {
                trajectoryRecorder.StopRecording();
                statusText = $"记录已停止，共 {trajectoryRecorder.FrameCount} 帧";
            }
            GUI.color = Color.white;
        }
        else
        {
            if (GUILayout.Button("开始记录", GUILayout.Height(28f)) && trajectoryRecorder != null)
            {
                trajectoryRecorder.targetCamera = onboardCamera;
                trajectoryRecorder.StartRecording();
                statusText = "正在记录车载轨迹";
            }
        }

        bool previousEnabled = GUI.enabled;
        GUI.enabled = trajectoryRecorder != null && trajectoryRecorder.FrameCount > 0;
        if (GUILayout.Button("保存轨迹", GUILayout.Height(28f)))
            SaveTrajectory();
        GUI.enabled = previousEnabled;
        GUILayout.EndHorizontal();

        int frameCount = trajectoryRecorder != null ? trajectoryRecorder.FrameCount : 0;
        GUILayout.Label($"轨迹帧数: {frameCount} | Tab 切换控制模式");
        GUILayout.Label($"状态: {statusText}");
        GUILayout.EndVertical();
        GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
    }

    void ResolveReferences()
    {
        if (viewerUI == null)
            viewerUI = FindObjectOfType<GSViewerUI>();
        if (vehicle == null)
            vehicle = FindObjectOfType<SimpleVehicleController>();
    }

    void NormalizeWindowRect()
    {
        if (vehicleWindowRect.width <= 0f)
            vehicleWindowRect.width = 430f;
        if (vehicleWindowRect.height <= 0f)
            vehicleWindowRect.height = 430f;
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
            statusText = "车载相机不能使用 Main Camera";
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
        statusText = mode == VehicleControlMode.Vehicle ? "车辆驾驶已启用" : "自由相机已启用";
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

    GUIStyle CenteredLabelStyle()
    {
        if (centeredLabelStyle == null)
        {
            centeredLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter
            };
        }
        return centeredLabelStyle;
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
