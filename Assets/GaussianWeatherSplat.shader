// Splat projection and alpha blending follow the MIT-licensed Gaussian Splatting package.
Shader "Hidden/GaussianExample/WeatherSplatSurface"
{
    SubShader
    {
        CGINCLUDE
        #include "UnityCG.cginc"
        struct SplatViewData { float4 pos; float2 axis1, axis2; uint2 color; };
        StructuredBuffer<SplatViewData> _SplatViewData;
        StructuredBuffer<uint> _OrderBuffer;
        float4 _WeatherTargetSize, _GroundPlane;
        float4x4 _WeatherInverseVP;
        float _GroundHeightTolerance, _ReflectionGroundCutoff;
        struct v2f
        {
            float4 vertex : SV_POSITION;
            float2 pos : TEXCOORD0;
            float2 depthHeight : TEXCOORD1;
            float4 color : COLOR0;
        };
        v2f vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
        {
            SplatViewData view = _SplatViewData[_OrderBuffer[instanceId]];
            v2f o = (v2f)0;
            o.vertex = view.pos;
            if (view.pos.w <= 0) { o.vertex = asfloat(0x7fc00000); return o; }
            o.pos = (float2(vertexId & 1, (vertexId >> 1) & 1) * 2 - 1) * 2;
            o.vertex.xy += (o.pos.x * view.axis1 + o.pos.y * view.axis2) * 2 / _WeatherTargetSize.xy * view.pos.w;
            o.color = float4(f16tof32(view.color.x >> 16), f16tof32(view.color.x),
                f16tof32(view.color.y >> 16), f16tof32(view.color.y));
            float4 world = mul(_WeatherInverseVP, view.pos);
            o.depthHeight = float2(view.pos.w, dot(_GroundPlane, float4(world.xyz / world.w, 1)));
            return o;
        }
        float alphaOf(v2f i)
        {
            float alpha = saturate(exp(-dot(i.pos, i.pos)) * i.color.a);
            clip(alpha - 1.0 / 255.0);
            return alpha;
        }
        float4 depthFrag(v2f i) : SV_Target
        {
            float a = alphaOf(i);
            float h = abs(i.depthHeight.y) / max(_GroundHeightTolerance, 0.01);
            float groundWeight = exp(-h * h * h * h * 2.0);
            return float4(i.depthHeight.x, groundWeight, i.depthHeight.y, 1) * a;
        }
        float4 reflectionFrag(v2f i) : SV_Target
        {
            // Only above-ground splats contribute to the reflected scene.
            // The reconstructed floor is a fuzzy layer of splats. Exclude that
            // layer as well, or its underside hides all reflected equipment.
            clip(i.depthHeight.y - _ReflectionGroundCutoff);
            float a = alphaOf(i);
            return float4(i.color.rgb * a, a);
        }
        ENDCG
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend OneMinusDstAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment depthFrag
            #pragma target 5.0
            #pragma use_dxc
            ENDCG
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend OneMinusDstAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment reflectionFrag
            #pragma target 5.0
            #pragma use_dxc
            ENDCG
        }
    }
}
