using System.Collections.Generic;
using GaussianSplatting.Runtime;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Ground wetness, snow and camera-correct planar reflections for the built-in 3DGS viewer.</summary>
[DisallowMultipleComponent]
public sealed class GroundWeatherController : MonoBehaviour
{
    public LightweightWeatherController weather;
    public WeatherSkyController sky;
    public GroundNavigationSurface ground;
    public GaussianSplatRenderer splats;
    public Shader surfaceShader;
    public Shader splatSurfaceShader;
    public bool surfaceEffects = true;
    [Range(0f, 1f)] public float puddleCoverage = 0.62f;
    [Range(0f, 1f)] public float snowCoverage = 0.78f;
    [Range(0f, 1.5f)] public float reflectionStrength = 1f;
    [Range(0.02f, 0.3f)] public float snowThickness = 0.07f;
    [Range(0.1f, 2f)] public float groundHeightTolerance = 0.6f;
    public float groundHeightOffset;
    [Range(0f, 1f)] public float reflectionGroundCutoff = 0.25f;
    [Range(0.25f, 1f)] public float reflectionResolution = 0.5f;
    [Range(1f, 30f)] public float reflectionFramesPerSecond = 12f;
    [Tooltip("0: beauty, 1: ground mask, 2: ground height, 3: planar reflection")]
    [Range(0, 3)] public int debugView;

    public int ActiveCameraCount => cameras.Count;
    public int ReflectionRenderCount { get; private set; }
    public Vector4 GroundPlane
    {
        get
        {
            if (ground == null) return Vector4.zero;
            Vector3 n = ground.Normal;
            return new Vector4(n.x, n.y, n.z, -Vector3.Dot(n, ground.transform.position) - groundHeightOffset);
        }
    }

    sealed class CameraResources
    {
        public Camera source, mirror;
        public CommandBuffer commands;
        public RenderTexture depth, reflection, reflectionAccum;
        public Material surface;
        public DepthTextureMode originalDepth;
        public float nextReflection;
        public Matrix4x4 reflectionVP;
        public bool hasReflection;
        public readonly MaterialPropertyBlock depthProperties = new MaterialPropertyBlock();
        public readonly MaterialPropertyBlock reflectionProperties = new MaterialPropertyBlock();
    }

    readonly Dictionary<Camera, CameraResources> cameras = new Dictionary<Camera, CameraResources>();
    readonly List<Camera> staleCameras = new List<Camera>();
    Material splatMaterial;
    GraphicsBuffer quadIndices;
    static readonly int SourceId = Shader.PropertyToID("_GroundWeatherSource");
    static readonly int DepthId = Shader.PropertyToID("_GroundWeatherDepth");
    static readonly int DepthEnabledId = Shader.PropertyToID("_GroundWeatherDepthEnabled");
    static readonly int DepthSizeId = Shader.PropertyToID("_GroundWeatherDepthSize");

    void OnEnable()
    {
        Camera.onPreRender += BeforeCameraRender;
        Camera.onPostRender += AfterCameraRender;
    }

    void ResolveReferences()
    {
        if (weather == null) weather = GetComponent<LightweightWeatherController>();
        if (sky == null) sky = GetComponent<WeatherSkyController>();
        if (ground == null && weather != null) ground = weather.navigationSurface;
        if (splats == null && weather != null && weather.viewerUI != null) splats = weather.viewerUI.splatRenderer;
    }

    bool IsViewerCamera(Camera camera)
    {
        return weather != null && ((weather.viewerUI != null && camera == weather.viewerUI.mainCamera) ||
            (weather.vehicleUI != null && weather.vehicleUI.isActiveAndEnabled &&
             weather.vehicleUI.feedVisible && camera == weather.vehicleUI.onboardCamera));
    }

