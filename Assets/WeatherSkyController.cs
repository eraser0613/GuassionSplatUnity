using UnityEngine;

/// <summary>Camera-local procedural sky shared by the viewer, vehicle and ground reflections.</summary>
[DisallowMultipleComponent, DefaultExecutionOrder(-100)]
public sealed class WeatherSkyController : MonoBehaviour
{
    public LightweightWeatherController weather;
    public Shader skyShader;
    [Min(0f)] public float transitionSeconds = 2f;
    [Range(0f, 1f)] public float rainOvercast = 1f;
    [Range(0f, 1f)] public float snowOvercast = 0.78f;
    [Range(0f, 0.03f)] public float cloudSpeed = 0.006f;

    public float Overcast { get; private set; }
    public float SnowLight => Mathf.Lerp(1f, 0.45f, Overcast);

    sealed class CameraBinding
    {
        public Camera camera;
        public Skybox skybox;
        public Material originalMaterial;
        public CameraClearFlags originalClearFlags;
        public bool originalEnabled, addedSkybox;
    }

    Material material;
    CameraBinding mainBinding, vehicleBinding;
    double lastUpdate;
    float cloudTime;

    void OnEnable()
    {
        lastUpdate = Time.realtimeSinceStartupAsDouble;
        Camera.onPreCull += BeforeCameraCull;
        RefreshSky();
    }

    void Update() => RefreshSky();

    public void RefreshSky()
    {
        if (!isActiveAndEnabled) return;
        if (weather == null) weather = GetComponent<LightweightWeatherController>();
        if (material == null && skyShader != null && skyShader.isSupported)
            material = new Material(skyShader)
            {
                name = "Weather Sky (Runtime)", hideFlags = HideFlags.HideAndDontSave
            };
        if (material == null) return;

        double now = Time.realtimeSinceStartupAsDouble;
        float elapsed = Mathf.Max(0f, (float)(now - lastUpdate));
        lastUpdate = now;
        float target = 0f;
        if (weather != null && weather.isActiveAndEnabled)
        {
            if (weather.Mode == LightweightWeatherController.WeatherMode.Rain)
                target = rainOvercast * weather.Intensity;
            else if (weather.Mode == LightweightWeatherController.WeatherMode.Snow)
                target = snowOvercast * weather.Intensity;
        }
        Overcast = transitionSeconds <= 0f ? target
            : Mathf.MoveTowards(Overcast, target, elapsed / transitionSeconds);
        cloudTime += elapsed * cloudSpeed;
        ApplyToMaterial(material);

        Camera main = weather != null && weather.viewerUI != null && weather.viewerUI.mainCamera != null
            ? weather.viewerUI.mainCamera : Camera.main;
        Camera vehicle = weather != null && weather.vehicleUI != null && weather.vehicleUI.isActiveAndEnabled &&
            weather.vehicleUI.feedVisible ? weather.vehicleUI.onboardCamera : null;
        Bind(ref mainBinding, main);
        Bind(ref vehicleBinding, vehicle != main ? vehicle : null);
    }

    void BeforeCameraCull(Camera camera)
    {
        // Also covers explicit Camera.Render calls used by the feed and screenshots.
        RefreshSky();
    }

    public void ApplyToMaterial(Material target)
    {
        bool active = isActiveAndEnabled && material != null;
        GroundNavigationSurface ground = weather != null ? weather.navigationSurface : null;
        target.SetFloat("_WeatherSkyEnabled", active ? 1f : 0f);
        target.SetFloat("_WeatherSkyOvercast", active ? Overcast : 0f);
        target.SetFloat("_WeatherSnowLight", active ? SnowLight : 1f);
        target.SetFloat("_WeatherCloudTime", cloudTime);
        target.SetVector("_WeatherSkyUp", ground != null ? ground.Normal : Vector3.up);
        target.SetVector("_WeatherSkyRight", ground != null ? ground.Right : Vector3.right);
        target.SetVector("_WeatherSkyForward", ground != null ? ground.Forward : Vector3.forward);
    }

    void Bind(ref CameraBinding binding, Camera camera)
    {
        if (binding != null && binding.camera == camera && binding.skybox != null) return;
        Restore(ref binding);
        if (camera == null) return;
        Skybox skybox = camera.GetComponent<Skybox>();
        bool added = skybox == null;
        if (added)
        {
            skybox = camera.gameObject.AddComponent<Skybox>();
            skybox.hideFlags = HideFlags.HideAndDontSave;
        }
        binding = new CameraBinding
        {
            camera = camera, skybox = skybox, addedSkybox = added,
            originalMaterial = skybox.material, originalEnabled = skybox.enabled,
            originalClearFlags = camera.clearFlags
        };
        skybox.material = material;
        skybox.enabled = true;
        camera.clearFlags = CameraClearFlags.Skybox;
    }

    void Restore(ref CameraBinding binding)
    {
        if (binding == null) return;
        if (binding.camera != null && binding.camera.clearFlags == CameraClearFlags.Skybox)
            binding.camera.clearFlags = binding.originalClearFlags;
        if (binding.skybox != null)
        {
            binding.skybox.material = binding.originalMaterial;
            binding.skybox.enabled = binding.originalEnabled;
            if (binding.addedSkybox)
            {
                binding.skybox.enabled = false;
                DestroyOwned(binding.skybox);
            }
        }
        binding = null;
    }

    void OnDisable()
    {
        Camera.onPreCull -= BeforeCameraCull;
        Restore(ref mainBinding);
        Restore(ref vehicleBinding);
        DestroyOwned(material);
        material = null;
        Overcast = 0f;
    }

    static void DestroyOwned(Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
    }
}
