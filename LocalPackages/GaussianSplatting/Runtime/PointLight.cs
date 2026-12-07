using System;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace GaussianSplatting.Runtime
{
#if UNITY_EDITOR
    [CustomEditor(typeof(PointLight))]
    public class PointLightEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            PointLight pl = (PointLight)target;
            if (GUILayout.Button("Init"))
                pl.Init();
            if (GUILayout.Button("Capture Shadow Cubemap"))
                pl.CaptureShadowCubemap();
        }
    }
#endif

    [ExecuteAlways]
    public class PointLight : MonoBehaviour
    {
        [Header("Components")]
        [HideInInspector] public Light lightSrc;
        [HideInInspector] public Camera shadowCamera;
        [HideInInspector] public RenderTexture shadowCubemap;
        [HideInInspector] public CubemapFace currentFace;

        public bool LightSwitch = true;

        public struct PointLightData
        {
            public Vector3 pos;
            public float intensity;
            public Vector3 color;
            public float range;
            public Vector3 direction;
            public float spotAngle;     // outer cone half-angle in degrees
            public float spotInnerRatio; // inner/outer ratio, 0~1
        }

        private Vector3 lastPos = new Vector3(-114f, 514f, 1919f);

        private void UpdatePLD()
        {
        }

        void InitCubemap()
        {
            if (shadowCubemap != null)
                shadowCubemap.Release();

            shadowCubemap = new RenderTexture(512, 512, 24);
            shadowCubemap.name = "Shadow Cubemap";
            shadowCubemap.dimension = TextureDimension.Cube;
            shadowCubemap.volumeDepth = 6;
            shadowCubemap.format = RenderTextureFormat.ARGBHalf;
            shadowCubemap.useMipMap = false;
            shadowCubemap.autoGenerateMips = false;
            shadowCubemap.Create();
        }

        public void Init()
        {
            if (!GetComponent<Light>())
                gameObject.AddComponent<Light>();
            lightSrc = GetComponent<Light>();
            lightSrc.type = LightType.Spot;
            lightSrc.range = 35f;
            lightSrc.intensity = 15f;
            lightSrc.spotAngle = 40f;

            if (!GetComponent<Camera>())
                gameObject.AddComponent<Camera>();
            shadowCamera = GetComponent<Camera>();
            shadowCamera.fieldOfView = 90f;
            shadowCamera.aspect = 1f;
            shadowCamera.nearClipPlane = 0.01f;
            shadowCamera.farClipPlane = 1000f;
            shadowCamera.enabled = false; // only render manually for cubemap capture

            InitCubemap();
        }

        private void OnEnable()
        {
            Init();
        }

        private void Update()
        {
            if (!LightSwitch)
                return;

            float dist = Vector3.Distance(transform.position, lastPos);
            if (dist > 0.5f)
            {
                CaptureShadowCubemap();
                lastPos = transform.position;
            }
        }

        Quaternion GetCubemapFaceRotation(CubemapFace face)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return Quaternion.LookRotation(Vector3.right, Vector3.down);
                case CubemapFace.NegativeX: return Quaternion.LookRotation(Vector3.left, Vector3.down);
                case CubemapFace.PositiveY: return Quaternion.LookRotation(Vector3.up, Vector3.forward);
                case CubemapFace.NegativeY: return Quaternion.LookRotation(Vector3.down, Vector3.back);
                case CubemapFace.PositiveZ: return Quaternion.LookRotation(Vector3.forward, Vector3.down);
                case CubemapFace.NegativeZ: return Quaternion.LookRotation(Vector3.back, Vector3.down);
                default: return Quaternion.identity;
            }
        }

        public void CaptureShadowCubemap()
        {
            shadowCamera.RenderToCubemap(shadowCubemap);
        }

        public PointLightData GetData()
        {
            return new PointLightData
            {
                pos = transform.position,
                intensity = lightSrc ? lightSrc.intensity : 15f,
                color = lightSrc ? new Vector3(lightSrc.color.r, lightSrc.color.g, lightSrc.color.b) : Vector3.one,
                range = lightSrc ? lightSrc.range : 35f,
                direction = transform.forward,
                spotAngle = 40f,
                spotInnerRatio = 0.4f
            };
        }
    }
}
