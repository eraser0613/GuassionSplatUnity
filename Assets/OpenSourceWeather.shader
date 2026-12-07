// Adapted from XJINE's snow.shader (BSD-3-Clause) and rngtm's Rain.shader (MIT).
// Full licenses and pinned upstream sources: ThirdParty/OpenSourceWeather/README.md.
Shader "GaussianExample/OpenSourceWeather"
{
    Properties
    {
        _SnowTex ("Snowflake", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _SnowTex;
            float3 _Center, _HalfSize;
            float4x4 _SceneToWorld;
            float3 _CameraRight, _CameraUp, _RainSide;
            float _Snow, _WeatherTime;
            float4 _WeatherGroundPlane;
            sampler2D _GroundWeatherDepth;
            float _GroundWeatherDepthEnabled;
            float4 _CameraTargetTexture_TexelSize;
            float4 _GroundWeatherDepthSize;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 variation : TEXCOORD1;
            };
            struct v2f
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fade : TEXCOORD1;
                float variation : TEXCOORD2;
                float eyeDepth : TEXCOORD3;
            };

            // rngtm: repeatable per-drop speed variation in the vertex shader.
            float nhash11(float n)
            {
                return frac(sin(n) * 43758.5453);
            }

            v2f vert(appdata input)
            {
                float seed = input.variation.x;
                float phase = seed * 6.2831853;
                float speedVariation = nhash11(seed * 512.0);
                float speed = lerp(lerp(16.0, 22.0, speedVariation),
                    lerp(0.8, 1.8, speedVariation), _Snow);
                float3 mv = input.vertex.xyz;
                mv.y -= _WeatherTime * speed;
                mv.x += _WeatherTime * lerp(0.7, 0.3, _Snow);
                mv.z += _WeatherTime * lerp(0.2, 0.12, _Snow);
                // Independent, continuous snow drift; vary phase per flake.
                mv.x += _Snow * sin(_WeatherTime * 0.65 + phase) * 0.55;
                mv.z += _Snow * cos(_WeatherTime * 0.43 + phase * 2.0) * 0.4;

                // XJINE: wrap world-anchored particles into a camera-local volume.
                float3 trip = floor(((_Center - mv) / _HalfSize + 1.0) * 0.5);
                mv += trip * (_HalfSize * 2.0);
                float3 worldCenter = mul(_SceneToWorld, float4(mv, 1.0)).xyz;
                float3 down = mul((float3x3)_SceneToWorld, float3(0, -1, 0));
                float2 corner = input.uv - 0.5;

                float width = lerp(0.013, 0.025, input.variation.y);
                float rainLength = lerp(0.18, 0.42, seed);
                float3 rainOffset = _RainSide * corner.x * width + down * corner.y * rainLength;
                float angle = phase + _WeatherTime * lerp(-0.7, 0.7, seed);
                float sine, cosine;
                sincos(angle, sine, cosine);
                float2 rotated = float2(corner.x * cosine - corner.y * sine,
                    corner.x * sine + corner.y * cosine);
                float snowSize = lerp(0.045, 0.14, input.variation.y);
                float3 snowOffset = (_CameraRight * rotated.x + _CameraUp * rotated.y) * snowSize;

                v2f output;
                output.position = mul(UNITY_MATRIX_VP,
                    float4(worldCenter + lerp(rainOffset, snowOffset, _Snow), 1.0));
                output.uv = input.uv;
                output.variation = seed;
                output.eyeDepth = -mul(UNITY_MATRIX_V, float4(worldCenter, 1)).z;
                float distanceToCamera = length(worldCenter - _WorldSpaceCameraPos);
                float3 boundary = abs((mv - _Center) / _HalfSize);
                float edge = max(boundary.x, max(boundary.y, boundary.z));
                output.fade = smoothstep(0.6, 2.0, distanceToCamera)
                    * (1.0 - smoothstep(10.0, 17.0, distanceToCamera))
                    * (1.0 - smoothstep(0.78, 1.0, edge));
                if (dot(_WeatherGroundPlane.xyz, _WeatherGroundPlane.xyz) > 0.5)
                    output.fade *= smoothstep(0.0, 0.15, dot(_WeatherGroundPlane, float4(worldCenter, 1)));
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                if (_GroundWeatherDepthEnabled > 0.5)
                {
                    float2 depthUV = input.position.xy / _GroundWeatherDepthSize.xy;
                    // Match the Gaussian renderer's actual backbuffer detection;
                    // targetTexture == null is insufficient when HDR uses an intermediate RT.
                    if (_CameraTargetTexture_TexelSize.z == 1.0) depthUV.y = 1 - depthUV.y;
                    float4 depth = tex2D(_GroundWeatherDepth, depthUV);
                    float sceneDepth = depth.r / max(depth.a, 0.0001);
                    input.fade *= lerp(1, smoothstep(-0.05, 0.3, sceneDepth - input.eyeDepth), smoothstep(0.5, 0.95, depth.a));
                }
                float2 p = input.uv * 2.0 - 1.0;
                float rainMask = pow(saturate(1.0 - abs(p.x)), 1.4)
                    * (1.0 - smoothstep(0.4, 1.0, abs(p.y)));
                fixed4 snow = tex2D(_SnowTex, input.uv);
                float snowMask = snow.a * (1.0 - smoothstep(0.65, 1.0, length(p)));
                fixed3 color = lerp(fixed3(0.7, 0.8, 0.92), snow.rgb, _Snow);
                float opacity = lerp(lerp(0.24, 0.48, input.variation),
                    lerp(0.5, 0.86, input.variation), _Snow);
                return fixed4(color, lerp(rainMask, snowMask, _Snow) * opacity * input.fade);
            }
            ENDCG
        }
    }
}
