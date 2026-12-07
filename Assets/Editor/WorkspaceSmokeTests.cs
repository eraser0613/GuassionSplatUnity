#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class WorkspaceSmokeTests
{
    const string Key = "WorkspaceSmokeTests.Running";
    static GSViewerUI viewer;
    static int stage, nextFrame;
    static double deadline;
    static string output;
    static WorkspaceSmokeTests()
    {
        if (!SessionState.GetBool(Key, false)) return;
        deadline = EditorApplication.timeSinceStartup + 180;
        EditorApplication.update += Tick;
    }

    [MenuItem("3DGS/Run Workspace UI Checks")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/GSTestScene.unity");
        SessionState.SetBool(Key, true);
        stage = nextFrame = 0;
        deadline = EditorApplication.timeSinceStartup + 180;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) { EditorApplication.update -= Tick; return; }
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new TimeoutException("Workspace checks timed out.")); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < Math.Max(10, nextFrame)) return;
        try
        {
            Step(); stage++; nextFrame = Time.frameCount + 5;
        }
        catch (Exception error) { Finish(error); }
    }

    static void Step()
    {
        if (stage == 0)
        {
            viewer = Object.FindObjectOfType<GSViewerUI>();
            Require(viewer != null && viewer.ActivePanel == GSViewerUI.ToolPanel.None, "Tools start collapsed");
            Require(!viewer.showPickDebug, "Diagnostic overlays start hidden");
            foreach (var size in new[] { new Vector2(960, 540), new Vector2(1600, 900), new Vector2(1920, 1080) })
            {
                Rect closed = GSViewerUI.CalculateSceneRect(size.x, size.y, true, false);
                Rect open = GSViewerUI.CalculateSceneRect(size.x, size.y, true, true);
                Rect hidden = GSViewerUI.CalculateSceneRect(size.x, size.y, false, true);
                Require(open.x > closed.x && open.xMax == size.x && open.yMax <= size.y,
                    "Tools reserve space without covering the scene at " + size);
                Require(hidden == new Rect(0, 0, size.x, size.y), "Focus mode uses the full window at " + size);
            }
            output = Path.GetFullPath("Captures/Workspace");
            Directory.CreateDirectory(output);
            CheckCoordinateMapping();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "workspace-default.png"));
            viewer.SelectPanel(GSViewerUI.ToolPanel.Weather);
        }
        else if (stage == 1)
        {
            CheckCoordinateMapping();
            Require(viewer.SceneDisplayRect.x > GSViewerUI.CalculateSceneRect(Screen.width, Screen.height, true, false).x,
                "Open weather controls have a dedicated dock");
            viewer.weatherController.SetWeather(LightweightWeatherController.WeatherMode.Rain);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "workspace-weather.png"));
            viewer.SelectPanel(GSViewerUI.ToolPanel.Navigation);
        }
        else if (stage == 2)
        {
            Require(viewer.IsNavigationPanelOpen, "Navigation preview is available inside its dock");
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "workspace-navigation.png"));
            viewer.SelectPanel(GSViewerUI.ToolPanel.Measure);
        }
        else if (stage == 3)
        {
            CheckCoordinateMapping();
            // A world point projected to the workspace and mapped back must use
            // the same ray as the camera-local picker, including the dock offset.
            Camera camera = viewer.mainCamera;
            Vector3 world = camera.transform.position + camera.transform.forward * 10;
            Vector3 local = camera.WorldToScreenPoint(world);
            Rect display = viewer.SceneDisplayRect;
            Vector2 screen = new Vector2(display.x + local.x * display.width / camera.pixelWidth,
                Screen.height - display.yMax + local.y * display.height / camera.pixelHeight);
            Ray ray = camera.ScreenPointToRay(viewer.ScreenToScenePixel(screen));
            Require(Vector3.Cross(world - ray.origin, ray.direction).magnitude < 0.001f, "Picking ray respects the dock offset");
            var save = typeof(GSViewerUI).GetMethod("SaveCameraImage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            string path = Path.Combine(output, "scene-without-ui.png");
            RenderTexture previous = camera.targetTexture;
            save.Invoke(viewer, new object[] { path });
            Require(File.Exists(path) && camera.targetTexture == previous, "Capture writes a full image and restores the workspace target");
            viewer.enabled = false;
            Require(camera.targetTexture == null, "Disabling the interface restores the camera target");
            Finish(null);
        }
    }

    static void CheckCoordinateMapping()
    {
        Rect rect = viewer.SceneDisplayRect;
        Camera camera = viewer.mainCamera;
        Require(camera.targetTexture != null && camera.pixelWidth == Mathf.RoundToInt(rect.width), "Camera fills only the reserved scene region");
        Vector2 center = new Vector2(rect.center.x, Screen.height - rect.center.y);
        Vector2 local = viewer.ScreenToScenePixel(center);
        Require(Vector2.Distance(local, new Vector2(camera.pixelWidth, camera.pixelHeight) * 0.5f) < 0.01f,
            "Screen input maps to the rendered scene center");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[WorkspaceSmokeTests] FAIL: " + message);
        Debug.Log("[WorkspaceSmokeTests] PASS: " + message);
    }

    static void Finish(Exception error)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        if (error != null) Debug.LogException(error);
        else Debug.Log("[WorkspaceSmokeTests] ALL CHECKS PASSED");
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
#endif
