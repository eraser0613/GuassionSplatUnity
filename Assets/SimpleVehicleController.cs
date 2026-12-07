using UnityEngine;

public class SimpleVehicleController : MonoBehaviour
{
    public GroundNavigationSurface navigationSurface;

    [Header("Movement")]
    public float acceleration = 4f;
    public float reverseAcceleration = 3f;
    public float coastDeceleration = 3f;
    public float brakeDeceleration = 8f;
    public float maxForwardSpeed = 8f;
    public float maxReverseSpeed = 3f;
    public float steeringDegreesPerSecond = 75f;
    public float rideHeight = 0.2f;

    [Header("Obstacle Collision")]
    public LayerMask obstacleMask;
    public Vector3 collisionBoxSize = new Vector3(1f, 0.7f, 1.8f);
    public Vector3 collisionBoxCenter = new Vector3(0f, 0.35f, 0f);
    [Min(0f)] public float collisionSkin = 0.05f;

    [Header("Runtime Visual")]
    [Tooltip("Optional static visual. Only its appearance is replaced; movement and collision settings stay unchanged.")]
    public GameObject visualPrefab;
    public Vector3 visualLocalOffset;
    public bool createSimpleVisual = true;
    public Color bodyColor = new Color(0.9f, 0.18f, 0.08f, 1f);

    public bool InputEnabled { get; set; }
    public float SignedSpeed => currentSpeed;
    public Transform CameraMount => EnsureCameraMount();

    float currentSpeed;
    Vector3 spawnPosition;
    Vector3 spawnForward;
    bool hasSpawnPose;
    Transform cameraMount;
    Material bodyMaterial;
    Material wheelMaterial;
    GameObject generatedVisualRoot;
    bool createdCameraMount;

    void Awake()
    {
        if (navigationSurface == null)
            navigationSurface = FindObjectOfType<GroundNavigationSurface>();

        if (visualPrefab != null || createSimpleVisual)
            EnsureVisualHierarchy();
    }

    void Start()
    {
        ConstrainToSurface();
        CaptureSpawnPose();
    }

    void Update()
    {
        if (navigationSurface == null)
            return;

        float deltaTime = Time.deltaTime;
        float throttle = InputEnabled ? ReadThrottle() : 0f;
        float steering = InputEnabled ? ReadSteering() : 0f;
        bool braking = InputEnabled && Input.GetKey(KeyCode.Space);

        UpdateSpeed(throttle, braking, deltaTime);
        UpdateHeading(steering, deltaTime);
        MoveAlongSurface(deltaTime);
    }

    public void SetInputEnabled(bool enabled)
    {
        InputEnabled = enabled;
    }

    public void CaptureSpawnPose()
    {
        if (navigationSurface == null)
            return;

        spawnPosition = navigationSurface.ClampPoint(transform.position);
        spawnForward = GetPlanarForward();
        hasSpawnPose = true;
    }

