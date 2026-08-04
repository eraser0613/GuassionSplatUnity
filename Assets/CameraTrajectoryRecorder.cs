using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class CameraTrajectoryRecorder : MonoBehaviour
{
    [Serializable]
    public class Frame
    {
        public int frame;
        public float time;
        public float[] position;
        public float[] rotation;
        public float[] forward;
        public float[] up;
        public float[] right;
        public float fov;
        public float near;
        public float far;
        public float[] worldToCamera;
        public float[] projection;
    }

    [Serializable]
    public class Recording
    {
        public int width;
        public int height;
        public float fps;
        public List<Frame> frames = new List<Frame>();
    }

    public Camera targetCamera;
    [Min(1)] public int exportWidth = 1600;
    [Min(1)] public int exportHeight = 1200;
    [Min(0.1f)] public float recordFps = 5f;

    public bool IsRecording => isRecording;
    public int FrameCount => recording.frames.Count;
    public Recording CurrentRecording => recording;

    private readonly Recording recording = new Recording();
    private bool isRecording;
    private float nextSampleTime;
    private float startTime;

    void Awake()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;
    }

    void Update()
    {
        if (!isRecording || targetCamera == null)
            return;

        if (Time.time + 0.0001f < nextSampleTime)
            return;

        SampleFrame(Time.time - startTime);
        nextSampleTime += 1f / Mathf.Max(recordFps, 1f);
    }

    public void StartRecording()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;
        if (targetCamera == null)
        {
            isRecording = false;
            Debug.LogError("[CameraTrajectoryRecorder] No target camera is available.");
            return;
        }

        exportWidth = Mathf.Max(1, exportWidth);
        exportHeight = Mathf.Max(1, exportHeight);
        recordFps = Mathf.Max(0.1f, recordFps);
        recording.width = exportWidth;
        recording.height = exportHeight;
        recording.fps = recordFps;
        recording.frames.Clear();
        isRecording = true;
        startTime = Time.time;
        nextSampleTime = Time.time;
    }

    public void StopRecording()
    {
        isRecording = false;
    }

    void OnDisable()
    {
        StopRecording();
    }

    public string SaveRecording(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"trajectory_{DateTime.Now:yyyyMMdd_HHmmss}.json");
        File.WriteAllText(path, JsonUtility.ToJson(recording, true));
        return path;
    }

    private void SampleFrame(float elapsed)
    {
        Transform tr = targetCamera.transform;
        recording.frames.Add(new Frame
        {
            frame = recording.frames.Count,
            time = elapsed,
            position = ToArray(tr.position),
            rotation = ToArray(tr.rotation),
            forward = ToArray(tr.forward),
            up = ToArray(tr.up),
            right = ToArray(tr.right),
            fov = targetCamera.fieldOfView,
            near = targetCamera.nearClipPlane,
            far = targetCamera.farClipPlane,
            worldToCamera = ToArray(targetCamera.worldToCameraMatrix),
            projection = ToArray(targetCamera.projectionMatrix)
        });
    }

    public static Recording LoadRecording(string path)
    {
        return JsonUtility.FromJson<Recording>(File.ReadAllText(path));
    }

    public static void ApplyFrame(Camera camera, Frame frame)
    {
        camera.transform.SetPositionAndRotation(
            new Vector3(frame.position[0], frame.position[1], frame.position[2]),
            new Quaternion(frame.rotation[0], frame.rotation[1], frame.rotation[2], frame.rotation[3]));
        camera.fieldOfView = frame.fov;
        camera.nearClipPlane = frame.near;
        camera.farClipPlane = frame.far;
    }

    private static float[] ToArray(Vector3 v) => new[] { v.x, v.y, v.z };
    private static float[] ToArray(Quaternion q) => new[] { q.x, q.y, q.z, q.w };

    private static float[] ToArray(Matrix4x4 m)
    {
        return new[]
        {
            m.m00, m.m01, m.m02, m.m03,
            m.m10, m.m11, m.m12, m.m13,
            m.m20, m.m21, m.m22, m.m23,
            m.m30, m.m31, m.m32, m.m33
        };
    }
}
