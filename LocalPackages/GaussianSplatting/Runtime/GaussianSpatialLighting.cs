// SPDX-License-Identifier: MIT
using UnityEngine;
using UnityEngine.Rendering;

namespace GaussianSplatting.Runtime
{
    /// <summary>Optional RGB-only lighting, shared by every view of a renderer.</summary>
    public sealed class GaussianSpatialLighting
    {
        // Refresh immediately before recording each view, including explicit Camera.Render
        // calls. This does not depend on Camera.onPreCull subscription order.
        public System.Action refreshBeforeRender;

        // All RGB values are linear. Ambient.w enables the entire effect.
        public Vector4 ambient = new Vector4(1, 1, 1, 0);
        public Vector4 lightPositionRange;
        public Vector4 lightDirectionOuterCos;
        public Vector4 lightColorInnerCos;

        static readonly int AmbientId = Shader.PropertyToID("_GSSpatialAmbient");
        static readonly int PositionId = Shader.PropertyToID("_GSSpatialLightPositionRange");
        static readonly int DirectionId = Shader.PropertyToID("_GSSpatialLightDirectionOuterCos");
        static readonly int ColorId = Shader.PropertyToID("_GSSpatialLightColorInnerCos");
        static readonly Vector4 Neutral = new Vector4(1, 1, 1, 0);

        public static void Bind(CommandBuffer commands, ComputeShader shader, GaussianSpatialLighting lighting)
        {
            // Bind neutral state as well: the compute shader is shared across renderers.
            commands.SetComputeVectorParam(shader, AmbientId, lighting != null ? lighting.ambient : Neutral);
            commands.SetComputeVectorParam(shader, PositionId, lighting != null ? lighting.lightPositionRange : Vector4.zero);
            commands.SetComputeVectorParam(shader, DirectionId, lighting != null ? lighting.lightDirectionOuterCos : Vector4.zero);
            commands.SetComputeVectorParam(shader, ColorId, lighting != null ? lighting.lightColorInnerCos : Vector4.zero);
        }

        public static void Bind(Material material, GaussianSpatialLighting lighting)
        {
            material.SetVector(AmbientId, lighting != null ? lighting.ambient : Neutral);
            material.SetVector(PositionId, lighting != null ? lighting.lightPositionRange : Vector4.zero);
            material.SetVector(DirectionId, lighting != null ? lighting.lightDirectionOuterCos : Vector4.zero);
            material.SetVector(ColorId, lighting != null ? lighting.lightColorInnerCos : Vector4.zero);
        }
    }
}
