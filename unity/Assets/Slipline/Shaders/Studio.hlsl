// The garage: a photo studio at the origin of the world, with the viewer on the side of -z. A dark wall with a soft glow behind
// the car, and a dark floor that mirrors it a little. All colours are linear.
#ifndef SLIPLINE_STUDIO_INCLUDED
#define SLIPLINE_STUDIO_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

static const half3 StudioTop = half3(0.0022, 0.0013, 0.0110), StudioWall = half3(0.0042, 0.0025, 0.0216), StudioGlow = half3(0.263, 0.0412, 0.112);
static const half3 StudioFloor = half3(0.0430, 0.0315, 0.0680), StudioRing = half3(0.755, 0.092, 0.0985), StudioAir = half3(0.233, 0.223, 0.319);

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
    half n = half(frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))));
    return c + (n - 0.5h) * 0.008h * sqrt(c);
}
#endif