    void LateUpdate()
    {
        ResolveReferences();
        staleCameras.Clear();
        foreach (var entry in cameras)
            if (entry.Key == null || !IsViewerCamera(entry.Key) || !surfaceEffects ||
                weather == null || !weather.isActiveAndEnabled || weather.Mode == LightweightWeatherController.WeatherMode.Off)
                staleCameras.Add(entry.Key);
        foreach (Camera camera in staleCameras)
        {
            Release(cameras[camera]);
            cameras.Remove(camera);
        }
    }

    void BeforeCameraRender(Camera camera)
    {
        Shader.SetGlobalFloat(DepthEnabledId, 0f);
        ResolveReferences();
        if (!IsViewerCamera(camera)) return;
        if (cameras.TryGetValue(camera, out CameraResources existing)) existing.commands.Clear();
        if (!surfaceEffects || weather == null || !weather.isActiveAndEnabled ||
            weather.Mode == LightweightWeatherController.WeatherMode.Off || ground == null ||
            splats == null || !splats.isActiveAndEnabled || !splats.HasValidRenderSetup ||
            surfaceShader == null || splatSurfaceShader == null) return;

        if (splatMaterial == null)
        {
            splatMaterial = new Material(splatSurfaceShader) { hideFlags = HideFlags.HideAndDontSave };
            quadIndices = new GraphicsBuffer(GraphicsBuffer.Target.Index, 6, 2);
            quadIndices.SetData(new ushort[] { 0, 1, 2, 1, 3, 2 });
        }
        CameraResources resources = GetResources(camera);
        CommandBuffer cmd = resources.commands;
        cmd.Clear();
        // Reattach at the end, after GaussianSplatRenderSystem has recorded its
        // BeforeForwardAlpha pass. Ordinary precipitation is drawn afterwards.
        camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, cmd);
        camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, cmd);

        Matrix4x4 gpuVP = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
        Vector4 plane = GroundPlane;
        var properties = SplatProperties(resources.depthProperties, gpuVP, resources.depth.width, resources.depth.height, plane);
        cmd.BeginSample("Weather.GaussianDepth");
        cmd.SetRenderTarget(resources.depth);
        cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.DrawProcedural(quadIndices, splats.transform.localToWorldMatrix, splatMaterial, 0,
            MeshTopology.Triangles, 6, splats.splatCount, properties);
        cmd.EndSample("Weather.GaussianDepth");

        bool rain = weather.Mode == LightweightWeatherController.WeatherMode.Rain;
        Material material = resources.surface;
        GaussianSpatialLighting.Bind(material, splats.SpatialLighting);
        if (sky != null) sky.ApplyToMaterial(material);
        else
        {
            material.SetFloat("_WeatherSkyEnabled", 0f);
            material.SetFloat("_WeatherSnowLight", 1f);
        }
        material.SetTexture("_GroundWeatherDepth", resources.depth);
        material.SetTexture("_PlanarReflection", resources.reflection);
        material.SetMatrix("_InverseViewProjection", gpuVP.inverse);
        material.SetMatrix("_ReflectionVP", resources.reflectionVP);
        material.SetMatrix("_GroundWorldToLocal", ground.transform.worldToLocalMatrix);
        material.SetVector("_GroundPlane", plane);
        material.SetVector("_WeatherCameraPosition", camera.transform.position);
        material.SetVector("_GroundRight", ground.Right);
        material.SetVector("_GroundForward", ground.Forward);
        material.SetVector("_GroundSize", new Vector4(ground.width, ground.length, 0, 0));
        material.SetVector("_WeatherSurface", new Vector4(rain ? 1f : 0f, puddleCoverage, snowCoverage, snowThickness));
        material.SetVector("_WeatherSettings", new Vector4(weather.Intensity, reflectionStrength,
            resources.hasReflection ? 1f : 0f, debugView));
        material.SetFloat("_WeatherTime", Time.timeSinceLevelLoad);
        material.SetFloat("_GroundHeightTolerance", groundHeightTolerance);

        if (rain && reflectionStrength > 0f && (Time.unscaledTime >= resources.nextReflection || !resources.hasReflection))
        {
            RecordReflection(resources, cmd, plane);
            resources.nextReflection = Time.unscaledTime + 1f / Mathf.Max(1f, reflectionFramesPerSecond);
            // Reflection computation uses the package's shared view/sort buffers.
            // Restore this view before picking or any other consumer reads them.
            splats.PublicSortPoints(cmd, camera);
            splats.PublicCalcViewData(cmd, camera);
            material.SetMatrix("_ReflectionVP", resources.reflectionVP);
            material.SetVector("_WeatherSettings", new Vector4(weather.Intensity, reflectionStrength, 1f, debugView));
        }

        cmd.BeginSample("Weather.GroundSurface");
        cmd.GetTemporaryRT(SourceId, resources.depth.width, resources.depth.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cmd.Blit(BuiltinRenderTextureType.CameraTarget, SourceId);
        cmd.Blit(SourceId, BuiltinRenderTextureType.CameraTarget, material, 0);
        cmd.ReleaseTemporaryRT(SourceId);
        cmd.EndSample("Weather.GroundSurface");
        cmd.SetGlobalTexture(DepthId, resources.depth);
        cmd.SetGlobalVector(DepthSizeId, new Vector4(resources.depth.width, resources.depth.height, 0, 0));
        cmd.SetGlobalFloat(DepthEnabledId, 1f);
    }

    MaterialPropertyBlock SplatProperties(MaterialPropertyBlock properties, Matrix4x4 gpuVP, int width, int height, Vector4 plane)
    {
        properties.Clear();
        properties.SetBuffer("_SplatViewData", splats.GpuView);
        properties.SetBuffer("_OrderBuffer", splats.GpuSortKeys);
        properties.SetVector("_WeatherTargetSize", new Vector4(width, height, 0, 0));
        properties.SetMatrix("_WeatherInverseVP", gpuVP.inverse);
        properties.SetVector("_GroundPlane", plane);
        properties.SetFloat("_GroundHeightTolerance", groundHeightTolerance);
        properties.SetFloat("_ReflectionGroundCutoff", reflectionGroundCutoff);
        return properties;
    }

    void RecordReflection(CameraResources resources, CommandBuffer cmd, Vector4 plane)
    {
        cmd.BeginSample("Weather.PlanarReflection");
        Camera source = resources.source;
        Camera mirror = resources.mirror;
        Matrix4x4 reflection = ReflectionMatrix(plane);
        mirror.CopyFrom(source);
        mirror.enabled = false;
        mirror.targetTexture = resources.reflectionAccum;
        mirror.transform.position = reflection.MultiplyPoint(source.transform.position);
        mirror.transform.rotation = Quaternion.LookRotation(reflection.MultiplyVector(source.transform.forward),
            reflection.MultiplyVector(source.transform.up));
        mirror.worldToCameraMatrix = source.worldToCameraMatrix * reflection;
        mirror.projectionMatrix = source.projectionMatrix;
        resources.reflectionVP = GL.GetGPUProjectionMatrix(mirror.projectionMatrix, true) * mirror.worldToCameraMatrix;
        // This camera only supplies matrices: Camera.Render is deliberately not
        // invoked, so no recursive viewer callbacks or hidden package camera caches.
        splats.PublicSortPoints(cmd, mirror);
        splats.PublicCalcViewData(cmd, mirror);
        cmd.SetRenderTarget(resources.reflectionAccum);
        cmd.ClearRenderTarget(false, true, Color.clear);
        var properties = SplatProperties(resources.reflectionProperties, resources.reflectionVP, resources.reflection.width, resources.reflection.height, plane);
        cmd.DrawProcedural(quadIndices, splats.transform.localToWorldMatrix, splatMaterial, 1,
            MeshTopology.Triangles, 6, splats.splatCount, properties);
        cmd.Blit(resources.reflectionAccum, resources.reflection, resources.surface, 1);
        cmd.GenerateMips(resources.reflection);
        cmd.EndSample("Weather.PlanarReflection");
        resources.hasReflection = true;
        ReflectionRenderCount++;
    }

    public static Matrix4x4 ReflectionMatrix(Vector4 plane)
    {
        var matrix = Matrix4x4.identity;
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
                matrix[row, column] -= 2f * plane[row] * plane[column];
            matrix[row, 3] = -2f * plane.w * plane[row];
        }
        return matrix;
    }

    CameraResources GetResources(Camera camera)
    {
        if (!cameras.TryGetValue(camera, out CameraResources resources))
        {
            var mirrorObject = new GameObject("Ground Weather Reflection Matrices") { hideFlags = HideFlags.HideAndDontSave };
            resources = new CameraResources
            {
                source = camera,
                mirror = mirrorObject.AddComponent<Camera>(),
                commands = new CommandBuffer { name = "3DGS Ground Weather" },
                surface = new Material(surfaceShader) { hideFlags = HideFlags.HideAndDontSave },
                originalDepth = camera.depthTextureMode
            };
            resources.mirror.enabled = false;
            cameras.Add(camera, resources);
        }
        camera.depthTextureMode |= DepthTextureMode.Depth;
        int width = Mathf.Max(16, camera.pixelWidth), height = Mathf.Max(16, camera.pixelHeight);
        int rw = Mathf.Max(32, Mathf.RoundToInt(width * reflectionResolution));
        int rh = Mathf.Max(32, Mathf.RoundToInt(height * reflectionResolution));
        if (resources.depth == null || resources.depth.width != width || resources.depth.height != height ||
            resources.reflection.width != rw || resources.reflection.height != rh)
        {
            ReleaseTexture(resources.depth);
            ReleaseTexture(resources.reflection);
            ReleaseTexture(resources.reflectionAccum);
            resources.depth = MakeTexture(width, height, RenderTextureFormat.ARGBFloat, "Ground Weather Depth");
            resources.reflectionAccum = MakeTexture(rw, rh, RenderTextureFormat.ARGBHalf, "Ground Weather Reflection Accum");
            resources.reflection = MakeTexture(rw, rh, RenderTextureFormat.ARGBHalf, "Ground Weather Reflection", true);
            resources.hasReflection = false;
        }
        return resources;
    }

    public RenderTexture GetDepthTexture(Camera camera) => cameras.TryGetValue(camera, out var r) ? r.depth : null;
    public RenderTexture GetReflectionTexture(Camera camera) => cameras.TryGetValue(camera, out var r) ? r.reflection : null;

    static RenderTexture MakeTexture(int width, int height, RenderTextureFormat format, string name, bool mips = false)
    {
        var texture = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear)
        {
            name = name, hideFlags = HideFlags.HideAndDontSave, useMipMap = mips,
            autoGenerateMips = false, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.Create();
        return texture;
    }

    void AfterCameraRender(Camera camera) => Shader.SetGlobalFloat(DepthEnabledId, 0f);

    void OnDisable()
    {
        Camera.onPreRender -= BeforeCameraRender;
        Camera.onPostRender -= AfterCameraRender;
        foreach (CameraResources resources in cameras.Values) Release(resources);
        cameras.Clear();
        quadIndices?.Dispose();
        quadIndices = null;
        DestroyOwned(splatMaterial);
        splatMaterial = null;
        Shader.SetGlobalFloat(DepthEnabledId, 0f);
    }

    static void Release(CameraResources resources)
    {
        if (resources.source != null)
        {
            resources.source.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, resources.commands);
            resources.source.depthTextureMode = (resources.source.depthTextureMode & ~DepthTextureMode.Depth) |
                (resources.originalDepth & DepthTextureMode.Depth);
        }
        resources.commands.Release();
        if (resources.mirror != null) DestroyOwned(resources.mirror.gameObject);
        DestroyOwned(resources.surface);
        ReleaseTexture(resources.depth);
        ReleaseTexture(resources.reflection);
        ReleaseTexture(resources.reflectionAccum);
    }

    static void ReleaseTexture(RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        DestroyOwned(texture);
    }

    static void DestroyOwned(Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
    }
}
