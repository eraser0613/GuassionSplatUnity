#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class WeatherSmokeTests
{
    const string RunningKey = "WeatherSmokeTests.Running";
    static int stage;
    static int nextFrame;
    static double deadline;
    static LightweightWeatherController weather;
    static Camera mainCamera;
    static Camera vehicleCamera;
    static VehicleNavigationUI vehicleUI;
    static int mainMask;
    static int vehicleMask;
    static int weatherMask;
    static Vector3 mainPosition;
    static Quaternion mainRotation;
    static Vector3 gravity;
    static string outputDirectory;

    static WeatherSmokeTests()
    {
        if (SessionState.GetBool(RunningKey, false))
        {
            deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += Tick;
        }
    }

    [MenuItem("3DGS/Weather/Run Smoke Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before running weather checks.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        EditorSceneManager.OpenScene("Assets/GSTestScene.unity");
        SessionState.SetBool(RunningKey, true);
        stage = 0;
        nextFrame = 0;
        deadline = EditorApplication.timeSinceStartup + 180;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(RunningKey, false))
        {
            EditorApplication.update -= Tick;
            return;
        }
        if (EditorApplication.timeSinceStartup > deadline)
        {
            Finish(new TimeoutException("Weather smoke checks timed out."));
            return;
        }
        if (!EditorApplication.isPlaying || Time.frameCount < Math.Max(5, nextFrame))
            return;

        try
        {
            RunStage();
            stage++;
            nextFrame = Time.frameCount + 3;
        }
        catch (Exception exception)
        {
            Finish(exception);
        }
    }

    static void RunStage()
    {
        switch (stage)
        {
            case 0:
                weather = Object.FindObjectOfType<LightweightWeatherController>();
                Require(weather != null, "Scene has a weather controller");
                // These checks isolate precipitation; sky transitions have their own GPU checks.
                var sky = weather.GetComponent<WeatherSkyController>();
                if (sky != null) sky.enabled = false;
                Require(weather.Mode == LightweightWeatherController.WeatherMode.Off, "Default weather is Off");
                Require(weather.UsingOpenSourceWeather, "Scene defaults to the open source backend");
                Require(weather.snowTexture != null, "Open source snow texture is wired");
                Require(!ShaderUtil.ShaderHasError(weather.openSourceWeatherShader), "Open source shader compiles");
                weather.useOpenSourceWeather = false;
                Require(weather.particleShader != null && weather.particleShader.isSupported, "Weather shader is supported");
                Require(!ShaderUtil.ShaderHasError(weather.particleShader), "Weather shader compiles");
                mainCamera = weather.viewerUI.mainCamera;
                vehicleUI = weather.vehicleUI;
                vehicleCamera = vehicleUI.onboardCamera;
                Require(mainCamera != null && vehicleCamera != null && mainCamera != vehicleCamera, "Two cameras are wired");
                mainPosition = mainCamera.transform.position;
                mainRotation = mainCamera.transform.rotation;
                gravity = Physics.gravity;
                weatherMask = (1 << LayerMask.NameToLayer("WeatherMain")) | (1 << LayerMask.NameToLayer("WeatherVehicle"));
                weather.enabled = false;
                mainMask = mainCamera.cullingMask;
                vehicleMask = vehicleCamera.cullingMask;
                break;
            case 1:
                weather.enabled = true;
                outputDirectory = Path.Combine(Path.GetTempPath(), "GaussianWeatherSmoke");
                Directory.CreateDirectory(outputDirectory);
                Capture(mainCamera, "off-main");
                Require(ParticleCount() == 0, "Off has no particles");
                weather.SetIntensity(1f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                Capture(mainCamera, "rain-main");
                Capture(vehicleCamera, "rain-vehicle");
                CheckActiveWeather(true);
                break;
            case 2:
                CheckActiveWeather(true);
                mainCamera.transform.rotation = Quaternion.Euler(30f, 80f, 15f);
                Render(mainCamera);
                CheckDirection();
                mainCamera.transform.position += new Vector3(300f, 200f, -400f);
                Render(mainCamera);
                CheckNearbyParticles();
                mainCamera.transform.SetPositionAndRotation(vehicleCamera.transform.position, vehicleCamera.transform.rotation);
                Render(mainCamera);
                Render(vehicleCamera);
                CheckMasks();
                mainCamera.transform.SetPositionAndRotation(mainPosition, mainRotation);
                weather.SetIntensity(0f);
                Render(mainCamera);
                Render(vehicleCamera);
                Require(ParticleCount() == 0, "Zero intensity clears particles immediately");
                weather.SetIntensity(0.5f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Snow);
                Capture(mainCamera, "snow-main");
                Capture(vehicleCamera, "snow-vehicle");
                CheckActiveWeather(false);
                vehicleUI.feedVisible = false;
                break;
            case 3:
                Render(mainCamera);
                Require(Systems("WeatherVehicle").All(system => system.particleCount == 0), "Hidden feed has no particles");
                Require(Systems("WeatherMain").Sum(system => system.particleCount) > 0, "Main weather survives hidden feed");
                vehicleUI.feedVisible = true;
                Render(vehicleCamera);
                Require(Systems("WeatherVehicle").Sum(system => system.particleCount) > 0, "Shown feed refills particles");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Require(ParticleCount() == 0, "Off clears both views immediately");
                Capture(mainCamera, "off-after-main");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                Render(mainCamera);
                Render(vehicleCamera);
                // Preserve a concurrent non-weather camera mask edit during teardown.
                mainCamera.cullingMask ^= 1 << 7;
                mainMask ^= 1 << 7;
                weather.enabled = false;
                Require(mainCamera.cullingMask == mainMask && vehicleCamera.cullingMask == vehicleMask, "Disable restores only owned camera mask bits");
                break;
            case 4:
                Require(Systems("WeatherMain").Length == 0 && Systems("WeatherVehicle").Length == 0, "Disable destroys owned particle systems");
                weather.enabled = true;
                Render(mainCamera);
                Render(vehicleCamera);
                CheckActiveWeather(true);
                var auxiliaryObject = new GameObject("Weather Smoke Auxiliary Camera");
                Camera auxiliary = auxiliaryObject.AddComponent<Camera>();
                auxiliary.enabled = false;
                auxiliary.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
                Render(auxiliary);
                Require(Systems("WeatherMain").Concat(Systems("WeatherVehicle"))
                    .All(system => !system.GetComponent<ParticleSystemRenderer>().enabled), "Auxiliary cameras do not render weather");
                Object.Destroy(auxiliaryObject);
                Render(mainCamera);
                typeof(GSViewerUI).GetMethod("SaveCameraImage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(weather.viewerUI, new object[] { Path.Combine(outputDirectory, "existing-capture-rain.png") });
                Require(File.Exists(Path.Combine(outputDirectory, "existing-capture-rain.png")), "Existing viewer capture works with weather");
                Require(Systems("WeatherMain").Length == 1 && Systems("WeatherVehicle").Length == 1, "Re-enable creates exactly one system per camera");
                Require(Physics.gravity == gravity, "Weather preserves global gravity");
                ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "viewer-ui.png"));
                break;
            case 5:
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                weather.useOpenSourceWeather = true;
                Require(weather.UsingOpenSourceWeather, "Switch to open source weather");
                weather.SetIntensity(1f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Rain);
                Capture(mainCamera, "opensource-rain-main");
                Capture(vehicleCamera, "opensource-rain-vehicle");
                CheckOpenSourceWeather(true);
                break;
            case 6:
                Capture(mainCamera, "opensource-rain-motion-main");
                mainCamera.transform.rotation = Quaternion.Euler(30f, 80f, 15f);
                Render(mainCamera);
                Require(Vector3.Dot(GpuSystems("WeatherMain").Single().SceneDown,
                    weather.navigationSurface.Normal) < -0.99f, "GPU rain keeps scene-down after camera rotation");
                mainCamera.transform.position += new Vector3(300f, 200f, -400f);
                Capture(mainCamera, "opensource-rain-teleport");
                Require(Vector3.Distance(GpuSystems("WeatherMain").Single().transform.position,
                    mainCamera.transform.position) < 0.01f, "GPU bounds follow camera teleport");
                mainCamera.transform.SetPositionAndRotation(vehicleCamera.transform.position, vehicleCamera.transform.rotation);
                Render(mainCamera);
                Render(vehicleCamera);
                CheckMasks();
                mainCamera.transform.SetPositionAndRotation(mainPosition, mainRotation);
                weather.SetIntensity(0f);
                Require(GpuCount() == 0, "GPU zero intensity clears both views immediately");
                weather.SetIntensity(0.5f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Snow);
                Capture(mainCamera, "opensource-snow-main");
                Capture(vehicleCamera, "opensource-snow-vehicle");
                CheckOpenSourceWeather(false);
                vehicleUI.feedVisible = false;
                break;
            case 7:
                Render(mainCamera);
                Require(GpuSystems("WeatherVehicle").All(volume => volume.VisibleCount == 0), "GPU hidden feed suspends weather");
                Require(GpuSystems("WeatherMain").Single().VisibleCount > 0, "GPU main weather survives hidden feed");
                vehicleUI.feedVisible = true;
                Render(vehicleCamera);
                Require(GpuSystems("WeatherVehicle").Single().VisibleCount > 0, "GPU shown feed resumes weather");
                Capture(mainCamera, "opensource-snow-motion-main");
                typeof(GSViewerUI).GetMethod("SaveCameraImage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(weather.viewerUI, new object[] { Path.Combine(outputDirectory, "existing-capture-opensource-snow.png") });
                Require(File.Exists(Path.Combine(outputDirectory, "existing-capture-opensource-snow.png")), "Existing capture works with open source snow");
                var gpuAuxiliaryObject = new GameObject("Open Source Weather Auxiliary Camera");
                Camera gpuAuxiliary = gpuAuxiliaryObject.AddComponent<Camera>();
                gpuAuxiliary.enabled = false;
                Render(gpuAuxiliary);
                Require(GpuSystems("WeatherMain").Concat(GpuSystems("WeatherVehicle"))
                    .All(volume => !volume.Renderer.enabled), "GPU weather excluded from auxiliary cameras");
                Object.Destroy(gpuAuxiliaryObject);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Require(GpuCount() == 0 && ParticleCount() == 0, "Off clears both backends");
                Capture(mainCamera, "opensource-off-main");
                CheckCleanImage();
                weather.enabled = false;
                Require(mainCamera.cullingMask == mainMask && vehicleCamera.cullingMask == vehicleMask, "GPU disable restores owned mask bits");
                break;
            case 8:
                Require(GpuSystems("WeatherMain").Length == 0 && GpuSystems("WeatherVehicle").Length == 0,
                    "GPU disable destroys owned renderers");
                Require(!Resources.FindObjectsOfTypeAll<Mesh>().Any(mesh => mesh.name == "Open Source Weather Billboards (Runtime)"),
                    "GPU disable releases meshes");
                weather.enabled = true;
                weather.SetIntensity(1f);
                weather.SetWeather(LightweightWeatherController.WeatherMode.Snow);
                CheckOpenSourceWeather(false);
                Capture(mainCamera, "opensource-snow-heavy-main");
                Require(!ShaderUtil.ShaderHasError(weather.openSourceWeatherShader), "Open source shader remains error-free after GPU rendering");
                Require(Physics.gravity == gravity, "Open source weather preserves global gravity");
                weather.SetWeather(LightweightWeatherController.WeatherMode.Off);
                Finish(null);
                break;
        }
    }

    static ParticleSystem[] Systems(string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        return Resources.FindObjectsOfTypeAll<ParticleSystem>()
            .Where(system => system.gameObject.scene.IsValid() && system.gameObject.activeInHierarchy && system.gameObject.layer == layer)
            .ToArray();
    }

    static int ParticleCount() => Systems("WeatherMain").Concat(Systems("WeatherVehicle")).Sum(system => system.particleCount);

    static OpenSourceWeatherVolume[] GpuSystems(string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        return Resources.FindObjectsOfTypeAll<OpenSourceWeatherVolume>()
            .Where(volume => volume.gameObject.scene.IsValid() && volume.gameObject.activeInHierarchy && volume.gameObject.layer == layer)
            .ToArray();
    }

    static int GpuCount() => GpuSystems("WeatherMain").Concat(GpuSystems("WeatherVehicle")).Sum(volume => volume.VisibleCount);

    static void CheckOpenSourceWeather(bool rain)
    {
        foreach (string layer in new[] { "WeatherMain", "WeatherVehicle" })
        {
            Camera camera = layer == "WeatherMain" ? mainCamera : vehicleCamera;
            Render(camera);
            OpenSourceWeatherVolume[] volumes = GpuSystems(layer);
            Require(volumes.Length == 1, layer + " has exactly one GPU weather volume");
            OpenSourceWeatherVolume volume = volumes.Single();
            int budget = rain ? OpenSourceWeatherVolume.RainBudget : OpenSourceWeatherVolume.SnowBudget;
            Require(volume.Renderer.enabled && volume.Renderer.isVisible, layer + " GPU mesh is visible to its camera");
            Require(volume.VisibleCount == Mathf.RoundToInt(budget * weather.Intensity), layer + " GPU count matches intensity");
            Mesh mesh = volume.GetComponent<MeshFilter>().sharedMesh;
            Require(mesh.GetIndexCount(0) == volume.VisibleCount * 6, layer + " draws only the requested GPU quads");
            Require(mesh.bounds.size.magnitude < 100f, layer + " GPU bounds are finite");
            Require(Vector3.Dot(volume.SceneDown, weather.navigationSurface.Normal) < -0.99f, layer + " GPU motion follows scene-down");
            var properties = new MaterialPropertyBlock();
            volume.Renderer.GetPropertyBlock(properties);
            Require(properties.GetFloat("_Snow") == (rain ? 0f : 1f), layer + " GPU weather mode reaches shader");
            Require(properties.GetTexture("_SnowTex") == weather.snowTexture, layer + " uses the open source snow texture");
            Require(GpuSystems(layer == "WeatherMain" ? "WeatherVehicle" : "WeatherMain")
                .All(other => !other.Renderer.enabled), layer + " excludes the other GPU volume");
        }
        Require(ParticleCount() == 0, "GPU mode does not double-render the legacy particles");
        CheckMasks();
    }

    static void CheckCleanImage()
    {
        var before = new Texture2D(2, 2);
        var after = new Texture2D(2, 2);
        try
        {
            before.LoadImage(File.ReadAllBytes(Path.Combine(outputDirectory, "off-main.png")));
            after.LoadImage(File.ReadAllBytes(Path.Combine(outputDirectory, "opensource-off-main.png")));
            Require(before.width == after.width && before.height == after.height, "Off image dimensions match baseline");
            Color32[] a = before.GetPixels32();
            Color32[] b = after.GetPixels32();
            long error = 0;
            int changedPixels = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int pixelError = Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
                error += pixelError;
                if (pixelError > 3)
                    changedPixels++;
            }
            // Camera transform round-tripping / Gaussian sorting can change a few
            // edge pixels. Compare decoded pixels, allowing this subpixel noise.
            double meanError = (double)error / (a.Length * 3);
            Debug.Log($"[WeatherSmokeTests] Clean image mean RGB error: {meanError:F6}/255; changed pixels: {changedPixels}/{a.Length}");
            Require(meanError < 0.01 && changedPixels < a.Length * 0.001,
                "Off restores the clean image within subpixel rendering tolerance");
            Require(GpuSystems("WeatherMain").Concat(GpuSystems("WeatherVehicle"))
                .All(volume => !volume.Renderer.enabled), "Off disables every GPU weather renderer");
        }
        finally
        {
            Object.Destroy(before);
            Object.Destroy(after);
        }
    }

    static void CheckActiveWeather(bool rain)
    {
        foreach (string layer in new[] { "WeatherMain", "WeatherVehicle" })
        {
            ParticleSystem[] systems = Systems(layer);
            Require(systems.Length == 1, layer + " has one particle system");
            ParticleSystem system = systems[0];
            Require(system.particleCount > 0 && system.particleCount <= system.main.maxParticles, layer + " respects its particle budget");
            Require(system.particleCount == Mathf.RoundToInt(system.main.maxParticles * weather.Intensity), layer + " live count matches intensity");
            Require(system.main.simulationSpace == ParticleSystemSimulationSpace.World, layer + " simulates in world space");
            Require(!system.collision.enabled && !system.trigger.enabled, layer + " has no collision or triggers");
            ParticleSystemRenderMode mode = system.GetComponent<ParticleSystemRenderer>().renderMode;
            Require(mode == (rain ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard), layer + " has the expected renderer");
        }
        CheckMasks();
        CheckDirection();
    }

    static void CheckMasks()
    {
        int mainBit = 1 << LayerMask.NameToLayer("WeatherMain");
        int vehicleBit = 1 << LayerMask.NameToLayer("WeatherVehicle");
        Require((mainCamera.cullingMask & weatherMask) == mainBit, "Main view renders only main weather");
        Require((vehicleCamera.cullingMask & weatherMask) == vehicleBit, "Vehicle view renders only vehicle weather");
        Require((mainCamera.cullingMask & ~weatherMask) == (mainMask & ~weatherMask), "Main ordinary layers unchanged");
        Require((vehicleCamera.cullingMask & ~weatherMask) == (vehicleMask & ~weatherMask), "Vehicle ordinary layers unchanged");
    }

    static void CheckDirection()
    {
        Vector3 up = weather.navigationSurface != null ? weather.navigationSurface.Normal : Vector3.up;
        foreach (ParticleSystem system in Systems("WeatherMain").Concat(Systems("WeatherVehicle")))
        {
            var particles = new ParticleSystem.Particle[system.main.maxParticles];
            int count = system.GetParticles(particles);
            Require(count > 0, "Direction check has live particles");
            Require(particles.Take(count).All(particle => Vector3.Dot(particle.velocity, up) < 0f), "Base velocity follows scene down, not camera rotation");
        }
    }

    static void CheckNearbyParticles()
    {
        ParticleSystem system = Systems("WeatherMain").Single();
        var particles = new ParticleSystem.Particle[system.main.maxParticles];
        int count = system.GetParticles(particles);
        Require(count > 0 && particles.Take(count).All(particle => Vector3.Distance(particle.position, mainCamera.transform.position) < 80f), "Teleport repopulates the local volume");
    }

    static void Render(Camera camera) => Capture(camera, null);

    static void Capture(Camera camera, string name)
    {
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        var target = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.ARGB32);
        Texture2D image = null;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            if (name == null)
                return;
            RenderTexture.active = target;
            image = new Texture2D(960, 540, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(outputDirectory, name + ".png"), image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            if (image != null)
                Object.Destroy(image);
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException("[WeatherSmokeTests] FAIL: " + message);
        Debug.Log("[WeatherSmokeTests] PASS: " + message);
    }

    static void Finish(Exception exception)
    {
        SessionState.SetBool(RunningKey, false);
        EditorApplication.update -= Tick;
        if (exception != null)
            Debug.LogException(exception);
        else
            Debug.Log("[WeatherSmokeTests] ALL CHECKS PASSED. Captures: " + outputDirectory);
        if (Application.isBatchMode)
            EditorApplication.Exit(exception == null ? 0 : 1);
        else
            EditorApplication.ExitPlaymode();
    }
}
#endif
