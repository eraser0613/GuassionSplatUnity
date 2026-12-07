// Adapted from XJINE/Unity3D_SnowFallScene (BSD-3-Clause).
// Attribution and modification notes: ThirdParty/OpenSourceWeather/README.md.
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A fixed mesh of precipitation billboards animated in the vertex shader.</summary>
[DisallowMultipleComponent]
public sealed class OpenSourceWeatherVolume : MonoBehaviour
{
    public const int RainBudget = 5500;
    public const int SnowBudget = 3500;
    public static readonly Vector3 HalfSize = new Vector3(15f, 10f, 15f);

    public MeshRenderer Renderer { get; private set; }
    public int VisibleCount { get; private set; }
    public Vector3 SceneDown { get; private set; }

    Mesh mesh;
    MaterialPropertyBlock properties;
    int indexCount = -1;

    static readonly int CenterId = Shader.PropertyToID("_Center");
    static readonly int HalfSizeId = Shader.PropertyToID("_HalfSize");
    static readonly int SceneToWorldId = Shader.PropertyToID("_SceneToWorld");
    static readonly int CameraRightId = Shader.PropertyToID("_CameraRight");
    static readonly int CameraUpId = Shader.PropertyToID("_CameraUp");
    static readonly int RainSideId = Shader.PropertyToID("_RainSide");
    static readonly int SnowId = Shader.PropertyToID("_Snow");
    static readonly int WeatherTimeId = Shader.PropertyToID("_WeatherTime");
    static readonly int SnowTextureId = Shader.PropertyToID("_SnowTex");

    public void Initialize(Material material, Texture snowTexture, int seed)
    {
        properties = new MaterialPropertyBlock();
        properties.SetTexture(SnowTextureId, snowTexture != null ? snowTexture : Texture2D.whiteTexture);
        var random = new System.Random(seed);
        var positions = new Vector3[RainBudget * 4];
        var uvs = new Vector2[positions.Length];
        var variations = new Vector2[positions.Length];
        var indices = new int[RainBudget * 6];
        for (int i = 0; i < RainBudget; i++)
        {
            // Four coincident vertices become a camera-facing quad in the shader,
            // following the original Snow.cs mesh construction.
            var point = new Vector3(
                ((float)random.NextDouble() * 2f - 1f) * HalfSize.x,
                ((float)random.NextDouble() * 2f - 1f) * HalfSize.y,
                ((float)random.NextDouble() * 2f - 1f) * HalfSize.z);
            var variation = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            for (int corner = 0; corner < 4; corner++)
            {
                int vertex = i * 4 + corner;
                positions[vertex] = point;
                uvs[vertex] = new Vector2(corner % 2, corner / 2);
                variations[vertex] = variation;
            }
            int offset = i * 6;
            indices[offset] = i * 4;
            indices[offset + 1] = i * 4 + 1;
            indices[offset + 2] = i * 4 + 2;
            indices[offset + 3] = i * 4 + 2;
            indices[offset + 4] = i * 4 + 1;
            indices[offset + 5] = i * 4 + 3;
        }

        mesh = new Mesh
        {
            name = "Open Source Weather Billboards (Runtime)",
            hideFlags = HideFlags.HideAndDontSave,
            vertices = positions,
            uv = uvs,
            uv2 = variations,
            triangles = indices,
            bounds = new Bounds(Vector3.zero, HalfSize * 2f + Vector3.one * 2f)
        };
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        Renderer = gameObject.AddComponent<MeshRenderer>();
        Renderer.sharedMaterial = material;
        Renderer.shadowCastingMode = ShadowCastingMode.Off;
        Renderer.receiveShadows = false;
        Renderer.lightProbeUsage = LightProbeUsage.Off;
        Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        Renderer.allowOcclusionWhenDynamic = false;
        Renderer.enabled = false;
    }

    public void Prepare(Camera camera, Quaternion sceneRotation, bool snow, float intensity, Vector4 groundPlane)
    {
        int count = Mathf.RoundToInt((snow ? SnowBudget : RainBudget) * Mathf.Clamp01(intensity));
        if (count <= 0 || camera == null)
        {
            Clear();
            return;
        }

        transform.SetPositionAndRotation(camera.transform.position, sceneRotation);
        // Finite bounds follow this camera; the shader's particle positions remain
        // anchored to world/scene coordinates, so camera motion does not drag flakes.
        SceneDown = sceneRotation * Vector3.down;
        Vector3 side = Vector3.Cross(SceneDown, camera.transform.forward);
        if (side.sqrMagnitude < 0.0001f)
            side = camera.transform.right;

        properties.SetVector(CenterId, Quaternion.Inverse(sceneRotation) * camera.transform.position);
        properties.SetVector(HalfSizeId, HalfSize);
        properties.SetMatrix(SceneToWorldId, Matrix4x4.Rotate(sceneRotation));
        properties.SetVector(CameraRightId, camera.transform.right);
        properties.SetVector(CameraUpId, camera.transform.up);
        properties.SetVector(RainSideId, side.normalized);
        properties.SetFloat(SnowId, snow ? 1f : 0f);
        properties.SetFloat(WeatherTimeId, Time.timeSinceLevelLoad);
        properties.SetVector("_WeatherGroundPlane", groundPlane);
        Renderer.SetPropertyBlock(properties);

        if (indexCount != count * 6)
        {
            indexCount = count * 6;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles)
            {
                bounds = mesh.bounds,
                vertexCount = count * 4
            }, MeshUpdateFlags.DontRecalculateBounds);
        }
        VisibleCount = count;
        Renderer.enabled = true;
    }

    public void Clear()
    {
        VisibleCount = 0;
        if (Renderer != null)
            Renderer.enabled = false;
    }

    void OnDestroy()
    {
        if (mesh == null)
            return;
        if (Application.isPlaying)
            Destroy(mesh);
        else
            DestroyImmediate(mesh);
    }
}
