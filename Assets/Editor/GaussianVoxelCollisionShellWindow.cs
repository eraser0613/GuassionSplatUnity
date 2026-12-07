#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class GaussianVoxelCollisionShellWindow : EditorWindow
{
    const string GeneratedRootName = "GeneratedVoxelCollision";
    const string DefaultObstacleLayerName = "3DGSObstacle";

    GaussianSplatRenderer gaussianRenderer;
    GroundNavigationSurface navigationSurface;
    Settings settings = Settings.CreateDefault();
    Vector2 scrollPosition;

    [MenuItem("3DGS/Vehicle Collision/Generator...")]
    static void OpenWindow()
    {
        var window = GetWindow<GaussianVoxelCollisionShellWindow>("3DGS Collision");
        window.minSize = new Vector2(420f, 580f);
        window.Show();
    }

    [MenuItem("3DGS/Vehicle Collision/Generate With Defaults")]
    public static void GenerateWithDefaults()
    {
        GaussianSplatRenderer renderer = FindObjectOfType<GaussianSplatRenderer>();
        GroundNavigationSurface surface = FindObjectOfType<GroundNavigationSurface>();
        if (Application.isBatchMode && (renderer == null || surface == null))
        {
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (!scene.enabled)
                    continue;
                EditorSceneManager.OpenScene(scene.path);
                renderer = FindObjectOfType<GaussianSplatRenderer>();
                surface = FindObjectOfType<GroundNavigationSurface>();
                if (renderer != null && surface != null)
                    break;
            }
        }

        if (renderer == null || surface == null)
        {
            const string message = "The scene needs both a GaussianSplatRenderer and a GroundNavigationSurface.";
            if (Application.isBatchMode)
                Debug.LogError($"[GaussianVoxelCollision] {message}");
            else
                EditorUtility.DisplayDialog("3DGS Voxel Collision", message, "OK");
            return;
        }

        Generate(renderer, surface, Settings.CreateDefault(), true);
    }

    [MenuItem("3DGS/Vehicle Collision/Clear Generated Collision")]
    static void ClearGeneratedCollisionMenu()
    {
        GroundNavigationSurface surface = FindObjectOfType<GroundNavigationSurface>();
        if (surface == null)
        {
            EditorUtility.DisplayDialog("3DGS Voxel Collision", "No GroundNavigationSurface was found in the scene.", "OK");
            return;
        }

        if (ClearGeneratedCollision(surface))
            EditorSceneManager.MarkSceneDirty(surface.gameObject.scene);
    }

    void OnEnable()
    {
        if (gaussianRenderer == null)
            gaussianRenderer = FindObjectOfType<GaussianSplatRenderer>();
        if (navigationSurface == null)
            navigationSurface = FindObjectOfType<GroundNavigationSurface>();
    }

    void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        EditorGUILayout.LabelField("Source", EditorStyles.boldLabel);
        gaussianRenderer = (GaussianSplatRenderer)EditorGUILayout.ObjectField("Gaussian Renderer", gaussianRenderer, typeof(GaussianSplatRenderer), true);
        navigationSurface = (GroundNavigationSurface)EditorGUILayout.ObjectField("Navigation Surface", navigationSurface, typeof(GroundNavigationSurface), true);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Substation Obstacle Extraction", EditorStyles.boldLabel);
        settings.voxelSize = EditorGUILayout.FloatField("Footprint Cell Size (m)", settings.voxelSize);
        settings.collisionBaseHeight = EditorGUILayout.FloatField("Collision Base Height", settings.collisionBaseHeight);
        settings.evidenceMinimumHeight = EditorGUILayout.FloatField("Ignore Evidence Below", settings.evidenceMinimumHeight);
        settings.maximumHeight = EditorGUILayout.FloatField("Maximum Evidence Height", settings.maximumHeight);
        settings.minimumVerticalSpan = EditorGUILayout.FloatField("Minimum Vertical Span", settings.minimumVerticalSpan);
        settings.maximumLowestEvidenceHeight = EditorGUILayout.FloatField("Maximum Base Gap", settings.maximumLowestEvidenceHeight);
        settings.minimumOccupiedLayers = EditorGUILayout.IntField("Minimum Vertical Layers", settings.minimumOccupiedLayers);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Gaussian Evidence", EditorStyles.boldLabel);
        settings.opacityThreshold = EditorGUILayout.Slider("Opacity Threshold", settings.opacityThreshold, 0f, 1f);
        settings.minimumSplatsPerVoxel = EditorGUILayout.IntField("Minimum Splats / Cell", settings.minimumSplatsPerVoxel);
        settings.minimumWeightPerVoxel = EditorGUILayout.FloatField("Minimum Weight / Cell", settings.minimumWeightPerVoxel);
        settings.radiusMultiplier = EditorGUILayout.FloatField("Horizontal Radius Multiplier", settings.radiusMultiplier);
        settings.maximumGaussianRadius = EditorGUILayout.FloatField("Maximum Horizontal Radius", settings.maximumGaussianRadius);
        settings.horizontalDilationIterations = EditorGUILayout.IntSlider("Horizontal Padding Cells", settings.horizontalDilationIterations, 0, 2);
        settings.vehicleSpawnClearance = EditorGUILayout.FloatField("Vehicle Spawn Clearance", settings.vehicleSpawnClearance);
        settings.maximumColliderCount = EditorGUILayout.IntField("Maximum Colliders", settings.maximumColliderCount);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Scene Integration", EditorStyles.boldLabel);
        settings.obstacleLayerName = EditorGUILayout.TextField("Obstacle Layer", settings.obstacleLayerName);
        settings.configureVehicles = EditorGUILayout.Toggle("Configure Vehicles", settings.configureVehicles);

        DrawGridEstimate();

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(gaussianRenderer == null || navigationSurface == null || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("Generate Grounded Obstacle Colliders", GUILayout.Height(34f)))
                Generate(gaussianRenderer, navigationSurface, settings, settings.configureVehicles);
        }

        using (new EditorGUI.DisabledScope(navigationSurface == null || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("Clear Generated Collision"))
            {
                if (ClearGeneratedCollision(navigationSurface))
                    EditorSceneManager.MarkSceneDirty(navigationSurface.gameObject.scene);
            }
        }

        EditorGUILayout.EndScrollView();
    }

    void DrawGridEstimate()
    {
        if (navigationSurface == null || settings.voxelSize <= 0f || settings.maximumHeight <= settings.collisionBaseHeight)
            return;

        int sizeX = Mathf.CeilToInt(navigationSurface.width / settings.voxelSize);
        int sizeY = Mathf.CeilToInt((settings.maximumHeight - settings.collisionBaseHeight) / settings.voxelSize);
        int sizeZ = Mathf.CeilToInt(navigationSurface.length / settings.voxelSize);
        long cellCount = (long)sizeX * sizeY * sizeZ;
        EditorGUILayout.HelpBox(
            $"Grid: {sizeX} x {sizeY} x {sizeZ} = {cellCount:N0} cells. A footprint becomes an obstacle only when it has near-ground evidence across multiple vertical layers; accepted columns are filled down to the collision base.",
            MessageType.Info);
    }

    static void Generate(GaussianSplatRenderer renderer, GroundNavigationSurface surface, Settings requestedSettings, bool configureVehicles)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("3DGS Voxel Collision", "Generate collision in Edit Mode.", "OK");
            return;
        }

        try
        {
            Settings validatedSettings = requestedSettings.Validated();
            List<VoxelBox> boxes = BuildVoxelBoxes(renderer, surface, validatedSettings);
            if (boxes.Count == 0)
                throw new InvalidOperationException("No grounded obstacle columns were detected. Lower the evidence thresholds or reduce the required vertical span.");

            int obstacleLayer = EnsureLayer(validatedSettings.obstacleLayerName);
            CreateCollisionObject(surface, boxes, validatedSettings.voxelSize, validatedSettings.collisionBaseHeight, obstacleLayer);
            if (configureVehicles)
                ConfigureVehicles(obstacleLayer);

            EditorSceneManager.MarkSceneDirty(surface.gameObject.scene);
            Debug.Log($"[GaussianVoxelCollision] Generated {boxes.Count:N0} grounded obstacle BoxColliders from {renderer.asset.splatCount:N0} Gaussians on layer '{validatedSettings.obstacleLayerName}'.");
        }
        catch (OperationCanceledException)
        {
            Debug.Log("[GaussianVoxelCollision] Generation canceled.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("3DGS Voxel Collision", exception.Message, "OK");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    static List<VoxelBox> BuildVoxelBoxes(GaussianSplatRenderer renderer, GroundNavigationSurface surface, Settings settings)
    {
        if (renderer == null || renderer.asset == null)
            throw new InvalidOperationException("Select a Gaussian renderer with a valid asset.");
        if (surface == null)
            throw new InvalidOperationException("Select a navigation surface.");

        int sizeX = Mathf.CeilToInt(surface.width / settings.voxelSize);
        int sizeY = Mathf.CeilToInt((settings.maximumHeight - settings.collisionBaseHeight) / settings.voxelSize);
        int sizeZ = Mathf.CeilToInt(surface.length / settings.voxelSize);
        long cellCountLong = (long)sizeX * sizeY * sizeZ;
        if (cellCountLong <= 0 || cellCountLong > 20_000_000)
            throw new InvalidOperationException($"Voxel grid contains {cellCountLong:N0} cells. Increase voxel size or reduce the height range (limit: 20,000,000).");

        int cellCount = (int)cellCountLong;
        var weights = new float[cellCount];
        var samples = new ushort[cellCount];
        var decoder = new GaussianSplatCpuDecoder(renderer.asset);
        Vector3 origin = new Vector3(-surface.width * 0.5f, settings.collisionBaseHeight, -surface.length * 0.5f);
        Transform rendererTransform = renderer.transform;
        Transform surfaceTransform = surface.transform;

        for (int i = 0; i < decoder.Count; ++i)
        {
            if ((i & 16383) == 0 && EditorUtility.DisplayCancelableProgressBar(
                    "3DGS Voxel Collision",
                    $"Voxelizing Gaussian {i:N0} / {decoder.Count:N0}",
                    (float)i / decoder.Count))
                throw new OperationCanceledException();

            decoder.Decode(i, out Vector3 gaussianPosition, out Vector3 gaussianScale, out Quaternion gaussianRotation, out float opacity);
            float effectiveOpacity = Mathf.Clamp01(opacity * renderer.m_OpacityScale);
            if (effectiveOpacity < settings.opacityThreshold || !IsFinite(gaussianPosition) || !IsFinite(gaussianScale))
                continue;

            Vector3 worldPosition = rendererTransform.TransformPoint(gaussianPosition);
            Vector3 center = surfaceTransform.InverseTransformPoint(worldPosition);
            if (center.y < settings.evidenceMinimumHeight || center.y > settings.maximumHeight)
                continue;

            Vector3 extents = CalculateSurfaceExtents(
                rendererTransform,
                surfaceTransform,
                gaussianRotation,
                gaussianScale,
                renderer.m_SplatScale * settings.radiusMultiplier,
                settings.maximumGaussianRadius);

            float minimumX = center.x - extents.x;
            float maximumX = center.x + extents.x;
            float minimumZ = center.z - extents.z;
            float maximumZ = center.z + extents.z;
            if (maximumX < origin.x || minimumX > origin.x + surface.width ||
                maximumZ < origin.z || minimumZ > origin.z + surface.length)
                continue;

            int minX = Mathf.Clamp(Mathf.FloorToInt((minimumX - origin.x) / settings.voxelSize), 0, sizeX - 1);
            int maxX = Mathf.Clamp(Mathf.FloorToInt((maximumX - origin.x) / settings.voxelSize), 0, sizeX - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt((center.y - origin.y) / settings.voxelSize), 0, sizeY - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt((minimumZ - origin.z) / settings.voxelSize), 0, sizeZ - 1);
            int maxZ = Mathf.Clamp(Mathf.FloorToInt((maximumZ - origin.z) / settings.voxelSize), 0, sizeZ - 1);

            for (int z = minZ; z <= maxZ; ++z)
            for (int x = minX; x <= maxX; ++x)
            {
                int voxelIndex = IndexOf(x, y, z, sizeX, sizeZ);
                weights[voxelIndex] += effectiveOpacity;
                if (samples[voxelIndex] < ushort.MaxValue)
                    samples[voxelIndex]++;
            }
        }

        var evidence = new bool[cellCount];
        for (int i = 0; i < cellCount; ++i)
            evidence[i] = samples[i] >= settings.minimumSplatsPerVoxel && weights[i] >= settings.minimumWeightPerVoxel;

        int[] obstacleTops = ClassifyGroundedObstacleColumns(evidence, sizeX, sizeY, sizeZ, settings);
        for (int i = 0; i < settings.horizontalDilationIterations; ++i)
            obstacleTops = DilateObstacleFootprints(obstacleTops, sizeX, sizeZ);
        ClearVehicleSpawnAreas(obstacleTops, sizeX, sizeZ, origin, surface, settings);
        bool[] occupied = FillObstacleColumns(obstacleTops, sizeX, sizeY, sizeZ);

        EditorUtility.DisplayProgressBar("3DGS Voxel Collision", "Merging grounded obstacle columns into BoxColliders", 0.98f);
        return MergeVoxels(occupied, sizeX, sizeY, sizeZ, settings.maximumColliderCount);
    }

    static Vector3 CalculateSurfaceExtents(Transform rendererTransform, Transform surfaceTransform,
        Quaternion rotation, Vector3 scale, float scaleMultiplier, float maximumRadius)
    {
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)) * scaleMultiplier;

        Vector3 axisX = surfaceTransform.InverseTransformVector(rendererTransform.TransformVector(rotation * (Vector3.right * scale.x)));
        Vector3 axisY = surfaceTransform.InverseTransformVector(rendererTransform.TransformVector(rotation * (Vector3.up * scale.y)));
        Vector3 axisZ = surfaceTransform.InverseTransformVector(rendererTransform.TransformVector(rotation * (Vector3.forward * scale.z)));
        Vector3 extents = Abs(axisX) + Abs(axisY) + Abs(axisZ);
        return new Vector3(
            Mathf.Min(extents.x, maximumRadius),
            Mathf.Min(extents.y, maximumRadius),
            Mathf.Min(extents.z, maximumRadius));
    }

    static int[] ClassifyGroundedObstacleColumns(bool[] evidence, int sizeX, int sizeY, int sizeZ, Settings settings)
    {
        var obstacleTops = new int[sizeX * sizeZ];
        Array.Fill(obstacleTops, -1);

        for (int z = 0; z < sizeZ; ++z)
        for (int x = 0; x < sizeX; ++x)
        {
            int lowestLayer = -1;
            int highestLayer = -1;
            int occupiedLayers = 0;

            for (int y = 0; y < sizeY; ++y)
            {
                if (!evidence[IndexOf(x, y, z, sizeX, sizeZ)])
                    continue;

                if (lowestLayer < 0)
                    lowestLayer = y;
                highestLayer = y;
                occupiedLayers++;
            }

            if (occupiedLayers < settings.minimumOccupiedLayers)
                continue;

            float lowestEvidenceHeight = settings.collisionBaseHeight + (lowestLayer + 0.5f) * settings.voxelSize;
            float verticalSpan = (highestLayer - lowestLayer + 1) * settings.voxelSize;
            if (lowestEvidenceHeight > settings.maximumLowestEvidenceHeight || verticalSpan < settings.minimumVerticalSpan)
                continue;

            obstacleTops[z * sizeX + x] = Mathf.Min(sizeY - 1, highestLayer + 1);
        }

        return obstacleTops;
    }

    static int[] DilateObstacleFootprints(int[] source, int sizeX, int sizeZ)
    {
        var result = (int[])source.Clone();
        for (int z = 0; z < sizeZ; ++z)
        for (int x = 0; x < sizeX; ++x)
        {
            int topLayer = source[z * sizeX + x];
            if (topLayer < 0)
                continue;

            for (int offsetZ = -1; offsetZ <= 1; ++offsetZ)
            for (int offsetX = -1; offsetX <= 1; ++offsetX)
            {
                int neighborX = x + offsetX;
                int neighborZ = z + offsetZ;
                if (neighborX < 0 || neighborX >= sizeX || neighborZ < 0 || neighborZ >= sizeZ)
                    continue;

                int neighborIndex = neighborZ * sizeX + neighborX;
                result[neighborIndex] = Mathf.Max(result[neighborIndex], topLayer);
            }
        }
        return result;
    }

    static void ClearVehicleSpawnAreas(int[] obstacleTops, int sizeX, int sizeZ, Vector3 origin,
        GroundNavigationSurface surface, Settings settings)
    {
        if (settings.vehicleSpawnClearance <= 0f)
            return;

        int radiusInCells = Mathf.CeilToInt(settings.vehicleSpawnClearance / settings.voxelSize);
        float clearanceSquared = settings.vehicleSpawnClearance * settings.vehicleSpawnClearance;
        SimpleVehicleController[] vehicles = FindObjectsOfType<SimpleVehicleController>();
        foreach (SimpleVehicleController vehicle in vehicles)
        {
            Vector3 localPosition = surface.transform.InverseTransformPoint(vehicle.transform.position);
            int centerX = Mathf.FloorToInt((localPosition.x - origin.x) / settings.voxelSize);
            int centerZ = Mathf.FloorToInt((localPosition.z - origin.z) / settings.voxelSize);

            for (int z = centerZ - radiusInCells; z <= centerZ + radiusInCells; ++z)
            for (int x = centerX - radiusInCells; x <= centerX + radiusInCells; ++x)
            {
                if (x < 0 || x >= sizeX || z < 0 || z >= sizeZ)
                    continue;

                float cellCenterX = origin.x + (x + 0.5f) * settings.voxelSize;
                float cellCenterZ = origin.z + (z + 0.5f) * settings.voxelSize;
                float deltaX = cellCenterX - localPosition.x;
                float deltaZ = cellCenterZ - localPosition.z;
                if (deltaX * deltaX + deltaZ * deltaZ <= clearanceSquared)
                    obstacleTops[z * sizeX + x] = -1;
            }
        }
    }

    static bool[] FillObstacleColumns(int[] obstacleTops, int sizeX, int sizeY, int sizeZ)
    {
        var occupied = new bool[sizeX * sizeY * sizeZ];
        for (int z = 0; z < sizeZ; ++z)
        for (int x = 0; x < sizeX; ++x)
        {
            int topLayer = obstacleTops[z * sizeX + x];
            if (topLayer < 0)
                continue;

            for (int y = 0; y <= topLayer; ++y)
                occupied[IndexOf(x, y, z, sizeX, sizeZ)] = true;
        }
        return occupied;
    }

    static List<VoxelBox> MergeVoxels(bool[] occupied, int sizeX, int sizeY, int sizeZ, int maximumColliderCount)
    {
        var consumed = new bool[occupied.Length];
        var boxes = new List<VoxelBox>();

        for (int y = 0; y < sizeY; ++y)
        for (int z = 0; z < sizeZ; ++z)
        for (int x = 0; x < sizeX; ++x)
        {
            int startIndex = IndexOf(x, y, z, sizeX, sizeZ);
            if (!occupied[startIndex] || consumed[startIndex])
                continue;

            int width = 1;
            while (x + width < sizeX && IsAvailable(x + width, y, z, occupied, consumed, sizeX, sizeZ))
                width++;

            int depth = 1;
            while (z + depth < sizeZ && CanExpandDepth(x, y, z + depth, width, occupied, consumed, sizeX, sizeZ))
                depth++;

            int height = 1;
            while (y + height < sizeY && CanExpandHeight(x, y + height, z, width, depth, occupied, consumed, sizeX, sizeZ))
                height++;

            for (int boxY = y; boxY < y + height; ++boxY)
            for (int boxZ = z; boxZ < z + depth; ++boxZ)
            for (int boxX = x; boxX < x + width; ++boxX)
                consumed[IndexOf(boxX, boxY, boxZ, sizeX, sizeZ)] = true;

            boxes.Add(new VoxelBox(x, y, z, width, height, depth));
            if (boxes.Count > maximumColliderCount)
                throw new InvalidOperationException($"Generated collision needs more than {maximumColliderCount:N0} BoxColliders. Increase voxel size, lower dilation, or raise the collider limit.");
        }

        return boxes;
    }

    static bool CanExpandDepth(int x, int y, int z, int width, bool[] occupied, bool[] consumed, int sizeX, int sizeZ)
    {
        for (int offsetX = 0; offsetX < width; ++offsetX)
            if (!IsAvailable(x + offsetX, y, z, occupied, consumed, sizeX, sizeZ))
                return false;
        return true;
    }

    static bool CanExpandHeight(int x, int y, int z, int width, int depth, bool[] occupied, bool[] consumed, int sizeX, int sizeZ)
    {
        for (int offsetZ = 0; offsetZ < depth; ++offsetZ)
        for (int offsetX = 0; offsetX < width; ++offsetX)
            if (!IsAvailable(x + offsetX, y, z + offsetZ, occupied, consumed, sizeX, sizeZ))
                return false;
        return true;
    }

    static bool IsAvailable(int x, int y, int z, bool[] occupied, bool[] consumed, int sizeX, int sizeZ)
    {
        int index = IndexOf(x, y, z, sizeX, sizeZ);
        return occupied[index] && !consumed[index];
    }

    static void CreateCollisionObject(GroundNavigationSurface surface, List<VoxelBox> boxes, float voxelSize, float collisionBaseHeight, int layer)
    {
        ClearGeneratedCollision(surface);

        var root = new GameObject(GeneratedRootName);
        Undo.RegisterCreatedObjectUndo(root, "Generate 3DGS voxel collision");
        root.transform.SetParent(surface.transform, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;
        root.layer = layer;
        root.isStatic = true;

        Vector3 origin = new Vector3(-surface.width * 0.5f, collisionBaseHeight, -surface.length * 0.5f);
        foreach (VoxelBox box in boxes)
        {
            var collider = root.AddComponent<BoxCollider>();
            Vector3 size = new Vector3(box.width, box.height, box.depth) * voxelSize;
            collider.center = origin + new Vector3(
                (box.x + box.width * 0.5f) * voxelSize,
                (box.y + box.height * 0.5f) * voxelSize,
                (box.z + box.depth * 0.5f) * voxelSize);
            collider.size = size;
        }

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
    }

    static bool ClearGeneratedCollision(GroundNavigationSurface surface)
    {
        Transform existing = surface.transform.Find(GeneratedRootName);
        if (existing == null)
            return false;

        Undo.DestroyObjectImmediate(existing.gameObject);
        return true;
    }

    static void ConfigureVehicles(int obstacleLayer)
    {
        SimpleVehicleController[] vehicles = FindObjectsOfType<SimpleVehicleController>();
        foreach (SimpleVehicleController vehicle in vehicles)
        {
            Undo.RecordObject(vehicle, "Configure vehicle obstacle collision");
            vehicle.obstacleMask = 1 << obstacleLayer;
            EditorUtility.SetDirty(vehicle);
        }
    }

    static int EnsureLayer(string layerName)
    {
        int existingLayer = LayerMask.NameToLayer(layerName);
        if (existingLayer >= 0)
            return existingLayer;

        UnityEngine.Object[] tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tagManagerAssets.Length == 0)
            throw new InvalidOperationException("Could not load ProjectSettings/TagManager.asset.");

        var tagManager = new SerializedObject(tagManagerAssets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; ++i)
        {
            SerializedProperty layer = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(layer.stringValue))
                continue;

            layer.stringValue = layerName;
            tagManager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            return i;
        }

        throw new InvalidOperationException($"No free Unity layer slot is available for '{layerName}'.");
    }

    static int IndexOf(int x, int y, int z, int sizeX, int sizeZ)
    {
        return (y * sizeZ + z) * sizeX + x;
    }

    static Vector3 Abs(Vector3 value)
    {
        return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }

    static bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    [Serializable]
    struct Settings
    {
        public float voxelSize;
        public float collisionBaseHeight;
        public float evidenceMinimumHeight;
        public float maximumHeight;
        public float minimumVerticalSpan;
        public float maximumLowestEvidenceHeight;
        public int minimumOccupiedLayers;
        public float opacityThreshold;
        public int minimumSplatsPerVoxel;
        public float minimumWeightPerVoxel;
        public float radiusMultiplier;
        public float maximumGaussianRadius;
        public int horizontalDilationIterations;
        public float vehicleSpawnClearance;
        public int maximumColliderCount;
        public string obstacleLayerName;
        public bool configureVehicles;

        public static Settings CreateDefault()
        {
            return new Settings
            {
                voxelSize = 0.4f,
                collisionBaseHeight = 0.05f,
                evidenceMinimumHeight = 0.3f,
                maximumHeight = 4f,
                minimumVerticalSpan = 0.8f,
                maximumLowestEvidenceHeight = 1.1f,
                minimumOccupiedLayers = 2,
                opacityThreshold = 0.12f,
                minimumSplatsPerVoxel = 1,
                minimumWeightPerVoxel = 0.2f,
                radiusMultiplier = 1.25f,
                maximumGaussianRadius = 0.65f,
                horizontalDilationIterations = 1,
                vehicleSpawnClearance = 1.5f,
                maximumColliderCount = 5000,
                obstacleLayerName = DefaultObstacleLayerName,
                configureVehicles = true
            };
        }

        public Settings Validated()
        {
            Settings result = this;
            result.voxelSize = Mathf.Max(0.05f, result.voxelSize);
            result.collisionBaseHeight = Mathf.Max(-1f, result.collisionBaseHeight);
            result.evidenceMinimumHeight = Mathf.Max(result.collisionBaseHeight, result.evidenceMinimumHeight);
            if (result.maximumHeight <= result.evidenceMinimumHeight)
                throw new InvalidOperationException("Maximum evidence height must be greater than the ignored ground height.");
            result.minimumVerticalSpan = Mathf.Max(result.voxelSize, result.minimumVerticalSpan);
            result.maximumLowestEvidenceHeight = Mathf.Clamp(
                result.maximumLowestEvidenceHeight,
                result.evidenceMinimumHeight,
                result.maximumHeight);
            result.minimumOccupiedLayers = Mathf.Max(2, result.minimumOccupiedLayers);
            result.opacityThreshold = Mathf.Clamp01(result.opacityThreshold);
            result.minimumSplatsPerVoxel = Mathf.Max(1, result.minimumSplatsPerVoxel);
            result.minimumWeightPerVoxel = Mathf.Max(0f, result.minimumWeightPerVoxel);
            result.radiusMultiplier = Mathf.Max(0.01f, result.radiusMultiplier);
            result.maximumGaussianRadius = Mathf.Max(result.voxelSize * 0.25f, result.maximumGaussianRadius);
            result.horizontalDilationIterations = Mathf.Clamp(result.horizontalDilationIterations, 0, 2);
            result.vehicleSpawnClearance = Mathf.Max(0f, result.vehicleSpawnClearance);
            result.maximumColliderCount = Mathf.Max(1, result.maximumColliderCount);
            if (string.IsNullOrWhiteSpace(result.obstacleLayerName))
                result.obstacleLayerName = DefaultObstacleLayerName;
            return result;
        }
    }

    readonly struct VoxelBox
    {
        public readonly int x;
        public readonly int y;
        public readonly int z;
        public readonly int width;
        public readonly int height;
        public readonly int depth;

        public VoxelBox(int x, int y, int z, int width, int height, int depth)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.width = width;
            this.height = height;
            this.depth = depth;
        }
    }
}
#endif
