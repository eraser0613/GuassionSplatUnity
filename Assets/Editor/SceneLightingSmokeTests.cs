#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Mathematics;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class SceneLightingSmokeTests
{
    const string Key = "SceneLightingSmokeTests.Running";
    [StructLayout(LayoutKind.Sequential)]
    struct ViewData { public Vector4 pos; public Vector2 axis1, axis2; public uint color0, color1; }
    static GaussianSceneLighting lighting;
    static LightweightWeatherController weather;
    static GroundWeatherController ground;
    static Camera main, vehicle;
    static ViewData[] baseline, dark;
    static Color32[] reflectionOff;
    static int stage, nextFrame;
    static double deadline, nextTime;
    static string output;

    static SceneLightingSmokeTests()
    {
        if (!SessionState.GetBool(Key, false)) return;
        deadline = EditorApplication.timeSinceStartup + 240;
        EditorApplication.update += Tick;
    }

    [MenuItem("3DGS/Weather/Run Scene Lighting Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/GSTestScene.unity");
        SessionState.SetBool(Key, true);
        stage = nextFrame = 0;
        nextTime = 0;
        deadline = EditorApplication.timeSinceStartup + 240;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) { EditorApplication.update -= Tick; return; }
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new TimeoutException("Lighting checks timed out")); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < Math.Max(10, nextFrame) || EditorApplication.timeSinceStartup < nextTime) return;
        try { Step(); stage++; nextFrame = Time.frameCount + 5; }
        catch (Exception error) { Finish(error); }
    }

    static void Step()
    {
        switch (stage)
        {
            case 0:
                lighting = Object.FindObjectOfType<GaussianSceneLighting>();
                Require(lighting != null && lighting.splats != null && lighting.vehicle != null, "Scene lighting and vehicle are wired");
                weather = lighting.sky.weather;
                ground = weather.groundWeather;
                main = weather.viewerUI.mainCamera;
                vehicle = weather.vehicleUI.onboardCamera;
                lighting.sky.transitionSeconds = 0;
                lighting.sky.cloudSpeed = 0;
                lighting.headlights = false;
                ground.surfaceEffects = false;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                output = Path.GetFullPath("Captures/SceneLighting");
                Directory.CreateDirectory(output);
                Capture(vehicle, "clear-vehicle");
                Capture(main, "clear-main");
                baseline = ReadView();
                break;
            case 1:
                weather.SetIntensity(1);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                HidePrecipitation();
                Color32[] unlit = Capture(vehicle, "overcast-lights-off");
                Capture(main, "overcast-main");
                dark = ReadView();
                CheckView(baseline, dark, true);
                Require(lighting.AmbientMultiplier.x < 0.4f, "Weather lowers the whole scene exposure");
                lighting.headlights = true;
                Color32[] lit = Capture(vehicle, "overcast-lights-on");
                CheckBrighter(unlit, lit, "Vehicle headlights visibly brighten nearby scene pixels");
                Capture(main, "headlights-main");
                CheckView(dark, ReadView(), false);
                Quaternion rotation = lighting.vehicle.transform.rotation;
                Vector3 oldDirection = lighting.HeadlightDirection;
                lighting.vehicle.transform.rotation = Quaternion.AngleAxis(90, ground.ground.Normal) * rotation;
                lighting.RefreshLighting();
                Require(Vector3.Dot(oldDirection, lighting.HeadlightDirection) < 0.1f, "Headlight cone follows vehicle rotation");
                Require(Vector3.Distance(lighting.HeadlightPosition, lighting.vehicle.transform.TransformPoint(lighting.headlightLocalPosition)) < 0.001f,
                    "Headlight source stays attached to the vehicle");
                Capture(main, "headlights-turned");
                lighting.vehicle.transform.rotation = rotation;
                lighting.headlights = false;
                Capture(main, "headlights-off-restored");
                CheckIdenticalColors(dark, ReadView(), "Turning headlights off restores the overcast colors");
                lighting.enabled = false;
                Capture(main, "lighting-disabled");
                Require(lighting.splats.SpatialLighting == null, "Disable releases the renderer lighting binding");
                CheckIdenticalColors(baseline, ReadView(), "Disable restores original colors without stale compute state");
                lighting.enabled = true;
                lighting.headlights = false;
                ground.surfaceEffects = true;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Snow);
                break;
            case 2:
                HidePrecipitation();
                Color32[] snowOff = Capture(vehicle, "snow-lights-off");
                lighting.headlights = true;
                Color32[] snowOn = Capture(vehicle, "snow-lights-on");
                CheckBrighter(snowOff, snowOn, "Headlights illuminate deposited snow");
                lighting.headlights = false;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                ground.reflectionFramesPerSecond = 30;
                break;
            case 3:
                Capture(vehicle, "wet-lights-off");
                reflectionOff = SaveTexture(ground.GetReflectionTexture(vehicle), "reflection-lights-off");
                lighting.headlights = true;
                nextTime = EditorApplication.timeSinceStartup + 0.2;
                break;
            case 4:
                Capture(vehicle, "wet-lights-on");
                Color32[] reflectionOn = SaveTexture(ground.GetReflectionTexture(vehicle), "reflection-lights-on");
                CheckBrighter(reflectionOff, reflectionOn, "Planar reflection includes the relit Gaussian scene", 20);
                Require(!ShaderUtil.ShaderHasError(ground.surfaceShader), "Ground lighting shader has no compilation errors");
                lighting.headlights = false;
                ground.surfaceEffects = false;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Capture(main, "clear-restored");
                CheckIdenticalColors(baseline, ReadView(), "Clear weather restores the captured scene exactly");
                Finish(null);
                break;
        }
    }

    static void HidePrecipitation()
    {
        // Keep the production precipitation state, but isolate lighting in image comparisons.
        foreach (var renderer in weather.GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = true;
    }

    static ViewData[] ReadView()
    {
        var data = new ViewData[Math.Min(32768, lighting.splats.splatCount)];
        lighting.splats.GpuView.GetData(data, 0, 0, data.Length);
        return data;
    }

    static float Brightness(ViewData data) => math.f16tof32(data.color0 >> 16) * 0.2126f
        + math.f16tof32(data.color0 & 65535) * 0.7152f + math.f16tof32(data.color1 >> 16) * 0.0722f;

    static void CheckView(ViewData[] a, ViewData[] b, bool requireDarker)
    {
        int darker = 0, comparable = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].pos.w <= 0 || b[i].pos.w <= 0) continue;
            if ((a[i].color1 & 65535) != (b[i].color1 & 65535) || a[i].pos != b[i].pos || a[i].axis1 != b[i].axis1 || a[i].axis2 != b[i].axis2)
                throw new InvalidOperationException("Lighting changed opacity or geometry at splat " + i);
            if (Brightness(a[i]) > 0.03f) { comparable++; if (Brightness(b[i]) < Brightness(a[i]) * 0.85f) darker++; }
        }
        Require(comparable > 100, "GPU comparison contains visible splats");
        if (requireDarker) Require(darker > comparable * 0.95f, "Overcast darkens the Gaussian colors");
        Debug.Log($"[SceneLightingSmokeTests] GPU samples: {comparable}, darker: {darker}");
        Require(true, "Spatial lighting preserves Gaussian opacity, positions and projected ellipses");
    }

    static void CheckIdenticalColors(ViewData[] a, ViewData[] b, string message)
    {
        Require(a.Zip(b, (x, y) => x.color0 == y.color0 && x.color1 == y.color1).All(same => same), message);
    }

    static void CheckBrighter(Color32[] a, Color32[] b, string message, int minimum = 1000)
    {
        int brighter = a.Zip(b, (x, y) => (y.r + y.g + y.b) - (x.r + x.g + x.b)).Count(difference => difference > 12);
        Debug.Log($"[SceneLightingSmokeTests] {message}: {brighter} brighter pixels");
        Require(brighter > minimum, message);
    }

    static Color32[] Capture(Camera camera, string name)
    {
        RenderTexture previous = camera.targetTexture;
        var target = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.ARGB32);
        try { camera.targetTexture = target; camera.Render(); return SaveTexture(target, name); }
        finally { camera.targetTexture = previous; RenderTexture.ReleaseTemporary(target); }
    }

    static Color32[] SaveTexture(RenderTexture target, string name)
    {
        Require(target != null, "Capture target exists: " + name);
        RenderTexture active = RenderTexture.active;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            return image.GetPixels32();
        }
        finally { RenderTexture.active = active; Object.Destroy(image); }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[SceneLightingSmokeTests] FAIL: " + message);
        Debug.Log("[SceneLightingSmokeTests] PASS: " + message);
    }

    static void Finish(Exception error)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        if (error != null) Debug.LogException(error);
        else Debug.Log("[SceneLightingSmokeTests] ALL CHECKS PASSED. Captures: " + output);
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
#endif