    public void ResetVehicle()
    {
        if (navigationSurface == null)
            return;

        if (!hasSpawnPose)
            CaptureSpawnPose();

        currentSpeed = 0f;
        Vector3 position = navigationSurface.ClampPoint(spawnPosition) + navigationSurface.Normal * rideHeight;
        Vector3 forward = Vector3.ProjectOnPlane(spawnForward, navigationSurface.Normal).normalized;
        if (forward.sqrMagnitude <= 0.000001f)
            forward = navigationSurface.Forward;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, navigationSurface.Normal));
    }

    float ReadThrottle()
    {
        float throttle = 0f;
        if (Input.GetKey(KeyCode.W))
            throttle += 1f;
        if (Input.GetKey(KeyCode.S))
            throttle -= 1f;
        return throttle;
    }

    float ReadSteering()
    {
        float steering = 0f;
        if (Input.GetKey(KeyCode.A))
            steering -= 1f;
        if (Input.GetKey(KeyCode.D))
            steering += 1f;
        return steering;
    }

    void UpdateSpeed(float throttle, bool braking, float deltaTime)
    {
        if (braking)
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeDeceleration * deltaTime);
            return;
        }

        if (throttle > 0f)
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, maxForwardSpeed, acceleration * throttle * deltaTime);
        }
        else if (throttle < 0f)
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, -maxReverseSpeed, reverseAcceleration * -throttle * deltaTime);
        }
        else
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, coastDeceleration * deltaTime);
        }
    }

    void UpdateHeading(float steering, float deltaTime)
    {
        if (Mathf.Abs(steering) <= 0.0001f || Mathf.Abs(currentSpeed) <= 0.01f)
            return;

        float speedRatio = Mathf.Clamp01(Mathf.Abs(currentSpeed) / Mathf.Max(maxForwardSpeed, 0.01f));
        float reverseSign = currentSpeed >= 0f ? 1f : -1f;
        float yaw = steering * reverseSign * steeringDegreesPerSecond * Mathf.Lerp(0.35f, 1f, speedRatio) * deltaTime;
        Vector3 forward = Quaternion.AngleAxis(yaw, navigationSurface.Normal) * GetPlanarForward();
        Quaternion desiredRotation = Quaternion.LookRotation(forward, navigationSurface.Normal);
        bool recoveringFromOverlap = !CanOccupyPose(transform.position, transform.rotation);
        if (recoveringFromOverlap || CanOccupyPose(transform.position, desiredRotation))
            transform.rotation = desiredRotation;
    }

    void MoveAlongSurface(float deltaTime)
    {
        Vector3 previousPlanePosition = navigationSurface.ClampPoint(transform.position);
        Vector3 desiredPlanePosition = previousPlanePosition + GetPlanarForward() * currentSpeed * deltaTime;
        Vector3 constrainedPlanePosition = navigationSurface.ClampPoint(desiredPlanePosition);

        if ((constrainedPlanePosition - desiredPlanePosition).sqrMagnitude > 0.000001f)
            currentSpeed = 0f;

        constrainedPlanePosition = ResolveObstacleMovement(previousPlanePosition, constrainedPlanePosition);
        transform.position = constrainedPlanePosition + navigationSurface.Normal * rideHeight;
        transform.rotation = Quaternion.LookRotation(GetPlanarForward(), navigationSurface.Normal);
    }

    Vector3 ResolveObstacleMovement(Vector3 startPlanePosition, Vector3 targetPlanePosition)
    {
        if (obstacleMask.value == 0)
            return targetPlanePosition;

        Vector3 movement = targetPlanePosition - startPlanePosition;
        float distance = movement.magnitude;
        if (distance <= 0.000001f)
            return targetPlanePosition;

        Vector3 direction = movement / distance;
        Quaternion rotation = transform.rotation;
        Vector3 startPosition = startPlanePosition + navigationSurface.Normal * rideHeight;
        if (!CanOccupyPose(startPosition, rotation))
            return targetPlanePosition;

        Vector3 center = GetCollisionCenter(startPosition, rotation);
        Vector3 halfExtents = GetCollisionHalfExtents();

        if (Physics.BoxCast(center, halfExtents, direction, out RaycastHit hit, rotation,
                distance + collisionSkin, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            float allowedDistance = Mathf.Clamp(hit.distance - collisionSkin, 0f, distance);
            currentSpeed = 0f;
            return startPlanePosition + direction * allowedDistance;
        }

        Vector3 targetPosition = targetPlanePosition + navigationSurface.Normal * rideHeight;
        if (!CanOccupyPose(targetPosition, rotation))
        {
            currentSpeed = 0f;
            return startPlanePosition;
        }

        return targetPlanePosition;
    }

    bool CanOccupyPose(Vector3 position, Quaternion rotation)
    {
        if (obstacleMask.value == 0)
            return true;

        return !Physics.CheckBox(
            GetCollisionCenter(position, rotation),
            GetCollisionHalfExtents(),
            rotation,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }

    Vector3 GetCollisionCenter(Vector3 position, Quaternion rotation)
    {
        Vector3 scale = Abs(transform.lossyScale);
        return position + rotation * Vector3.Scale(collisionBoxCenter, scale);
    }

    Vector3 GetCollisionHalfExtents()
    {
        Vector3 scale = Abs(transform.lossyScale);
        Vector3 size = Vector3.Scale(collisionBoxSize, scale);
        return new Vector3(
            Mathf.Max(0.01f, size.x * 0.5f),
            Mathf.Max(0.01f, size.y * 0.5f),
            Mathf.Max(0.01f, size.z * 0.5f));
    }

    static Vector3 Abs(Vector3 value)
    {
        return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }

    void ConstrainToSurface()
    {
        if (navigationSurface == null)
            return;

        Vector3 position = navigationSurface.ClampPoint(transform.position) + navigationSurface.Normal * rideHeight;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(GetPlanarForward(), navigationSurface.Normal));
    }

    Vector3 GetPlanarForward()
    {
        if (navigationSurface == null)
            return transform.forward;

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, navigationSurface.Normal);
        if (forward.sqrMagnitude <= 0.000001f)
            forward = navigationSurface.Forward;
        return forward.normalized;
    }

    void EnsureVisualHierarchy()
    {
        Transform existing = transform.Find("VehicleVisual");
        if (existing != null)
            return;

        if (visualPrefab != null)
        {
            generatedVisualRoot = Instantiate(visualPrefab, transform, false);
            generatedVisualRoot.name = "VehicleVisual";
            generatedVisualRoot.transform.localPosition = visualLocalOffset;
            EnsureCameraMount();
            return;
        }

        generatedVisualRoot = new GameObject("VehicleVisual");
        Transform visualRoot = generatedVisualRoot.transform;
        visualRoot.SetParent(transform, false);

        bodyMaterial = CreateMaterial("Vehicle Body Material", bodyColor);
        wheelMaterial = CreateMaterial("Vehicle Wheel Material", new Color(0.06f, 0.06f, 0.06f, 1f));

        CreatePrimitivePart(PrimitiveType.Cube, "Body", visualRoot,
            new Vector3(0f, 0.25f, 0f), new Vector3(1f, 0.4f, 1.8f), Quaternion.identity, bodyMaterial);
        CreatePrimitivePart(PrimitiveType.Cube, "Cabin", visualRoot,
            new Vector3(0f, 0.58f, -0.1f), new Vector3(0.78f, 0.35f, 0.8f), Quaternion.identity, bodyMaterial);

        Vector3[] wheelPositions =
        {
            new Vector3(-0.55f, 0.18f, 0.58f),
            new Vector3(0.55f, 0.18f, 0.58f),
            new Vector3(-0.55f, 0.18f, -0.58f),
            new Vector3(0.55f, 0.18f, -0.58f)
        };
        foreach (Vector3 position in wheelPositions)
        {
            CreatePrimitivePart(PrimitiveType.Cylinder, "Wheel", visualRoot,
                position, new Vector3(0.22f, 0.1f, 0.22f), Quaternion.Euler(0f, 0f, 90f), wheelMaterial);
        }

        EnsureCameraMount();
    }

    Transform EnsureCameraMount()
    {
        if (cameraMount != null)
            return cameraMount;

        cameraMount = transform.Find("CameraMount");
        if (cameraMount == null)
        {
            var mountObject = new GameObject("CameraMount");
            cameraMount = mountObject.transform;
            createdCameraMount = true;
            cameraMount.SetParent(transform, false);
            cameraMount.localPosition = new Vector3(0f, 0.95f, 0.35f);
            cameraMount.localRotation = Quaternion.identity;
        }
        return cameraMount;
    }

    static void CreatePrimitivePart(PrimitiveType type, string objectName, Transform parent,
        Vector3 localPosition, Vector3 localScale, Quaternion localRotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = objectName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localRotation = localRotation;
        part.transform.localScale = localScale;

        Collider partCollider = part.GetComponent<Collider>();
        if (partCollider != null)
            Destroy(partCollider);

        Renderer partRenderer = part.GetComponent<Renderer>();
        if (partRenderer != null && material != null)
            partRenderer.sharedMaterial = material;
    }

    static Material CreateMaterial(string materialName, Color color)
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return null;

        return new Material(shader)
        {
            name = materialName,
            color = color
        };
    }

    void OnDestroy()
    {
        if (generatedVisualRoot != null)
            Destroy(generatedVisualRoot);
        if (createdCameraMount && cameraMount != null)
            Destroy(cameraMount.gameObject);
        if (bodyMaterial != null)
            Destroy(bodyMaterial);
        if (wheelMaterial != null)
            Destroy(wheelMaterial);
    }
}
