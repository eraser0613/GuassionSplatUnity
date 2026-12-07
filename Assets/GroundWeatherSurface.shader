Shader "Hidden/GaussianExample/GroundWeatherSurface"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "WeatherSky.cginc"
        #include "Packages/org.nesnausk.gaussian-splatting/Shaders/GaussianSpatialLighting.hlsl"
        sampler2D _MainTex, _GroundWeatherDepth, _PlanarReflection;
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        float4 _MainTex_TexelSize;
        float4x4 _InverseViewProjection, _ReflectionVP, _GroundWorldToLocal;
        float4 _GroundPlane, _GroundSize, _WeatherSurface, _WeatherSettings;
        float3 _WeatherCameraPosition, _GroundRight, _GroundForward;
        float _WeatherTime, _GroundHeightTolerance;

        float hash21(float2 p)
        {
            float3 q = frac(float3(p.xyx) * 0.1031);
            q += dot(q, q.yzx + 33.33);
            return frac((q.x + q.y) * q.z);
        }
        float2 hash22(float2 p) { return float2(hash21(p), hash21(p + 41.73)); }
        float noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x),
                lerp(hash21(i + float2(0, 1)), hash21(i + 1), f.x), f.y);
        }
        float fbm(float2 p)
        {
            float value = noise(p) * 0.5714;
            p = mul(float2x2(1.6, -1.2, 1.2, 1.6), p) + 7.1;
            value += noise(p) * 0.2857;
            return value + noise(p * 2.03 + 9.4) * 0.1429;
        }
        float snowHeight(float2 p)
        {
            return (fbm(p * 1.7) * 0.75 + noise(p * 13) * 0.08) * _WeatherSurface.w;
        }
        float2 ripples(float2 p)
        {
            float2 grid = p * 1.9;
            float2 result = 0;
            [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
            {
                float2 cell = floor(grid) + float2(x, y);
                float2 random = hash22(cell);
                float age = frac(_WeatherTime * 1.25 + random.x * 7.3);
                float2 delta = grid - cell - random;
                float distance = length(delta);
                float band = distance - age * 0.75;
                float ring = cos(band * 48) * exp(-abs(band) * 17) * (1 - age) * (1 - age);
                result += delta / max(distance, 0.01) * ring * step(random.y, _WeatherSettings.x);
            }
            return result * 0.045;
        }
        float3 viewRay(float2 uv)
        {
            // D3D render texture pixels run top to bottom; the inverse matrix
            // uses Unity's GPU projection for a render texture.
            float2 clip = uv * 2 - 1;
            #if UNITY_UV_STARTS_AT_TOP
                clip.y = -clip.y;
            #endif
            float4 world = mul(_InverseViewProjection, float4(clip, 0.5, 1));
            return normalize(world.xyz / world.w - _WeatherCameraPosition);
        }
        float3 reflectedScene(float3 world, float2 ripple, float roughness)
        {
            float4 clip = mul(_ReflectionVP, float4(world, 1));
            float2 uv = clip.xy / max(clip.w, 0.001) * 0.5 + 0.5;
            #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1 - uv.y;
            #endif
            uv += ripple * 0.07;
            float inside = step(0, uv.x) * step(uv.x, 1) * step(0, uv.y) * step(uv.y, 1);
            float3 sky = WeatherSkyColor(reflect(normalize(world - _WeatherCameraPosition), _GroundPlane.xyz));
            float3 reflection = tex2Dlod(_PlanarReflection, float4(saturate(uv), 0, roughness * 5)).rgb;
            return lerp(sky, reflection, inside * _WeatherSettings.z);
        }
        float4 frag(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            float2 depthUV = uv;
            #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) depthUV.y = 1 - depthUV.y;
            #endif
            float4 original = tex2D(_MainTex, uv);
            float4 depth = tex2D(_GroundWeatherDepth, depthUV);
            float3 ray = viewRay(depthUV);
            float denominator = dot(_GroundPlane.xyz, ray);
            float planeDistance = -(dot(_GroundPlane.xyz, _WeatherCameraPosition) + _GroundPlane.w)
                / (abs(denominator) > 0.0001 ? denominator : 0.0001);
            float3 world = _WeatherCameraPosition + ray * planeDistance;
            float3 local = mul(_GroundWorldToLocal, float4(world, 1)).xyz;
            float2 extent = _GroundSize.xy * 0.5;
            float inside = (1 - smoothstep(extent.x - 0.4, extent.x, abs(local.x)))
                * (1 - smoothstep(extent.y - 0.4, extent.y, abs(local.z))) * step(0, planeDistance);
            float confidence = saturate(depth.g / max(depth.a, 0.0001));
            // Front-to-back ground contribution preserves foreground equipment.
            float groundMask = smoothstep(0.38, 0.9, confidence) * inside * smoothstep(0.2, 0.8, depth.a);
            float meshDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, depthUV));
            float gaussianDepth = depth.r / max(depth.a, 0.0001);
            groundMask *= smoothstep(gaussianDepth - 0.3, gaussianDepth - 0.05, meshDepth);
            if (_WeatherSettings.w > 0.5 && _WeatherSettings.w < 1.5) return float4(groundMask.xxx, 1);
            if (_WeatherSettings.w > 1.5 && _WeatherSettings.w < 2.5)
                return float4(saturate(depth.b / max(depth.a, 0.001) / 4 + 0.5).xxx, 1);
            if (_WeatherSettings.w > 2.5) return float4(tex2D(_PlanarReflection, uv).rgb, 1);
            if (groundMask < 0.001) return original;

            float2 p = local.xz;
            float3 n = _GroundPlane.xyz;
            float3 view = -ray;
            float3 light = normalize(n + _GroundRight * 0.45 - _GroundForward * 0.3);
            float3 baseColor = original.rgb;
            float3 result;
            if (_WeatherSurface.x > 0.5)
            {
                // Multi-scale depressions produce connected, irregular puddles.
                float depression = fbm(p * 0.38 + 4.17) + noise(p * 2.3) * 0.065;
                float threshold = lerp(0.88, 0.31, _WeatherSurface.y);
                float puddle = smoothstep(threshold, threshold + 0.075, depression) * saturate(_WeatherSurface.y * 20);
                float shore = smoothstep(threshold - 0.11, threshold + 0.02, depression);
                float2 ripple = ripples(p);
                ripple += float2(sin(p.y * 19 + _WeatherTime), cos(p.x * 17 + _WeatherTime * 0.7)) * 0.004;
                float3 waterNormal = normalize(n - _GroundRight * ripple.x - _GroundForward * ripple.y);
                float ndv = saturate(dot(waterNormal, view));
                float fresnel = 0.02 + 0.98 * pow(1 - ndv, 5);
                float roughness = lerp(0.38, 0.05, puddle);
                float3 reflection = reflectedScene(world, ripple, roughness);
                float3 wetGround = baseColor * lerp(0.78, 0.48, shore);
                float reflectivity = saturate((fresnel + 0.075) * _WeatherSettings.y);
                result = lerp(wetGround, reflection, puddle * reflectivity);
                // Broad damp highlights and tight water highlights share a GGX lobe.
                float3 halfVector = normalize(light + view);
                float ndh = saturate(dot(waterNormal, halfVector));
                float alpha = roughness * roughness;
                float divisor = ndh * ndh * (alpha * alpha - 1) + 1;
                float ggx = alpha * alpha / max(3.14159 * divisor * divisor, 0.0001);
                float3 ambient = _GSSpatialAmbient.w > 0.5 ? _GSSpatialAmbient.rgb : 1;
                result += min(ggx * 0.005, 0.15) * shore * saturate(dot(waterNormal, light)) * ambient;
            }
            else
            {
                if (_WeatherSurface.z <= 0.001) return original;
                float macro = fbm(p * 0.7 + 2.1);
                float fine = noise(p * 14);
                float threshold = lerp(0.92, 0.1, _WeatherSurface.z);
                float coverage = smoothstep(threshold, threshold + 0.09, macro + fine * 0.065);
                float height = snowHeight(p) * coverage;
                // Shallow parallax and height derivatives give deposited snow a
                // granular surface while keeping the existing ground geometry.
                p -= float2(dot(view, _GroundRight), dot(view, _GroundForward)) * height / max(dot(view, n), 0.15);
                float epsilon = 0.015;
                float2 slope = float2(snowHeight(p + float2(epsilon, 0)) - snowHeight(p - float2(epsilon, 0)),
                    snowHeight(p + float2(0, epsilon)) - snowHeight(p - float2(0, epsilon))) / (2 * epsilon);
                float3 snowNormal = normalize(n - _GroundRight * slope.x - _GroundForward * slope.y);
                float diffuse = 0.55 + saturate(dot(snowNormal, light)) * 0.45;
                // Preserve some of the captured ground's illumination/shadow pattern.
                float3 headlight = GSSpatialHeadlight(world);
                float3 capturedBase = _GSSpatialAmbient.w > 0.5
                    ? max(baseColor - headlight, 0) / max(_GSSpatialAmbient.rgb, 0.01) : baseColor;
                float capturedLight = saturate(dot(capturedBase, float3(0.2126, 0.7152, 0.0722)) * 2.1);
                diffuse *= lerp(0.63, 1.0, capturedLight);
                float grain = noise(p * 110);
                grain = lerp(grain, 0.5, saturate(length(fwidth(p)) * 110));
                float3 snow = float3(0.76, 0.83, 0.9) * diffuse * (0.95 + grain * 0.1);
                float sparkle = pow(saturate(dot(snowNormal, normalize(light + view))), 80)
                    * smoothstep(0.86, 0.99, grain) * 0.12;
                snow += sparkle;
                // The base scene is already relit. Shade new snow exactly once.
                snow *= _GSSpatialAmbient.w > 0.5 ? _GSSpatialAmbient.rgb : _WeatherSnowLight.xxx;
                snow += headlight * 0.8;
                result = lerp(baseColor * 0.85, snow, coverage);
            }
            return float4(lerp(baseColor, result, groundMask), original.a);
        }
        float4 reflectionComposite(v2f_img i) : SV_Target
        {
            float4 accum = tex2D(_MainTex, i.uv);
            float3 scene = GammaToLinearSpace(accum.rgb / max(accum.a, 0.0001));
            float3 sky = _WeatherSkyEnabled > 0.5
                ? WeatherSkyColor(reflect(viewRay(i.uv), _GroundPlane.xyz))
                : lerp(float3(0.16, 0.22, 0.3), float3(0.4, 0.44, 0.48), i.uv.y);
            return float4(lerp(sky, scene, saturate(accum.a)), 1);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 4.0
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment reflectionComposite
            #pragma target 4.0
            ENDCG
        }
    }
}
