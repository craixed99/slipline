// The town's materials: a texture, tinted per vertex, in sunlight with soft shadows, light from the sky, and haze.
// Used by Town.shader (solid things), TownBarrier.shader (solid, but never in the way) and TownLeaf.shader (leaves and
// wire mesh, cut out by the texture).
#ifndef SLIPLINE_TOWN_INCLUDED
#define SLIPLINE_TOWN_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    float _UvScale;
    half _Shine;
CBUFFER_END

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);

// set by SceneLook for the whole scene (linear colours)
half4 _TownSky, _TownSide, _TownGround; // light from above, from the sides, from below
half4 _TownZenith;                      // colour of the sky straight above, for reflections
float4 _TownCar;                        // where the car is (set by GameManager)

struct Attributes
{
    float4 positionOS : POSITION; // w: how much the wind moves it
    half4 normalOS : NORMAL;
    half4 color : COLOR;          // tint; alpha: how much of the sky it sees
    float2 uv : TEXCOORD0;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half4 tint : TEXCOORD3;
};

float3 TownPosition(float4 positionOS)
{
    float3 p = TransformObjectToWorld(positionOS.xyz);
    float t = _Time.y;
    float2 gust = sin(t * float2(1.3, 1.1) + p.xz * 0.23 + p.zx * 0.11) + 0.35 * sin(t * float2(4.3, 3.7) + p.zx * 0.9 + p.y);
    p.xz += gust * (positionOS.w * 0.16);
    return p;
}

half3 TownNormal(half3 normalOS)
{
    return normalize(mul((float3x3)GetObjectToWorldMatrix(), normalOS)); // objects are only scaled evenly
}

Varyings TownVertex(Attributes v)
{
    Varyings o;
    o.positionWS = TownPosition(v.positionOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TownNormal(v.normalOS.xyz);
    o.uv = v.uv * _UvScale;
    o.tint = half4(pow(max(v.color.rgb, 0.001h), 2.2h), v.color.a);
    return o;
}

half3 TownAmbient(half3 n)
{
    return n.y > 0 ? lerp(_TownSide.rgb, _TownSky.rgb, n.y) : lerp(_TownSide.rgb, _TownGround.rgb, -n.y);
}

half TownShadow(float3 positionWS)
{
    half s = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
    return lerp(s, half(1.0), GetMainLightShadowFade(positionWS));
}

half3 TownFog(half3 color, float distance)
{
    return lerp(half3(unity_FogColor.rgb), color, half(saturate(distance * unity_FogParams.z + unity_FogParams.w)));
}

// Nothing may stand between the camera and the car: 0 = cut away, 1 = to be seen.
half TownSeen(float3 positionWS)
{
    float2 way = _TownCar.xz - _WorldSpaceCameraPos.xz, d = positionWS.xz - _WorldSpaceCameraPos.xz;
    float to = max(length(way), 0.01);
    way /= to;
    float along = dot(d, way), across = abs(d.x * way.y - d.y * way.x);
    return half(max(smoothstep(to - 3.4, to - 1.9, along), smoothstep(2.2, 3.4, across)));
}

half4 TownFragment(Varyings i) : SV_Target
{
    half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
    half3 n = normalize(i.normalWS);
    float3 eye = _WorldSpaceCameraPos - i.positionWS;
    float d = length(eye);
    half3 v = half3(eye / d);
    // the atlas says in its alpha channel what a place is made of: wall (takes the colour of the house),
    // frames and doors (keep their own), or glass
    half wall = smoothstep(0.55h, 0.95h, t.a), glass = 1.0h - smoothstep(0.12h, 0.42h, t.a);
    half3 albedo = t.rgb * lerp(half3(1, 1, 1), i.tint.rgb, wall);

    half3 l = half3(_MainLightPosition.xyz);
    half3 sun = _MainLightColor.rgb * TownShadow(i.positionWS);
    half open = i.tint.a;
    half3 c = albedo * (sun * saturate(dot(n, l)) + TownAmbient(n) * open);

    half edge = 1.0h - saturate(dot(n, v));
    half edge2 = edge * edge;
    half fresnel = edge2 * edge2 * edge;
    // worn surfaces glimmer against the light and grow paler at a flat angle
    half3 h = normalize(l + v);
    half glint = pow(saturate(dot(n, h)), 24.0h);
    c += (sun * (glint * 0.16h) + unity_FogColor.rgb * (fresnel * 0.55h * open)) * (_Shine * (1.0h - glass));

    if (glass > 0.01h) // panes show the sky, or the dark street
    {
        half3 r = reflect(-v, n);
        half up = saturate(r.y);
        half3 sky = lerp(half3(unity_FogColor.rgb), _TownZenith.rgb, pow(max(up, 0.001h), 0.55h));
        half3 seen = r.y > 0.0h ? lerp(half3(0.16, 0.17, 0.17), sky, smoothstep(0.02h, 0.3h, r.y)) : half3(0.12, 0.12, 0.12);
        half spark = pow(saturate(dot(r, l)), 400.0h) * 6.0h;
        c = lerp(c, c * 0.6h + seen * ((0.24h + 0.92h * fresnel) * open) + sun * spark, glass);
    }
    return half4(TownFog(c, d), 1.0h);
}

half4 BarrierFragment(Varyings i) : SV_Target
{
    half seen = TownSeen(i.positionWS);
    clip(seen - 0.02h);
    return half4(TownFragment(i).rgb, seen);
}

half4 LeafFragment(Varyings i) : SV_Target
{
    half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
    // edges as sharp as the picture allows, softened over one pixel by the multisampling
    half cover = saturate((t.a - 0.5h) / max(half(fwidth(t.a)), 0.01h) + 0.5h) * TownSeen(i.positionWS);
    clip(cover - 0.02h);
    half3 n = normalize(i.normalWS);
    float3 eye = _WorldSpaceCameraPos - i.positionWS;
    half3 l = half3(_MainLightPosition.xyz);
    half3 sun = _MainLightColor.rgb * TownShadow(i.positionWS);
    half3 albedo = t.rgb * i.tint.rgb;
    half facing = dot(n, l);
    half3 c = albedo * (sun * (saturate(facing) + 0.25h * saturate(-facing)) + TownAmbient(n) * i.tint.a); // some light shines through
    return half4(TownFog(c, length(eye)), cover);
}

// ---- shadows

float3 _LightDirection;

struct ShadowVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
};

ShadowVaryings TownShadowVertex(Attributes v)
{
    ShadowVaryings o;
    float4 p = TransformWorldToHClip(ApplyShadowBias(TownPosition(v.positionOS), TownNormal(v.normalOS.xyz), _LightDirection));
#if UNITY_REVERSED_Z
    p.z = min(p.z, UNITY_NEAR_CLIP_VALUE);
#else
    p.z = max(p.z, UNITY_NEAR_CLIP_VALUE);
#endif
    o.positionCS = p;
    o.uv = v.uv * _UvScale;
    return o;
}

half4 TownShadowFragment(ShadowVaryings i) : SV_Target { return 0; }

half4 LeafShadowFragment(ShadowVaryings i) : SV_Target
{
    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - 0.4h);
    return 0;
}

// ---- depth only (used when something asks for the depth of the scene)

ShadowVaryings TownDepthVertex(Attributes v)
{
    ShadowVaryings o;
    o.positionCS = TransformWorldToHClip(TownPosition(v.positionOS));
    o.uv = v.uv * _UvScale;
    return o;
}
#endif
