using UnityEngine;

[DisallowMultipleComponent]
public class GroundNavigationSurface : MonoBehaviour
{
    [Min(0.1f)] public float width = 30f;
    [Min(0.1f)] public float length = 60f;
    [Min(0.001f)] public float colliderThickness = 0.1f;
    public bool showSurface = false;
    public Color surfaceColor = new Color(0.1f, 0.8f, 1f, 0.22f);

    public Vector3 Normal => transform.up;
    public Vector3 Right => transform.right;
    public Vector3 Forward => transform.forward;

    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    BoxCollider surfaceCollider;
    Mesh surfaceMesh;
    Material surfaceMaterial;

    void OnEnable()
    {
        EnsureSurfaceObjects();
        RefreshSurface();
    }

    void OnValidate()
    {
        width = Mathf.Max(0.1f, width);
        length = Mathf.Max(0.1f, length);
        colliderThickness = Mathf.Max(0.001f, colliderThickness);

        if (Application.isPlaying && isActiveAndEnabled)
        {
            EnsureSurfaceObjects();
            RefreshSurface();
        }
    }

    void OnDrawGizmosSelected()
    {
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = surfaceColor;
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(width, 0.02f, length));
        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }

    public Vector3 ProjectPoint(Vector3 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint);
        local.y = 0f;
        return transform.TransformPoint(local);
    }

    public Vector3 ClampPoint(Vector3 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint);
        local.x = Mathf.Clamp(local.x, -width * 0.5f, width * 0.5f);
        local.y = 0f;
        local.z = Mathf.Clamp(local.z, -length * 0.5f, length * 0.5f);
        return transform.TransformPoint(local);
    }

    public bool Contains(Vector3 worldPoint, float tolerance = 0.001f)
    {
        Vector3 local = transform.InverseTransformPoint(ProjectPoint(worldPoint));
        return Mathf.Abs(local.x) <= width * 0.5f + tolerance &&
               Mathf.Abs(local.z) <= length * 0.5f + tolerance;
    }

    public void SetSurfacePose(Vector3 position, Vector3 normal, Vector3 forward, float newWidth, float newLength)
    {
        Vector3 safeNormal = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
        Vector3 planarForward = Vector3.ProjectOnPlane(forward, safeNormal);
        if (planarForward.sqrMagnitude <= 0.000001f)
            planarForward = Vector3.ProjectOnPlane(Vector3.forward, safeNormal);
        if (planarForward.sqrMagnitude <= 0.000001f)
            planarForward = Vector3.ProjectOnPlane(Vector3.right, safeNormal);

        transform.SetPositionAndRotation(position, Quaternion.LookRotation(planarForward.normalized, safeNormal));
        width = Mathf.Max(0.1f, newWidth);
        length = Mathf.Max(0.1f, newLength);
        EnsureSurfaceObjects();
        RefreshSurface();
    }

    public void RefreshSurface()
    {
        if (meshFilter == null || meshRenderer == null || surfaceCollider == null)
            return;

        BuildSurfaceMesh();
        meshRenderer.enabled = showSurface;
        surfaceCollider.center = new Vector3(0f, -colliderThickness * 0.5f, 0f);
        surfaceCollider.size = new Vector3(width, colliderThickness, length);

        if (surfaceMaterial != null)
            surfaceMaterial.color = surfaceColor;
    }

    void EnsureSurfaceObjects()
    {
        meshFilter = GetComponent<MeshFilter>();
        if (meshFilter == null)
            meshFilter = gameObject.AddComponent<MeshFilter>();

        meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null)
            meshRenderer = gameObject.AddComponent<MeshRenderer>();

        surfaceCollider = GetComponent<BoxCollider>();
        if (surfaceCollider == null)
            surfaceCollider = gameObject.AddComponent<BoxCollider>();

        if (surfaceMesh == null)
        {
            surfaceMesh = new Mesh
            {
                name = "Navigation Surface Mesh",
                hideFlags = HideFlags.HideAndDontSave
            };
            meshFilter.sharedMesh = surfaceMesh;
        }

        if (surfaceMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");

            if (shader != null)
            {
                surfaceMaterial = new Material(shader)
                {
                    name = "Navigation Surface Material",
                    hideFlags = HideFlags.HideAndDontSave,
                    color = surfaceColor
                };
                meshRenderer.sharedMaterial = surfaceMaterial;
            }
        }
    }

    void BuildSurfaceMesh()
    {
        float halfWidth = width * 0.5f;
        float halfLength = length * 0.5f;
        surfaceMesh.Clear();
        surfaceMesh.vertices = new[]
        {
            new Vector3(-halfWidth, 0f, -halfLength),
            new Vector3(-halfWidth, 0f, halfLength),
            new Vector3(halfWidth, 0f, halfLength),
            new Vector3(halfWidth, 0f, -halfLength)
        };
        surfaceMesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 0f)
        };
        surfaceMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        surfaceMesh.RecalculateNormals();
        surfaceMesh.RecalculateBounds();
    }

    void OnDestroy()
    {
        DestroyRuntimeObject(surfaceMesh);
        DestroyRuntimeObject(surfaceMaterial);
    }

    static void DestroyRuntimeObject(Object value)
    {
        if (value == null)
            return;

        if (Application.isPlaying)
            Destroy(value);
        else
            DestroyImmediate(value);
    }
}
