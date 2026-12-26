// The garage: a photo studio at the origin of the world, with the viewer on the side of -z. A dark wall with a soft glow behind
// the car, and a dark floor that mirrors it a little. All colours are linear.
#ifndef SLIPLINE_STUDIO_INCLUDED
#define SLIPLINE_STUDIO_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

static const half3 StudioTop = half3(0.0093, 0.0060, 0.0285), StudioWall = half3(0.0208, 0.0123, 0.0583), StudioGlow = half3(0.316, 0.079, 0.153);
static const half3 StudioFloor = half3(0.0783, 0.0684, 0.1128), StudioRing = half3(0.755, 0.092, 0.0985), StudioAir = half3(0.233, 0.223, 0.319);

// The wall in a direction; behind: how much of the glow is there.
half3 StudioBack(float3 d, float behind)
{
    float up = max(d.y, 0.0), side = d.x / max(length(d.xz), 1e-3);
    float glow = exp(-up * up * 130.0 - side * side * 26.0) * step(0.0, d.z) * behind;
    return lerp(lerp(StudioWall, StudioTop, half(smoothstep(0.0, 0.4, up))), StudioGlow, half(glow * 0.8));
}

// A little unevenness hides the steps between the few dark colours that a screen has.
half3 StudioGrain(half3 c, float2 pixel)
{
    return c * half(0.98 + 0.04 * frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))));
}
#endif
