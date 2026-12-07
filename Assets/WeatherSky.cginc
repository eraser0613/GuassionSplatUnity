#ifndef GAUSSIAN_EXAMPLE_WEATHER_SKY_INCLUDED
#define GAUSSIAN_EXAMPLE_WEATHER_SKY_INCLUDED

float _WeatherSkyEnabled, _WeatherSkyOvercast, _WeatherSnowLight, _WeatherCloudTime;
float3 _WeatherSkyUp, _WeatherSkyRight, _WeatherSkyForward;

float weatherCloudHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float weatherCloudNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(weatherCloudHash(i), weatherCloudHash(i + float2(1, 0)), f.x),
        lerp(weatherCloudHash(i + float2(0, 1)), weatherCloudHash(i + 1), f.x), f.y);
}

float3 WeatherSkyColor(float3 direction)
{
    if (_WeatherSkyEnabled < 0.5) return float3(0.28, 0.34, 0.4);
    float3 d = normalize(direction);
    float height = dot(d, _WeatherSkyUp);
    float overcast = saturate(_WeatherSkyOvercast);
    float3 zenith = lerp(float3(0.24, 0.49, 0.8), float3(0.14, 0.18, 0.24), overcast);
    float3 horizon = lerp(float3(0.73, 0.83, 0.92), float3(0.36, 0.4, 0.46), overcast);
    float3 color = lerp(horizon, zenith, pow(saturate(height), 0.45));

    // A low-frequency cloud dome avoids textures and remains stable as the camera moves.
    float2 p = float2(dot(d, _WeatherSkyRight), dot(d, _WeatherSkyForward))
        / (max(height, 0) + 0.28) * 2.1 + float2(_WeatherCloudTime, _WeatherCloudTime * 0.37);
    float clouds = weatherCloudNoise(p) * 0.57 + weatherCloudNoise(p * 2.03 + 9.4) * 0.28
        + weatherCloudNoise(p * 4.07 + 21.7) * 0.15;
    float coverage = smoothstep(lerp(0.54, 0.18, overcast), lerp(0.73, 0.58, overcast), clouds);
    coverage *= smoothstep(-0.03, 0.18, height);
    float3 cloudColor = lerp(float3(0.95, 0.97, 1), float3(0.25, 0.29, 0.35), overcast);
    cloudColor *= lerp(0.78, 1, clouds);
    color = lerp(color, cloudColor, coverage);

    float3 sun = normalize(_WeatherSkyUp * 0.62 + _WeatherSkyRight * 0.45 - _WeatherSkyForward * 0.64);
    float sunDot = saturate(dot(d, sun));
    color += float3(1, 0.85, 0.65) * (pow(sunDot, 500) * 0.65 + pow(sunDot, 12) * 0.1)
        * (1 - overcast) * (1 - coverage);
    color = lerp(color, horizon * 0.72, 1 - smoothstep(-0.55, 0, height));
    #ifndef UNITY_COLORSPACE_GAMMA
        color = GammaToLinearSpace(color);
    #endif
    return color;
}
#endif
