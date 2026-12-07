#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class Go2VisualTools
{
    const string ModelPath = "Assets/ThirdParty/UnitreeGo2/Go2Standing.go2mesh";
    const string RunningKey = "Go2VisualTools.Checks";
    static double deadline;
    static int lastFrame;
    static SimpleVehicleController vehicle;
    static Vector3 startPosition;
    static Quaternion startRotation;
    static string output;

    static Go2VisualTools()
    {
        if (!SessionState.GetBool(RunningKey, false)) return;
        deadline = EditorApplication.timeSinceStartup + 180;
        EditorApplication.update += Check;
    }

    [MenuItem("3DGS/Go2/Apply Static Go2 Visual")]
    public static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport);
        var visual = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        Require(visual != null && visual.GetComponent<MeshRenderer>() != null, "Official Go2 mesh imported");
        var scene = EditorSceneManager.OpenScene("Assets/GSTestScene.unity");
        var controller = Object.FindObjectOfType<SimpleVehicleController>();
        Require(controller != null, "Existing inspection controller found");
        controller.visualPrefab = visual;
        // Retain the existing ride height above the navigation plane. The captured
        // Gaussian floor has thickness; lowering the visual would bury its feet.
        controller.visualLocalOffset = Vector3.zero;
        controller.createSimpleVisual = false;
        controller.gameObject.name = "Go2InspectionRobot";
        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Go2Visual] Static model assigned; movement, collision, camera and lighting settings preserved.");
    }

    [MenuItem("3DGS/Go2/Check Visual and Navigation")]
    public static void RunChecks()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/GSTestScene.unity");
        SessionState.SetBool(RunningKey, true);
        deadline = EditorApplication.timeSinceStartup + 180;
        lastFrame = 0;
        EditorApplication.update -= Check;
        EditorApplication.update += Check;
        EditorApplication.EnterPlaymode();
    }

    public static void SetupAndRunChecks()
    {
        Setup();
        RunChecks();
    }

    static void Check()
    {
        if (!SessionState.GetBool(RunningKey, false)) { EditorApplication.update -= Check; return; }
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new TimeoutException("Go2 checks timed out")); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < 12 || Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        try
        {
            vehicle = Object.FindObjectOfType<SimpleVehicleController>();
            Transform visual = vehicle.transform.Find("VehicleVisual");
            Require(visual != null && visual.GetComponent<MeshFilter>() != null, "Static Go2 visual is instantiated");
            Require(visual.GetComponentsInChildren<Animator>().Length == 0 && visual.GetComponentsInChildren<Animation>().Length == 0
                && visual.GetComponentsInChildren<Collider>().Length == 0 && visual.GetComponentsInChildren<Rigidbody>().Length == 0,
                "Visual adds no animation or physics components");
            Mesh mesh = visual.GetComponent<MeshFilter>().sharedMesh;
            Require(mesh.bounds.size.z > 0.6f && mesh.bounds.size.z < 0.9f && mesh.bounds.size.y > 0.35f && mesh.bounds.size.y < 0.65f,
                "Go2 has plausible real-world standing dimensions: " + mesh.bounds.size);
            Vector3 sole = visual.TransformPoint(new Vector3(0, mesh.bounds.min.y, 0));
            Require(Mathf.Abs(Vector3.Dot(sole - vehicle.navigationSurface.ProjectPoint(sole), vehicle.navigationSurface.Normal)
                - vehicle.rideHeight) < 0.002f, "Visual preserves existing ground clearance on the tilted navigation plane");
            Require(vehicle.collisionBoxSize == new Vector3(1, 0.7f, 1.8f) && vehicle.rideHeight == 0.2f
                && vehicle.maxForwardSpeed == 8 && vehicle.maxReverseSpeed == 3 && vehicle.steeringDegreesPerSecond == 75,
                "Existing movement and collision settings preserved");
            Require(vehicle.CameraMount.localPosition == new Vector3(0, 0.95f, 0.35f), "Inspection camera mount preserved");
            startPosition = vehicle.transform.position;
            startRotation = vehicle.transform.rotation;
            Invoke("UpdateSpeed", 1f, false, 0.25f);
            Require(Mathf.Abs(vehicle.SignedSpeed - 1f) < 0.0001f, "Forward acceleration still works");
            Invoke("MoveAlongSurface", 0.05f);
            Require(Vector3.Distance(startPosition, vehicle.transform.position) > 0.001f, "Existing controller moves the Go2 visual");
            Invoke("UpdateHeading", 1f, 0.2f);
            Require(Quaternion.Angle(startRotation, vehicle.transform.rotation) > 0.1f, "Existing steering rotates the Go2");
            Invoke("UpdateSpeed", 0f, true, 1f);
            Require(vehicle.SignedSpeed == 0, "Braking still stops movement");
            vehicle.ResetVehicle();
            Require(Vector3.Distance(startPosition, vehicle.transform.position) < 0.001f
                && Quaternion.Angle(startRotation, vehicle.transform.rotation) < 0.01f, "Reset restores the inspection spawn pose");
            output = Path.GetFullPath("Captures/Go2");
            Directory.CreateDirectory(output);
            CaptureViews(visual);
            var navigation = Object.FindObjectOfType<VehicleNavigationUI>();
            Require(navigation.onboardCamera != null && navigation.trajectoryRecorder != null, "Inspection feed and trajectory recorder remain connected");
            Capture(navigation.onboardCamera, "inspection-camera");
            Finish(null);
        }
        catch (Exception error) { Finish(error); }
    }

    static void Invoke(string method, params object[] arguments) => typeof(SimpleVehicleController)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(vehicle, arguments);

    static void CaptureViews(Transform visual)
    {
        var cameraObject = new GameObject("Go2 Check Camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.nearClipPlane = 0.02f;
        camera.farClipPlane = 1000;
        camera.fieldOfView = 42;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.065f, 0.08f, 0.105f);
        Vector3 center = visual.TransformPoint(visual.GetComponent<MeshFilter>().sharedMesh.bounds.center);
        var splats = Object.FindObjectsOfType<GaussianSplatting.Runtime.GaussianSplatRenderer>();
        bool[] states = splats.Select(s => s.enabled).ToArray();
        var lightObject = new GameObject("Go2 Check Light");
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.8f;
        light.transform.rotation = vehicle.transform.rotation * Quaternion.Euler(40, -35, 0);
        try
        {
            foreach (var splat in splats) splat.enabled = false;
            camera.transform.position = center + vehicle.transform.TransformDirection(new Vector3(1.05f, 0.65f, 1.5f));
            camera.transform.LookAt(center, vehicle.navigationSurface.Normal);
            Capture(camera, "go2-front-three-quarter");
            camera.transform.position = center + vehicle.transform.TransformDirection(new Vector3(1.65f, 0.35f, -0.1f));
            camera.transform.LookAt(center, vehicle.navigationSurface.Normal);
            Capture(camera, "go2-side");
            for (int i = 0; i < splats.Length; i++) splats[i].enabled = states[i];
            light.enabled = false;
            camera.transform.position = center + vehicle.transform.TransformDirection(new Vector3(1.3f, 1.05f, 2.3f));
            camera.transform.LookAt(center, vehicle.navigationSurface.Normal);
            Capture(camera, "go2-in-scene");
        }
        finally
        {
            for (int i = 0; i < splats.Length; i++) splats[i].enabled = states[i];
            Object.Destroy(cameraObject);
            Object.Destroy(lightObject);
        }
    }

    static void Capture(Camera camera, string name)
    {
        var previous = camera.targetTexture;
        var active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1280, 800, 24, RenderTextureFormat.ARGB32);
        var image = new Texture2D(1280, 800, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previous;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
        }
    }

    static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("[Go2Visual] FAIL: " + message);
        Debug.Log("[Go2Visual] PASS: " + message);
    }

    static void Finish(Exception error)
    {
        SessionState.SetBool(RunningKey, false);
        EditorApplication.update -= Check;
        if (error != null) Debug.LogException(error);
        else Debug.Log("[Go2Visual] ALL CHECKS PASSED. Captures: " + output);
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
#endif
