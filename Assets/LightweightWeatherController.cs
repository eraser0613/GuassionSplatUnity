using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class LightweightWeatherController : MonoBehaviour
{
    public enum WeatherMode
    {
        Off,
        Rain,
        Snow
    }

    public GSViewerUI viewerUI;
    public VehicleNavigationUI vehicleUI;
    public GroundNavigationSurface navigationSurface;
    public Shader particleShader;
    [Header("Open source weather (falls back to particles if unavailable)")]
    public bool useOpenSourceWeather = true;
    public Shader openSourceWeatherShader;
    public Texture2D snowTexture;
    public GroundWeatherController groundWeather;

    public WeatherMode Mode => mode;
    public float Intensity => intensity;
    public bool UsingOpenSourceWeather => useOpenSourceWeather && openSourceMaterial != null;

    const string MainLayerName = "WeatherMain";
    const string VehicleLayerName = "WeatherVehicle";
    const int MaxRainParticles = 2200;
    const int MaxSnowParticles = 1400;
    const float ParticleLifetime = 60f;
    const float JumpDistance = 14f;
    static readonly Vector3 VolumeSize = new Vector3(30f, 20f, 30f);

    [SerializeField] WeatherMode mode = WeatherMode.Off;
    [SerializeField, Range(0f, 1f)] float intensity = 0.5f;

    sealed class CameraBinding
    {
        public Camera camera;
        public int originalWeatherBits;
    }

    sealed class WeatherVolume
    {
        public GameObject gameObject;
        public ParticleSystem system;
        public ParticleSystemRenderer renderer;
        public ParticleSystem.Particle[] particles;
        public WeatherMode configuredMode = WeatherMode.Off;
        public Vector3 lastCenter;
        public bool seeded;
        public uint randomState;
        public OpenSourceWeatherVolume openSourceVolume;
    }

    Material runtimeMaterial;
    Material openSourceMaterial;
    WeatherVolume mainVolume;
    WeatherVolume vehicleVolume;
    CameraBinding mainBinding;
    CameraBinding vehicleBinding;
    int mainLayer;
    int vehicleLayer;
    int weatherMask;
    bool initialized;
    bool reportedSetupError;

    void OnEnable()
    {
        Camera.onPreCull -= OnCameraPreCull;
        Camera.onPreCull += OnCameraPreCull;
        TryInitialize();
    }

    void Update()
    {
        RefreshVolumes();
    }

    void RefreshVolumes()
    {
        if (!TryInitialize())
            return;

        ResolveReferences();
        SynchronizeCameras();
        MaintainVolume(mainVolume, mainBinding != null ? mainBinding.camera : null, IsWeatherActive());

        bool vehicleActive = IsWeatherActive() && vehicleUI != null &&
            vehicleUI.isActiveAndEnabled && vehicleUI.feedVisible;
        MaintainVolume(vehicleVolume, vehicleBinding != null ? vehicleBinding.camera : null, vehicleActive);
    }

    public void SetWeather(WeatherMode newMode)
    {
        if ((int)newMode < (int)WeatherMode.Off || (int)newMode > (int)WeatherMode.Snow)
            newMode = WeatherMode.Off;
        if (mode == newMode)
        {
            if (mode == WeatherMode.Off)
            {
                ClearVolume(mainVolume);
                ClearVolume(vehicleVolume);
            }
            return;
        }

        mode = newMode;
        ClearVolume(mainVolume);
        ClearVolume(vehicleVolume);
        if (isActiveAndEnabled)
            RefreshVolumes();
    }

    public void SetIntensity(float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Approximately(intensity, value))
        {
            if (value <= 0f)
            {
                ClearVolume(mainVolume);
                ClearVolume(vehicleVolume);
            }
            return;
        }

        intensity = value;
        if (intensity <= 0f)
        {
            ClearVolume(mainVolume);
            ClearVolume(vehicleVolume);
        }
        else if (isActiveAndEnabled)
            RefreshVolumes();
    }

    void OnValidate()
    {
        intensity = Mathf.Clamp01(intensity);
        if ((int)mode < (int)WeatherMode.Off || (int)mode > (int)WeatherMode.Snow)
            mode = WeatherMode.Off;
    }

    bool TryInitialize()
    {
        if (initialized)
            return true;

        int resolvedMainLayer = LayerMask.NameToLayer(MainLayerName);
        int resolvedVehicleLayer = LayerMask.NameToLayer(VehicleLayerName);
        if (particleShader == null || resolvedMainLayer < 0 || resolvedVehicleLayer < 0)
        {
            if (!reportedSetupError)
            {
                string problem = particleShader == null
                    ? "assign WeatherParticle.shader to Particle Shader"
                    : string.Empty;
                if (resolvedMainLayer < 0 || resolvedVehicleLayer < 0)
                {
                    if (problem.Length > 0)
                        problem += " and ";
                    problem += $"add layers named {MainLayerName} and {VehicleLayerName}";
                }
                Debug.LogError($"[LightweightWeatherController] Weather disabled: {problem}.", this);
                reportedSetupError = true;
            }
            return false;
        }

        mainLayer = resolvedMainLayer;
        vehicleLayer = resolvedVehicleLayer;
        weatherMask = (1 << mainLayer) | (1 << vehicleLayer);
        runtimeMaterial = new Material(particleShader)
        {
            name = "Weather Particle Material (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        if (openSourceWeatherShader != null && openSourceWeatherShader.isSupported)
        {
            openSourceMaterial = new Material(openSourceWeatherShader)
            {
                name = "Open Source Weather Material (Runtime)",
                hideFlags = HideFlags.HideAndDontSave
            };
        }
        mainVolume = CreateVolume("Main Weather Volume", mainLayer, 0xA341316Cu);
        vehicleVolume = CreateVolume("Vehicle Weather Volume", vehicleLayer, 0xC8013EA4u);
        initialized = true;
        return true;
    }

    WeatherVolume CreateVolume(string objectName, int layer, uint seed)
    {
        var volume = new WeatherVolume
        {
            gameObject = new GameObject(objectName),
            particles = new ParticleSystem.Particle[MaxRainParticles],
            randomState = seed
        };
        volume.gameObject.SetActive(false);
        volume.gameObject.hideFlags = HideFlags.DontSave;
        volume.gameObject.layer = layer;
        volume.gameObject.transform.SetParent(transform, false);
        volume.system = volume.gameObject.AddComponent<ParticleSystem>();
        volume.renderer = volume.gameObject.GetComponent<ParticleSystemRenderer>();

        ParticleSystem.MainModule main = volume.system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.gravityModifier = 0f;
        main.startSpeed = 0f;
        main.startLifetime = ParticleLifetime;
        main.maxParticles = MaxRainParticles;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        ParticleSystem.EmissionModule emission = volume.system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = volume.system.shape;
        shape.enabled = false;
        ParticleSystem.CollisionModule collision = volume.system.collision;
        collision.enabled = false;
        ParticleSystem.TriggerModule trigger = volume.system.trigger;
        trigger.enabled = false;
        ParticleSystem.TrailModule trails = volume.system.trails;
        trails.enabled = false;
        ParticleSystem.LightsModule lights = volume.system.lights;
        lights.enabled = false;
        ParticleSystem.ExternalForcesModule externalForces = volume.system.externalForces;
        externalForces.enabled = false;

        volume.renderer.sharedMaterial = runtimeMaterial;
        volume.renderer.trailMaterial = null;
        volume.renderer.shadowCastingMode = ShadowCastingMode.Off;
        volume.renderer.receiveShadows = false;
        volume.renderer.lightProbeUsage = LightProbeUsage.Off;
        volume.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        volume.renderer.enabled = false;
        if (openSourceMaterial != null)
        {
            var gpuObject = new GameObject("Open Source Precipitation");
            gpuObject.hideFlags = HideFlags.DontSave;
            gpuObject.layer = layer;
            gpuObject.transform.SetParent(volume.gameObject.transform, false);
            volume.openSourceVolume = gpuObject.AddComponent<OpenSourceWeatherVolume>();
            volume.openSourceVolume.Initialize(openSourceMaterial, snowTexture, unchecked((int)seed));
        }
        volume.gameObject.SetActive(true);
        return volume;
    }

    void ResolveReferences()
    {
        if (viewerUI == null)
            viewerUI = FindObjectOfType<GSViewerUI>();
        if (vehicleUI == null)
            vehicleUI = FindObjectOfType<VehicleNavigationUI>();
    }

    Camera ResolveMainCamera()
    {
        if (viewerUI != null && viewerUI.mainCamera != null)
            return viewerUI.mainCamera;
        return Camera.main;
    }

    void SynchronizeCameras()
    {
        if (!initialized)
            return;

        Camera desiredMain = ResolveMainCamera();
        Camera desiredVehicle = vehicleUI != null ? vehicleUI.onboardCamera : null;
        if (desiredVehicle == desiredMain)
            desiredVehicle = null;

        if (mainBinding != null && mainBinding.camera != desiredMain)
        {
            RestoreBinding(ref mainBinding);
            ClearVolume(mainVolume);
        }
        if (vehicleBinding != null && vehicleBinding.camera != desiredVehicle)
        {
            RestoreBinding(ref vehicleBinding);
            ClearVolume(vehicleVolume);
        }

        SynchronizeBinding(ref mainBinding, desiredMain, 1 << mainLayer);
        SynchronizeBinding(ref vehicleBinding, desiredVehicle, 1 << vehicleLayer);
    }

    void SynchronizeBinding(ref CameraBinding binding, Camera desiredCamera, int visibleWeatherBit)
    {
        if (binding != null && binding.camera == desiredCamera)
        {
            ApplyWeatherBits(binding.camera, visibleWeatherBit);
            return;
        }

        RestoreBinding(ref binding);
        if (desiredCamera == null)
            return;

        binding = new CameraBinding
        {
            camera = desiredCamera,
            originalWeatherBits = desiredCamera.cullingMask & weatherMask
        };
        ApplyWeatherBits(desiredCamera, visibleWeatherBit);
    }

    void ApplyWeatherBits(Camera camera, int visibleWeatherBit)
    {
        if (camera != null)
            camera.cullingMask = (camera.cullingMask & ~weatherMask) | visibleWeatherBit;
    }

    void RestoreBinding(ref CameraBinding binding)
    {
        if (binding == null)
            return;
        if (binding.camera != null)
            binding.camera.cullingMask = (binding.camera.cullingMask & ~weatherMask) | binding.originalWeatherBits;
        binding = null;
    }

    bool IsWeatherActive()
    {
        return mode != WeatherMode.Off && intensity > 0f;
    }

    void OnCameraPreCull(Camera camera)
    {
        if (!isActiveAndEnabled || !TryInitialize())
            return;

        ResolveReferences();
        SynchronizeCameras();
        // Auxiliary cameras (including the headlight cubemap) must not capture camera-local weather.
        mainVolume.renderer.enabled = false;
        vehicleVolume.renderer.enabled = false;
        if (mainVolume.openSourceVolume != null)
            mainVolume.openSourceVolume.Renderer.enabled = false;
        if (vehicleVolume.openSourceVolume != null)
            vehicleVolume.openSourceVolume.Renderer.enabled = false;
        if (mainBinding != null && camera == mainBinding.camera)
        {
            MaintainVolume(mainVolume, camera, IsWeatherActive());
            return;
        }

        bool vehicleActive = IsWeatherActive() && vehicleUI != null &&
            vehicleUI.isActiveAndEnabled && vehicleUI.feedVisible;
        if (vehicleBinding != null && camera == vehicleBinding.camera)
            MaintainVolume(vehicleVolume, camera, vehicleActive);
    }

    void MaintainVolume(WeatherVolume volume, Camera camera, bool active)
    {
        if (volume == null)
            return;
        if (!active || camera == null)
        {
            ClearVolume(volume);
            return;
        }

        if (UsingOpenSourceWeather && volume.openSourceVolume != null)
        {
            volume.renderer.enabled = false;
            if (volume.system.isPlaying || volume.seeded)
            {
                volume.system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                volume.seeded = false;
                volume.configuredMode = WeatherMode.Off;
            }
            Quaternion sceneRotation = navigationSurface != null
                ? navigationSurface.transform.rotation : Quaternion.identity;
            Vector4 groundPlane = groundWeather != null ? groundWeather.GroundPlane : Vector4.zero;
            volume.openSourceVolume.Prepare(camera, sceneRotation, mode == WeatherMode.Snow, intensity, groundPlane);
            return;
        }
        if (volume.openSourceVolume != null)
            volume.openSourceVolume.Clear();

        if (volume.configuredMode != mode)
            ConfigureMode(volume, mode);

        int maximum = mode == WeatherMode.Rain ? MaxRainParticles : MaxSnowParticles;
        int desiredCount = Mathf.Clamp(Mathf.RoundToInt(maximum * intensity), 0, maximum);
        if (desiredCount == 0)
        {
            ClearVolume(volume);
            return;
        }

        Quaternion frameRotation = navigationSurface != null
            ? navigationSurface.transform.rotation
            : Quaternion.identity;
        Vector3 center = camera.transform.position;
        volume.gameObject.transform.SetPositionAndRotation(center, frameRotation);
        volume.renderer.enabled = true;
        if (!volume.system.isPlaying)
            volume.system.Play(false);

        int liveCount = volume.system.GetParticles(volume.particles);
        bool refill = !volume.seeded || (center - volume.lastCenter).sqrMagnitude > JumpDistance * JumpDistance;
        int retainedCount = refill ? 0 : Mathf.Min(liveCount, desiredCount);
        Quaternion inverseFrame = Quaternion.Inverse(frameRotation);
        Vector3 halfSize = VolumeSize * 0.5f;

        for (int i = 0; i < retainedCount; i++)
        {
            ParticleSystem.Particle particle = volume.particles[i];
            Vector3 local = inverseFrame * (particle.position - center);
            local.x = Wrap(local.x, halfSize.x);
            local.y = Wrap(local.y, halfSize.y);
            local.z = Wrap(local.z, halfSize.z);
            particle.position = center + frameRotation * local;
            particle.velocity = RetainedVelocity(volume, particle.velocity, frameRotation, mode);
            particle.remainingLifetime = ParticleLifetime;
            volume.particles[i] = particle;
        }

        for (int i = retainedCount; i < desiredCount; i++)
            SeedParticle(volume, i, center, frameRotation, halfSize, mode);

        volume.system.SetParticles(volume.particles, desiredCount);
        volume.lastCenter = center;
        volume.seeded = true;
    }

    void ConfigureMode(WeatherVolume volume, WeatherMode newMode)
    {
        ClearVolume(volume);
        ParticleSystem.MainModule main = volume.system.main;
        main.maxParticles = newMode == WeatherMode.Rain ? MaxRainParticles : MaxSnowParticles;

        ParticleSystem.NoiseModule noise = volume.system.noise;
        noise.enabled = newMode == WeatherMode.Snow;
        noise.separateAxes = false;
        noise.strength = 0.35f;
        noise.frequency = 0.22f;
        noise.scrollSpeed = 0.12f;
        noise.quality = ParticleSystemNoiseQuality.Medium;

        if (newMode == WeatherMode.Rain)
        {
            volume.renderer.renderMode = ParticleSystemRenderMode.Stretch;
            volume.renderer.velocityScale = 0.02f;
            volume.renderer.lengthScale = 1.5f;
            volume.renderer.cameraVelocityScale = 0f;
        }
        else
        {
            volume.renderer.renderMode = ParticleSystemRenderMode.Billboard;
            volume.renderer.alignment = ParticleSystemRenderSpace.View;
        }
        volume.configuredMode = newMode;
    }

    void SeedParticle(WeatherVolume volume, int index, Vector3 center, Quaternion rotation,
        Vector3 halfSize, WeatherMode weatherMode)
    {
        Vector3 local = new Vector3(
            Mathf.Lerp(-halfSize.x, halfSize.x, Next01(volume)),
            Mathf.Lerp(-halfSize.y, halfSize.y, Next01(volume)),
            Mathf.Lerp(-halfSize.z, halfSize.z, Next01(volume)));
        var particle = new ParticleSystem.Particle
        {
            position = center + rotation * local,
            velocity = WeatherVelocity(volume, rotation, weatherMode),
            startLifetime = ParticleLifetime,
            remainingLifetime = ParticleLifetime,
            randomSeed = NextUInt(volume)
        };

        if (weatherMode == WeatherMode.Rain)
        {
            particle.startSize = Mathf.Lerp(0.018f, 0.032f, Next01(volume));
            particle.startColor = new Color(0.72f, 0.8f, 0.9f, Mathf.Lerp(0.24f, 0.46f, Next01(volume)));
        }
        else
        {
            particle.startSize = Mathf.Lerp(0.11f, 0.24f, Next01(volume));
            particle.startColor = new Color(0.94f, 0.97f, 1f, Mathf.Lerp(0.48f, 0.82f, Next01(volume)));
            particle.rotation = Next01(volume) * Mathf.PI * 2f;
            particle.angularVelocity = Mathf.Lerp(-0.5f, 0.5f, Next01(volume));
        }
        volume.particles[index] = particle;
    }

    Vector3 WeatherVelocity(WeatherVolume volume, Quaternion rotation, WeatherMode weatherMode)
    {
        float speed = weatherMode == WeatherMode.Rain
            ? Mathf.Lerp(16f, 22f, Next01(volume))
            : Mathf.Lerp(1.2f, 2.1f, Next01(volume));
        return rotation * Vector3.down * speed;
    }

    Vector3 RetainedVelocity(WeatherVolume volume, Vector3 velocity, Quaternion rotation,
        WeatherMode weatherMode)
    {
        Vector3 down = rotation * Vector3.down;
        if (weatherMode == WeatherMode.Rain)
        {
            float speed = velocity.magnitude;
            if (speed < 16f || speed > 22f)
                speed = Mathf.Lerp(16f, 22f, Next01(volume));
            return down * speed;
        }

        float fallSpeed = Mathf.Clamp(Vector3.Dot(velocity, down), 1.2f, 2.1f);
        Vector3 drift = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(velocity, down), 0.75f);
        return down * fallSpeed + drift;
    }

    static float Wrap(float value, float halfExtent)
    {
        float size = halfExtent * 2f;
        return Mathf.Repeat(value + halfExtent, size) - halfExtent;
    }

    static uint NextUInt(WeatherVolume volume)
    {
        uint value = volume.randomState;
        value ^= value << 13;
        value ^= value >> 17;
        value ^= value << 5;
        volume.randomState = value != 0u ? value : 0x6D2B79F5u;
        return volume.randomState;
    }

    static float Next01(WeatherVolume volume)
    {
        return (NextUInt(volume) & 0x00FFFFFFu) / 16777216f;
    }

    void ClearVolume(WeatherVolume volume)
    {
        if (volume != null && volume.openSourceVolume != null)
            volume.openSourceVolume.Clear();
        if (volume == null || volume.system == null)
            return;
        if (!volume.seeded && !volume.renderer.enabled && !volume.system.isPlaying)
            return;
        volume.renderer.enabled = false;
        volume.system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        volume.seeded = false;
        volume.configuredMode = WeatherMode.Off;
    }

    void OnDisable()
    {
        Camera.onPreCull -= OnCameraPreCull;
        RestoreBinding(ref mainBinding);
        RestoreBinding(ref vehicleBinding);
        DisposeVolume(ref mainVolume);
        DisposeVolume(ref vehicleVolume);
        DestroyOwned(runtimeMaterial);
        runtimeMaterial = null;
        DestroyOwned(openSourceMaterial);
        openSourceMaterial = null;
        initialized = false;
        reportedSetupError = false;
    }

    void DisposeVolume(ref WeatherVolume volume)
    {
        if (volume == null)
            return;
        if (volume.renderer != null)
        {
            volume.renderer.enabled = false;
            volume.renderer.sharedMaterial = null;
        }
        if (volume.openSourceVolume != null)
            volume.openSourceVolume.Clear();
        if (volume.system != null)
            volume.system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        DestroyOwned(volume.gameObject);
        volume = null;
    }

    static void DestroyOwned(Object value)
    {
        if (value == null)
            return;
        if (Application.isPlaying)
            Destroy(value);
        else
            DestroyImmediate(value);
    }
}
