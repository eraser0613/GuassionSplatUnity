Shader "GaussianExample/WeatherParticle"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _EdgeSoftness ("Edge Softness", Range(0.01, 1.0)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Cull Off
            Lighting Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _EdgeSoftness;

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float cameraDistance : TEXCOORD1;
            };

            v2f vert(appdata input)
            {
                v2f output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color * _Color;
                output.uv = input.uv;
                output.cameraDistance = length(mul(unity_ObjectToWorld, input.vertex).xyz - _WorldSpaceCameraPos);
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                float radius = length(input.uv * 2.0 - 1.0);
                float footprint = 1.0 - smoothstep(1.0 - _EdgeSoftness, 1.0, radius);
                fixed4 color = input.color;
                // Fade near the lens and at the volume boundary without sampling scene depth.
                float distanceFade = smoothstep(0.8, 2.5, input.cameraDistance)
                    * (1.0 - smoothstep(12.0, 18.0, input.cameraDistance));
                color.a *= footprint * distanceFade;
                return color;
            }
            ENDCG
        }
    }
}
