using UnityEngine;

public partial class GSViewerUI
{
    public enum ToolPanel { None, Weather, Measure, Capture, Navigation, Training }
    public ToolPanel ActivePanel { get; private set; }
    public bool InterfaceVisible { get; private set; } = true;
    public bool IsTextEntryActive { get; private set; }
    public bool IsNavigationPanelOpen => InterfaceVisible && ActivePanel == ToolPanel.Navigation;
    public Rect SceneDisplayRect { get; private set; }

    const float HeaderHeight = 58f, FooterHeight = 30f, RailWidth = 68f;
    ViewerUIStyle uiStyle;
    Vector2 toolScroll;
    VehicleNavigationUI vehicleNavigation;
    ApproxGsMeasureTool measureTool;
    RenderTexture sceneTexture, originalTarget;
    Camera workspaceCamera;
    Rect originalCameraRect;
    bool advancedPicking;

    public static Rect CalculateSceneRect(float width, float height, bool visible, bool panelOpen)
    {
        if (!visible) return new Rect(0, 0, width, height);
        float rail = Mathf.Min(RailWidth, width * 0.15f);
        float drawer = panelOpen ? Mathf.Min(304f, Mathf.Max(180f, width * 0.3f)) : 0f;
        float left = Mathf.Min(rail + drawer, width * 0.6f);
        return new Rect(left, HeaderHeight, Mathf.Max(1, width - left), Mathf.Max(1, height - HeaderHeight - FooterHeight));
    }

    public void SelectPanel(ToolPanel panel)
    {
        ActivePanel = ActivePanel == panel ? ToolPanel.None : panel;
        toolScroll = Vector2.zero;
    }

    void UpdateWorkspace()
    {
        if (Input.GetKeyDown(KeyCode.F1)) InterfaceVisible = !InterfaceVisible;
        if (Input.GetKeyDown(KeyCode.Escape) && !IsTextEntryActive) ActivePanel = ToolPanel.None;
        SceneDisplayRect = CalculateSceneRect(Screen.width, Screen.height, InterfaceVisible, ActivePanel != ToolPanel.None);
        if (mainCamera == null) return;
        if (workspaceCamera != mainCamera)
        {
            ReleaseWorkspace();
            workspaceCamera = mainCamera;
            originalTarget = mainCamera.targetTexture;
            originalCameraRect = mainCamera.rect;
        }
        int width = Mathf.Max(1, Mathf.RoundToInt(SceneDisplayRect.width));
        int height = Mathf.Max(1, Mathf.RoundToInt(SceneDisplayRect.height));
        if (sceneTexture != null && sceneTexture.width == width && sceneTexture.height == height) return;
        if (sceneTexture != null)
        {
            mainCamera.targetTexture = originalTarget;
            sceneTexture.Release();
            Destroy(sceneTexture);
        }
        // Keep the Gaussian pipeline's viewport at (0,0). Present its complete
        // render in a separate workspace area so no tools cover scene pixels.
        sceneTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
        {
            name = "Viewer Scene", hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear
        };
        sceneTexture.Create();
        mainCamera.rect = new Rect(0, 0, 1, 1);
        mainCamera.targetTexture = sceneTexture;
    }

    public bool IsPointerOverUI()
    {
        var point = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        return !SceneDisplayRect.Contains(point) || (hasExternalUiRect && externalUiRect.Contains(point));
    }

    public Vector2 ScreenToScenePixel(Vector2 screen)
    {
        float bottom = Screen.height - SceneDisplayRect.yMax;
        return new Vector2((screen.x - SceneDisplayRect.x) * mainCamera.pixelWidth / SceneDisplayRect.width,
            (screen.y - bottom) * mainCamera.pixelHeight / SceneDisplayRect.height);
    }

    Vector2 ScenePixelToGUI(Vector2 pixel)
    {
        return new Vector2(SceneDisplayRect.x + pixel.x * SceneDisplayRect.width / mainCamera.pixelWidth,
            SceneDisplayRect.yMax - pixel.y * SceneDisplayRect.height / mainCamera.pixelHeight);
    }

