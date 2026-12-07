using GaussianSplatting.Runtime;
using UnityEngine;

/// <summary>Weather exposure and a vehicle-local cone light for captured Gaussian colors.</summary>
[DisallowMultipleComponent, DefaultExecutionOrder(-90)]
public sealed class GaussianSceneLighting : MonoBehaviour
{
    public GaussianSplatRenderer splats;
    public WeatherSkyController sky;
    public SimpleVehicleController vehicle;
    public bool weatherDimming = true;
    [Range(0f, 0.9f)] public float overcastDarkening = 0.65f;
    public bool headlights = true;
    [Range(0f, 2f)] public float headlightIntensity = 0.75f;
    [Range(3f, 60f)] public float headlightRange = 28f;
    [Range(10f, 100f)] public float headlightAngle = 56f;
    [Range(0.1f, 0.95f)] public float innerConeRatio = 0.6f;
    public Color headlightColor = new Color(1f, 0.94f, 0.8f);
    public Vector3 headlightLocalPosition = new Vector3(0f, 0.55f, 0.95f);
    [Range(0f, 25f)] public float downwardPitch = 7f;

    public Vector3 AmbientMultiplier => state.ambient;
    public Vector3 HeadlightPosition => state.lightPositionRange;
    public Vector3 HeadlightDirection => state.lightDirectionOuterCos;
    public bool HeadlightsActive => isActiveAndEnabled && headlights && vehicle != null && vehicle.isActiveAndEnabled && headlightIntensity > 0;

    readonly GaussianSpatialLighting state = new GaussianSpatialLighting();
    GaussianSplatRenderer boundRenderer;
    GaussianSpatialLighting previousState;

    void OnEnable()
    {
        if (sky == null) sky = GetComponent<WeatherSkyController>();
        state.refreshBeforeRender = RefreshLighting;
        RefreshLighting();
    }

    void Update() => RefreshLighting();

    public void RefreshLighting()
    {
        if (!isActiveAndEnabled) return;
        if (splats == null && sky != null && sky.weather != null && sky.weather.viewerUI != null)
            splats = sky.weather.viewerUI.splatRenderer;
        if (vehicle == null && sky != null && sky.weather != null && sky.weather.vehicleUI != null)
            vehicle = sky.weather.vehicleUI.vehicle;
        if (boundRenderer != splats)
        {
            RestoreRenderer();
            boundRenderer = splats;
            if (boundRenderer != null)
            {
                previousState = boundRenderer.SpatialLighting;
                boundRenderer.SpatialLighting = state;
            }
        }
        if (sky != null && sky.isActiveAndEnabled) sky.RefreshSky();
        float overcast = weatherDimming && sky != null && sky.isActiveAndEnabled ? sky.Overcast : 0f;
        float exposure = Mathf.Lerp(1f, 1f - Mathf.Clamp01(overcastDarkening), overcast);
        Vector3 tint = Vector3.Lerp(Vector3.one, new Vector3(0.88f, 0.94f, 1f), overcast);
        state.ambient = new Vector4(tint.x * exposure, tint.y * exposure, tint.z * exposure,
            overcast > 0f || HeadlightsActive ? 1f : 0f);
        if (HeadlightsActive)
        {
            Vector3 position = vehicle.transform.TransformPoint(headlightLocalPosition);
            Vector3 direction = vehicle.transform.rotation * (Quaternion.Euler(downwardPitch, 0, 0) * Vector3.forward);
            float outer = Mathf.Clamp(headlightAngle, 10, 100) * 0.5f * Mathf.Deg2Rad;
            Color color = headlightColor.linear * Mathf.Max(0, headlightIntensity);
            state.lightPositionRange = new Vector4(position.x, position.y, position.z, Mathf.Max(0.01f, headlightRange));
            state.lightDirectionOuterCos = new Vector4(direction.x, direction.y, direction.z, Mathf.Cos(outer));
            state.lightColorInnerCos = new Vector4(color.r, color.g, color.b, Mathf.Cos(outer * Mathf.Clamp(innerConeRatio, 0.1f, 0.95f)));
        }
        else
        {
            state.lightPositionRange = Vector4.zero;
            state.lightColorInnerCos = Vector4.zero;
        }
    }

    void RestoreRenderer()
    {
        if (boundRenderer != null && boundRenderer.SpatialLighting == state)
            boundRenderer.SpatialLighting = previousState;
        boundRenderer = null;
        previousState = null;
    }

    void OnDisable()
    {
        state.refreshBeforeRender = null;
        RestoreRenderer();
    }
}
