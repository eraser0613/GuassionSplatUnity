// SPDX-License-Identifier: MIT
#ifndef GAUSSIAN_SPATIAL_LIGHTING_INCLUDED
#define GAUSSIAN_SPATIAL_LIGHTING_INCLUDED

float4 _GSSpatialAmbient;
float4 _GSSpatialLightPositionRange;
float4 _GSSpatialLightDirectionOuterCos;
float4 _GSSpatialLightColorInnerCos;

float3 GSSpatialHeadlight(float3 worldPosition)
{
    float range = _GSSpatialLightPositionRange.w;
    if (_GSSpatialAmbient.w < 0.5 || range <= 0) return 0;
    float3 delta = worldPosition - _GSSpatialLightPositionRange.xyz;
    float distanceSquared = dot(delta, delta);
    if (distanceSquared >= range * range) return 0;
    float distance = sqrt(max(distanceSquared, 0.000001));
    float cosine = dot(delta / distance, _GSSpatialLightDirectionOuterCos.xyz);
    float cone = smoothstep(_GSSpatialLightDirectionOuterCos.w, _GSSpatialLightColorInnerCos.w, cosine);
    float falloff = saturate(1 - distance / range);
    return _GSSpatialLightColorInnerCos.rgb * (cone * falloff * falloff);
}

// The splat package stores view colors in gamma space and converts them when
// compositing. Convert here, perform lighting in linear space, then pack as before.
float3 GSSpatialRelight(float3 color, float3 worldPosition)
{
    if (_GSSpatialAmbient.w < 0.5) return color;
    float3 headlight = GSSpatialHeadlight(worldPosition);
    if (all(_GSSpatialAmbient.rgb == 1) && all(headlight == 0)) return color;
    return LinearToGammaSpace(GammaToLinearSpace(max(color, 0)) * _GSSpatialAmbient.rgb + headlight);
}
#endif