    void OnGUI()
    {
        if (uiStyle == null) uiStyle = new ViewerUIStyle(GUI.skin);
        GUISkin previous = GUI.skin;
        GUI.skin = uiStyle.Skin;
        ViewerUIStyle.Fill(new Rect(0, 0, Screen.width, Screen.height), uiStyle.Background);
        if (sceneTexture != null) GUI.DrawTexture(SceneDisplayRect, sceneTexture, ScaleMode.StretchToFill, false);
        DrawPickScreenMarker();
        if (InterfaceVisible) DrawPickDebugLabels();
        DrawBoxSelectionOverlay();
        if (InterfaceVisible)
        {
            DrawWorkspaceHeader();
            DrawToolRail();
            if (ActivePanel != ToolPanel.None) DrawToolPanel();
            DrawWorkspaceFooter();
        }
        IsTextEntryActive = InterfaceVisible && GUI.GetNameOfFocusedControl().StartsWith("input-");
        GUI.skin = previous;
    }

    void DrawWorkspaceHeader()
    {
        ViewerUIStyle.Fill(new Rect(0, 0, Screen.width, HeaderHeight), uiStyle.Panel);
        ViewerUIStyle.Fill(new Rect(18, 19, 5, 20), uiStyle.Accent);
        GUI.Label(new Rect(34, 10, 150, 36), "GAUSSIAN", uiStyle.Title);
        if (Screen.width > 850) GUI.Label(new Rect(188, 20, 160, 25), "三维场景工作台", uiStyle.Muted);
        if (weatherController != null && Screen.width > 680)
        {
            string label = weatherController.Mode == LightweightWeatherController.WeatherMode.Off
                ? "晴天" : (weatherController.Mode == LightweightWeatherController.WeatherMode.Rain ? "雨天" : "雪天") + $"  {weatherController.Intensity:P0}";
            GUI.Box(new Rect(Screen.width - 360, 13, 100, 32), label, uiStyle.Badge);
        }
        if (GUI.Button(new Rect(Screen.width - 246, 13, 100, 32), "重置视角")) ResetCameraView();
        if (GUI.Button(new Rect(Screen.width - 134, 13, 118, 32), "专注模式  F1")) InterfaceVisible = false;
    }

    void DrawToolRail()
    {
        float rail = Mathf.Min(RailWidth, Screen.width * 0.15f);
        ViewerUIStyle.Fill(new Rect(0, HeaderHeight, rail, Screen.height - HeaderHeight), uiStyle.Panel);
        string[] labels = { "天气", "测量", "采集", "导航", "训练" };
        for (int i = 0; i < labels.Length; i++)
        {
            ToolPanel panel = (ToolPanel)(i + 1);
            if (GUI.Button(new Rect(8, HeaderHeight + 16 + i * 60, rail - 16, 48), labels[i],
                ActivePanel == panel ? uiStyle.RailSelected : uiStyle.Rail)) SelectPanel(panel);
        }
        ViewerUIStyle.Fill(new Rect(rail - 1, HeaderHeight, 1, Screen.height - HeaderHeight), uiStyle.Border);
    }

