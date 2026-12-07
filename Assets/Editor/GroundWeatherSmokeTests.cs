#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class GroundWeatherSmokeTests
{
    const string Key = "GroundWeatherSmokeTests.Running";
    static int stage, nextFrame;
    static double deadline;
    static GroundWeatherController ground;
    static LightweightWeatherController weather;
    static Camera main, vehicle;
    static Vector3 originalPosition;
    static Quaternion originalRotation;
    static DepthTextureMode originalDepth;
    static string output;
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct ViewData
    {
        public Vector4 position;
        public Vector2 axis1, axis2;
        public uint color0, color1;
    }

    static GroundWeatherSmokeTests()
    {
        if (!SessionState.GetBool(Key, false)) return;
        deadline = EditorApplication.timeSinceStartup + 240;
        EditorApplication.update += Tick;
    }

    [MenuItem("3DGS/Weather/Run Ground Weather Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/GSTestScene.unity");
        SessionState.SetBool(Key, true);
        stage = nextFrame = 0;
        deadline = EditorApplication.timeSinceStartup + 240;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) { EditorApplication.update -= Tick; return; }
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new TimeoutException("Ground weather checks timed out.")); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < Math.Max(8, nextFrame)) return;
        try
        {
            Step();
            stage++;
            nextFrame = Time.frameCount + 4;
        }
        catch (Exception exception) { Finish(exception); }
    }

    static void Step()
    {
        switch (stage)
        {
            case 0:
                ground = Object.FindObjectOfType<GroundWeatherController>();
                Require(ground != null && ground.ground != null && ground.splats != null, "Ground and 3DGS are wired");
                weather = ground.weather;
                // Keep the background fixed for the ground/foreground pixel comparisons.
                if (ground.sky != null) ground.sky.enabled = false;
                Require(weather.groundWeather == ground && ground.surfaceEffects, "Viewer defaults to ground effects enabled");
                main = weather.viewerUI.mainCamera;
                vehicle = weather.vehicleUI.onboardCamera;
                originalPosition = vehicle.transform.position;
                originalRotation = vehicle.transform.rotation;
                originalDepth = main.depthTextureMode;
                output = Path.Combine(Path.GetTempPath(), "GaussianGroundWeather");
                Directory.CreateDirectory(output);
                Vector4 plane = ground.GroundPlane;
                Matrix4x4 reflection = GroundWeatherController.ReflectionMatrix(plane);
                Vector3 sample = ground.ground.transform.position + ground.ground.Normal * 3f;
                Vector3 reflected = reflection.MultiplyPoint(sample);
                Require(Vector3.Distance(reflection.MultiplyPoint(reflected), sample) < 0.001f, "Reflection transform is an involution");
                Require(Mathf.Abs(Vector3.Dot(ground.ground.Normal, reflected - ground.ground.transform.position) + 3f) < 0.001f,
                    "Reflection uses the tilted ground plane");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Capture(main, "dry-main");
                Capture(vehicle, "dry-vehicle");
                break;
            case 1:
                weather.SetIntensity(0.65f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                Capture(main, "rain-main");
                Capture(vehicle, "rain-vehicle");
                Require(ground.ActiveCameraCount == 2, "Independent resources for both views");
                Require(ground.ReflectionRenderCount >= 2, "Both views render the actual reflected 3DGS scene");
                SaveTexture(ground.GetReflectionTexture(vehicle), "reflection-vehicle");
                SaveDepth(ground.GetDepthTexture(vehicle));
                CheckRestoredView();
                weather.SetIntensity(0);
                ground.debugView = 1;
                Capture(main, "mask-main");
                Capture(vehicle, "mask-vehicle");
                ground.debugView = 2;
                Capture(vehicle, "height-vehicle");
                ground.debugView = 0;
                Capture(vehicle, "surface-only-rain");
                CheckGroundOnlyChange("surface-only-rain");
                break;
            case 2:
                weather.SetIntensity(0.45f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Snow);
                Capture(main, "snow-main");
                Capture(vehicle, "snow-vehicle");
                ground.snowCoverage = 0.25f;
                Capture(vehicle, "snow-light-vehicle");
                ground.snowCoverage = 0.95f;
                Capture(vehicle, "snow-heavy-vehicle");
                ground.snowCoverage = 0.78f;
                weather.SetIntensity(0);
                Capture(vehicle, "surface-only-snow");
                CheckGroundOnlyChange("surface-only-snow");
                ground.snowCoverage = 0;
                Capture(vehicle, "snow-zero-coverage");
                ground.snowCoverage = 0.78f;
                Require(!ShaderUtil.ShaderHasError(ground.surfaceShader) && !ShaderUtil.ShaderHasError(ground.splatSurfaceShader),
                    "Ground and reflection shaders compile on Direct3D 12");
                break;
            case 3:
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                weather.SetIntensity(0.65f);
                ground.reflectionStrength = 0;
                Capture(vehicle, "rain-no-reflection");
                ground.reflectionStrength = 1.3f;
                Capture(vehicle, "rain-strong-reflection");
                vehicle.transform.position += ground.ground.Right * 2f;
                vehicle.transform.rotation = Quaternion.AngleAxis(12f, ground.ground.Normal) * originalRotation;
                Capture(vehicle, "rain-moved-vehicle");
                vehicle.transform.SetPositionAndRotation(originalPosition, originalRotation);
                ground.reflectionStrength = 1f;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Capture(main, "off-main");
                ground.enabled = false;
                Require(ground.ActiveCameraCount == 0, "Disable releases per-camera resources");
                Require(main.depthTextureMode == originalDepth, "Disable restores requested depth mode");
                Require(main.GetCommandBuffers(CameraEvent.BeforeForwardAlpha).All(c => c.name != "3DGS Ground Weather"),
                    "Disable removes owned command buffers");
                break;
            case 4:
                Require(!Resources.FindObjectsOfTypeAll<RenderTexture>().Any(t => t.name.StartsWith("Ground Weather")),
                    "No owned render textures survive disable");
                ground.enabled = true;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                Capture(vehicle, "rain-reenabled-vehicle");
                Require(ground.GetReflectionTexture(vehicle) != null, "Re-enable rebuilds reflection resources");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Finish(null);
                break;
        }
    }

    static void Capture(Camera camera, string name)
    {
        RenderTexture previous = camera.targetTexture;
        RenderTexture target = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.ARGB32);
        try { camera.targetTexture = target; camera.Render(); SaveTexture(target, name); }
        finally { camera.targetTexture = previous; RenderTexture.ReleaseTemporary(target); }
    }

    static void SaveTexture(RenderTexture target, string name)
    {
        RenderTexture previous = RenderTexture.active;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; Object.Destroy(image); }
    }

    static void SaveDepth(RenderTexture target)
    {
        RenderTexture previous = RenderTexture.active;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
        try
        {
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, "depth-vehicle.f32"), image.GetRawTextureData());
            Color[] pixels = image.GetPixels();
            int valid = pixels.Count(p => p.a > 0.5f);
            int groundPixels = pixels.Count(p => p.a > 0.5f && p.g / p.a > 0.7f);
            Debug.Log($"[GroundWeatherSmokeTests] Depth pixels: {valid}, ground contributors: {groundPixels}");
            Require(valid > pixels.Length / 4, "3DGS depth pass contains scene geometry");
            Require(groundPixels > pixels.Length / 100, "Ground pass identifies a visible ground region");
        }
        finally { RenderTexture.active = previous; Object.Destroy(image); }
    }

    static void CheckRestoredView()
    {
        var before = new ViewData[64];
        var after = new ViewData[64];
        ground.splats.GpuView.GetData(before, 0, 0, before.Length);
        using (var commands = new CommandBuffer())
        {
            ground.splats.PublicSortPoints(commands, vehicle);
            ground.splats.PublicCalcViewData(commands, vehicle);
            Graphics.ExecuteCommandBuffer(commands);
        }
        ground.splats.GpuView.GetData(after, 0, 0, after.Length);
        Require(before.Zip(after, (a, b) => Vector4.Distance(a.position, b.position) < 0.001f).All(value => value),
            "Reflection restores 3DGS view data for picking and subsequent rendering");
    }

    static void CheckGroundOnlyChange(string name)
    {
        var dry = new Texture2D(2, 2);
        var wet = new Texture2D(2, 2);
        var mask = new Texture2D(2, 2);
        try
        {
            dry.LoadImage(File.ReadAllBytes(Path.Combine(output, "dry-vehicle.png")));
            wet.LoadImage(File.ReadAllBytes(Path.Combine(output, name + ".png")));
            mask.LoadImage(File.ReadAllBytes(Path.Combine(output, "mask-vehicle.png")));
            Color32[] a = dry.GetPixels32(), b = wet.GetPixels32(), m = mask.GetPixels32();
            double groundError = 0, foregroundError = 0;
            int groundCount = 0, foregroundCount = 0;
            for (int i = 0; i < a.Length; i++)
            {
                double difference = (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b)) / 3.0;
                if (m[i].r > 240) { groundError += difference; groundCount++; }
                if (m[i].r < 2) { foregroundError += difference; foregroundCount++; }
            }
            groundError /= Math.Max(1, groundCount);
            foregroundError /= Math.Max(1, foregroundCount);
            Debug.Log($"[GroundWeatherSmokeTests] {name}: ground RGB change {groundError:F3}/255, foreground {foregroundError:F3}/255");
            Require(groundError > 2 && foregroundError < 0.1, name + " changes ground while preserving foreground equipment");
        }
        finally { Object.Destroy(dry); Object.Destroy(wet); Object.Destroy(mask); }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[GroundWeatherSmokeTests] FAIL: " + message);
        Debug.Log("[GroundWeatherSmokeTests] PASS: " + message);
    }

    static void Finish(Exception exception)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        if (exception != null) Debug.LogException(exception);
        else Debug.Log("[GroundWeatherSmokeTests] ALL CHECKS PASSED. Captures: " + output);
        if (Application.isBatchMode) EditorApplication.Exit(exception == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
#endif
