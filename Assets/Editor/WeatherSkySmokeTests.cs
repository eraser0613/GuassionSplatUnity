#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class WeatherSkySmokeTests
{
    const string Key = "WeatherSkySmokeTests.Running";
    static int stage, nextFrame;
    static double deadline, nextTime;
    static WeatherSkyController sky;
    static LightweightWeatherController weather;
    static GroundWeatherController ground;
    static Camera main, vehicle;
    static Material originalSky;
    static Color32[] clearPixels;
    static float clearBrightness;
    static string output;

    static WeatherSkySmokeTests()
    {
        if (!SessionState.GetBool(Key, false)) return;
        deadline = EditorApplication.timeSinceStartup + 240;
        EditorApplication.update += Tick;
    }

    [MenuItem("3DGS/Weather/Run Sky Checks")]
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
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new TimeoutException("Sky checks timed out.")); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < Math.Max(8, nextFrame) ||
            EditorApplication.timeSinceStartup < nextTime) return;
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
                sky = Object.FindObjectOfType<WeatherSkyController>();
                Require(sky != null && sky.skyShader != null && sky.skyShader.isSupported, "Sky is wired and supported");
                weather = sky.weather;
                ground = weather.groundWeather;
                main = weather.viewerUI.mainCamera;
                vehicle = weather.vehicleUI.onboardCamera;
                originalSky = RenderSettings.skybox;
                output = Path.Combine(Path.GetTempPath(), "GaussianWeatherSky");
                Directory.CreateDirectory(output);
                sky.cloudSpeed = 0;
                sky.transitionSeconds = 0;
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Capture(main, "clear-main");
                Capture(vehicle, "clear-vehicle");
                clearPixels = CaptureSky(main, "clear-sky");
                clearBrightness = Brightness(clearPixels);
                Require(clearBrightness > 60, "Empty 3DGS pixels show a bright sky instead of black");
                Require(main.clearFlags == CameraClearFlags.Skybox && vehicle.clearFlags == CameraClearFlags.Skybox,
                    "Both views render sky");
                Require(main.GetComponent<Skybox>().material == vehicle.GetComponent<Skybox>().material, "Views share sky state");
                weather.SetIntensity(1f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                sky.transitionSeconds = 2;
                Capture(main, "transition-start");
                Require(sky.Overcast < 0.5f, "Rain does not snap immediately to a dark sky");
                nextTime = EditorApplication.timeSinceStartup + 2.2;
                break;
            case 1:
                Capture(main, "rain-main");
                Capture(vehicle, "rain-vehicle");
                float rainBrightness = Brightness(CaptureSky(main, "rain-sky"));
                Require(sky.Overcast > 0.99f, "Transition reaches full rain overcast");
                Require(rainBrightness < clearBrightness * 0.7f, "Rain visibly darkens rendered sky");
                sky.transitionSeconds = 0;
                weather.SetIntensity(0.3f);
                float lightRain = Brightness(CaptureSky(main, "light-rain-sky"));
                Require(lightRain > rainBrightness + 15 && lightRain < clearBrightness, "Rain intensity controls sky brightness");
                weather.SetIntensity(1);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Snow);
                Capture(main, "snow-main");
                Capture(vehicle, "snow-vehicle");
                float snowBrightness = Brightness(CaptureSky(main, "snow-sky"));
                Require(snowBrightness < clearBrightness * 0.85f, "Snow also darkens rendered sky");
                Require(sky.SnowLight < 0.65f, "Snow surface receives reduced overcast illumination");
                ground.snowCoverage = 1;
                sky.snowOvercast = 0;
                Color32[] brightSnow = Capture(vehicle, "snow-sunny-light");
                sky.snowOvercast = 0.78f;
                Color32[] darkSnow = Capture(vehicle, "snow-overcast-light");
                ground.debugView = 1;
                Color32[] mask = Capture(vehicle, "snow-mask");
                ground.debugView = 0;
                double brightSum = 0, darkSum = 0;
                int count = 0;
                for (int i = 0; i < mask.Length; i++)
                    if (mask[i].r > 240 && mask[i].g > 240 && mask[i].b > 240)
                    { brightSum += Luminance(brightSnow[i]); darkSum += Luminance(darkSnow[i]); count++; }
                Require(count > 1000 && darkSum < brightSum * 0.9, "Actual snow pixels darken under overcast light");
                Debug.Log($"[WeatherSkySmokeTests] Clear/rain/light-rain/snow sky brightness: {clearBrightness:F1}/{rainBrightness:F1}/{lightRain:F1}/{snowBrightness:F1}; snow surface {brightSum / count:F1} -> {darkSum / count:F1}");
                ground.snowCoverage = 0.78f;
                weather.SetIntensity(0);
                Color32[] zeroSky = CaptureSky(main, "zero-intensity-sky");
                Require(MeanError(clearPixels, zeroSky) < 0.1f, "Zero precipitation restores clear sky");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Require(MeanError(clearPixels, CaptureSky(main, "off-sky")) < 0.1f, "Off restores clear sky");
                var auxiliaryObject = new GameObject("Sky Check Auxiliary Camera");
                var auxiliary = auxiliaryObject.AddComponent<Camera>();
                auxiliary.enabled = false;
                auxiliary.clearFlags = CameraClearFlags.SolidColor;
                Capture(auxiliary, "auxiliary");
                Require(auxiliary.GetComponent<Skybox>() == null && auxiliary.clearFlags == CameraClearFlags.SolidColor,
                    "Auxiliary cameras retain their own background");
                Object.Destroy(auxiliaryObject);
                sky.enabled = false;
                Require(vehicle.clearFlags == CameraClearFlags.SolidColor, "Disable restores vehicle clear flags");
                Require(RenderSettings.skybox == originalSky, "Global scene sky is preserved");
                break;
            case 2:
                Require(!Resources.FindObjectsOfTypeAll<Material>().Any(m => m.name == "Weather Sky (Runtime)"),
                    "Disable releases the runtime sky material");
                Require(main.GetComponent<Skybox>() == null && vehicle.GetComponent<Skybox>() == null,
                    "Disable removes owned skybox components");
                sky.enabled = true;
                weather.SetIntensity(1);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                Capture(vehicle, "rain-reenabled-vehicle");
                Require(vehicle.GetComponent<Skybox>() != null && sky.Overcast > 0.99f, "Re-enable rebuilds sky state");
                weather.vehicleUI.feedVisible = false;
                Capture(main, "hidden-feed-main");
                Require(vehicle.clearFlags == CameraClearFlags.SolidColor, "Hidden feed restores camera state");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                break;
            case 3:
                weather.vehicleUI.feedVisible = true;
                Capture(vehicle, "reshown-feed");
                Require(vehicle.clearFlags == CameraClearFlags.Skybox, "Shown feed gets its sky back");
                Require(!ShaderUtil.ShaderHasError(sky.skyShader) && !ShaderUtil.ShaderHasError(ground.surfaceShader),
                    "Sky and ground shaders compile");
                Finish(null);
                break;
        }
    }

    static Color32[] CaptureSky(Camera camera, string name)
    {
        Quaternion previous = camera.transform.rotation;
        try
        {
            camera.transform.rotation = Quaternion.LookRotation(weather.navigationSurface.Normal, weather.navigationSurface.Forward);
            return Capture(camera, name);
        }
        finally { camera.transform.rotation = previous; }
    }

    static Color32[] Capture(Camera camera, string name)
    {
        RenderTexture previous = camera.targetTexture, active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.ARGB32);
        var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            return image.GetPixels32();
        }
        finally
        {
            camera.targetTexture = previous;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
        }
    }

    static float Luminance(Color32 c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
    static float Brightness(Color32[] pixels) => pixels.Average(Luminance);
    static float MeanError(Color32[] a, Color32[] b) => a.Zip(b,
        (x, y) => (Math.Abs(x.r - y.r) + Math.Abs(x.g - y.g) + Math.Abs(x.b - y.b)) / 3f).Average();

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[WeatherSkySmokeTests] FAIL: " + message);
        Debug.Log("[WeatherSkySmokeTests] PASS: " + message);
    }

    static void Finish(Exception exception)
    {
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        if (exception != null) Debug.LogException(exception);
        else Debug.Log("[WeatherSkySmokeTests] ALL CHECKS PASSED. Captures: " + output);
        if (Application.isBatchMode) EditorApplication.Exit(exception == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
#endif