    void DrawToolPanel()
    {
        float rail = Mathf.Min(RailWidth, Screen.width * 0.15f);
        Rect panel = new Rect(rail, HeaderHeight, SceneDisplayRect.x - rail, SceneDisplayRect.height);
        ViewerUIStyle.Fill(panel, uiStyle.Panel);
        ViewerUIStyle.Fill(new Rect(panel.xMax - 1, panel.y, 1, panel.height), uiStyle.Border);
        string[] titles = { "", "天气环境", "测量与选择", "画面采集", "Go2 机器狗巡检", "模型训练" };
        GUI.Label(new Rect(panel.x + 18, panel.y + 18, panel.width - 65, 30), titles[(int)ActivePanel], uiStyle.Title);
        if (GUI.Button(new Rect(panel.xMax - 48, panel.y + 16, 30, 30), "×")) SelectPanel(ActivePanel);
        GUILayout.BeginArea(new Rect(panel.x + 18, panel.y + 62, Mathf.Max(80, panel.width - 36), Mathf.Max(40, panel.height - 76)));
        toolScroll = GUILayout.BeginScrollView(toolScroll, false, false);
        switch (ActivePanel)
        {
            case ToolPanel.Weather: DrawWeatherControls(); break;
            case ToolPanel.Measure: DrawMeasureControls(); break;
            case ToolPanel.Capture: DrawCapturePanel(); break;
            case ToolPanel.Navigation:
                if (vehicleNavigation == null) vehicleNavigation = FindObjectOfType<VehicleNavigationUI>();
                if (vehicleNavigation != null) vehicleNavigation.DrawDockedControls(uiStyle);
                break;
            case ToolPanel.Training: DrawTrainingControls(); break;
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void DrawWorkspaceFooter()
    {
        Rect footer = new Rect(RailWidth, Screen.height - FooterHeight, Screen.width - RailWidth, FooterHeight);
        ViewerUIStyle.Fill(footer, uiStyle.Background);
        string hint = CameraRoamEnabled ? "右键旋转  ·  中键平移  ·  WASD 移动" : "Go2 巡检  ·  WASD 移动  ·  Space 制动";
        GUI.Label(new Rect(footer.x + 16, footer.y + 3, Mathf.Max(200, footer.width - 330), 24), hint, uiStyle.Muted);
        if (Screen.width > 820)
            GUI.Label(new Rect(Screen.width - 292, footer.y + 3, 276, 24), "Tab 切换操控  ·  Esc 收起  ·  F1 专注", uiStyle.Muted);
    }

    void DrawMeasureControls()
    {
        GUILayout.Label("选择工具后，在主画面中操作。", uiStyle.Muted);
        if (GUILayout.Button(isPickMode ? "结束点选测距" : "点选测距", isPickMode ? uiStyle.Selected : GUI.skin.button)) TogglePickMode();
        if (GUILayout.Button(isBoxSelectMode ? "结束框选" : "框选高亮", isBoxSelectMode ? uiStyle.Selected : GUI.skin.button)) ToggleBoxSelectMode();
        if (GUILayout.Button("清除选择"))
        {
            ClearSelectionHighlight();
            if (measureTool == null) measureTool = FindObjectOfType<ApproxGsMeasureTool>();
            if (measureTool != null) measureTool.ResetMeasurement();
        }
        if (measureTool == null) measureTool = FindObjectOfType<ApproxGsMeasureTool>();
        if (measureTool != null && measureTool.MeasuredDistance.HasValue)
        {
            GUILayout.Label("测量距离", uiStyle.Section);
            GUILayout.Label($"{measureTool.MeasuredDistance.Value:F3} m", uiStyle.Title);
        }
        if (lastPickResult.HasValue)
        {
            var p = lastPickResult.Value.worldPosition;
            GUILayout.Label("当前选点", uiStyle.Section);
            GUILayout.Label($"X  {p.x:F3}\nY  {p.y:F3}\nZ  {p.z:F3}", GUI.skin.box);
        }
        GUILayout.Label(boxSelectText, uiStyle.Muted);
        GUILayout.Space(12);
        advancedPicking = GUILayout.Toggle(advancedPicking, "高级选点设置");
        if (advancedPicking && pixelPicker != null)
        {
            bool center = pixelPicker.pickMode == GsPixelPicker.PickMode.PointCloudCenter;
            center = GUILayout.Toggle(center, "按点云中心选择");
            pixelPicker.pickMode = center ? GsPixelPicker.PickMode.PointCloudCenter : GsPixelPicker.PickMode.RenderContribution;
            if (center)
            {
                GUILayout.Label($"射线容差  {pixelPicker.pointCloudMaxRayDistance:F3}");
                pixelPicker.pointCloudMaxRayDistance = GUILayout.HorizontalSlider(pixelPicker.pointCloudMaxRayDistance, 0.001f, 0.5f);
            }
            else
            {
                GUILayout.Label($"表面透明度  {pixelPicker.surfaceAlpha:F2}");
                pixelPicker.surfaceAlpha = GUILayout.HorizontalSlider(pixelPicker.surfaceAlpha, 0f, 1f);
            }
            bool debug = GUILayout.Toggle(showPickDebug, "显示选点调试标记");
            if (debug != showPickDebug)
            {
                showPickDebug = debug;
                if (!debug) ClearDebugCandidateMarkers();
                else if (lastPickResult.HasValue) ShowDebugCandidates(lastPickResult.Value);
            }
        }
    }

    void DrawCapturePanel()
    {
        GUILayout.Label("保存当前相机画面与位姿。导出的图像不包含工具界面。", uiStyle.Muted);
        GUILayout.Label("画面采集", uiStyle.Section);
        DrawCaptureControls();
        GUILayout.Label("场景显示", uiStyle.Section);
        if (GUILayout.Button(splatRenderer != null && splatRenderer.enabled ? "隐藏点云" : "显示点云")) TogglePointCloud();
        GUILayout.Space(16);
        GUILayout.Label(statusText, uiStyle.Muted);
    }

    void DrawTrainingControls()
    {
        GUILayout.Label("连接训练服务，生成或更新场景模型。", uiStyle.Muted);
        GUILayout.Label("训练数据", uiStyle.Section);
        GUILayout.Label("数据路径");
        GUI.SetNextControlName("input-data-path");
        dataPathInput = GUILayout.TextField(dataPathInput);
        GUILayout.Label("输出目录（可选）");
        GUI.SetNextControlName("input-output-path");
        outputDirInput = GUILayout.TextField(outputDirInput);
        GUILayout.Label("迭代次数");
        GUI.SetNextControlName("input-iterations");
        string count = GUILayout.TextField(iterationsInput.ToString());
        if (int.TryParse(count, out int parsed) && parsed > 0) iterationsInput = parsed;
        mockTraining = GUILayout.Toggle(mockTraining, "测试模式");
        GUILayout.Space(16);
        if (trainingClient == null) { GUILayout.Label("训练服务尚未配置", uiStyle.Muted); return; }
        bool connected = trainingClient.State != TrainingClient.TrainingState.Idle && trainingClient.State != TrainingClient.TrainingState.Error;
        bool training = trainingClient.State == TrainingClient.TrainingState.Training;
        if (!connected)
        {
            if (GUILayout.Button("连接训练服务", uiStyle.Selected)) trainingClient.Connect();
        }
        else if (training)
        {
            if (GUILayout.Button("停止训练")) trainingClient.StopTraining();
            DrawProgressBar(GUILayoutUtility.GetRect(20, 26, GUILayout.ExpandWidth(true)), trainingClient.Progress / 100f, trainingClient.Progress);
            GUILayout.Label($"{trainingClient.CurrentIteration} / {trainingClient.TotalIterations} 次迭代", uiStyle.Muted);
            if (trainingClient.CurrentLoss > 0f) GUILayout.Label($"Loss  {trainingClient.CurrentLoss:F5}", uiStyle.Muted);
        }
        else if (GUILayout.Button("开始训练", uiStyle.Selected)) trainingClient.StartTraining(dataPathInput, outputDirInput, mockTraining, iterationsInput);
        GUILayout.Space(12);
        GUILayout.Label(trainingClient.StatusMessage, uiStyle.Muted);
    }

    void ReleaseWorkspace()
    {
        if (workspaceCamera != null && workspaceCamera.targetTexture == sceneTexture)
        {
            workspaceCamera.targetTexture = originalTarget;
            workspaceCamera.rect = originalCameraRect;
        }
        if (sceneTexture != null) { sceneTexture.Release(); Destroy(sceneTexture); }
        sceneTexture = null;
        workspaceCamera = null;
    }

    void OnDisable() => ReleaseWorkspace();

    void OnDestroy()
    {
        ReleaseWorkspace();
        if (trainingClient != null) trainingClient.OnTrainingComplete -= OnTrainingComplete;
        uiStyle?.Dispose();
    }
}
