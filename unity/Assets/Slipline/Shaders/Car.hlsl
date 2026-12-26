// The car: metal, glass, rubber, lamps, and paint under a clear coat, in sunlight with soft shadows, light from the sky, and
// a picture of the surroundings (reflection probe). Same light formulas as Unity's Lit shader, with four differences:
//  - where a surface turns quickly from pixel to pixel (rings, spokes, exhaust tips), its highlights get wider; otherwise
//    thin chrome flickers between white and black;
//  - nothing gets much brighter than white, so that the edges of highlights are smoothed like all others;
//  - places that see little of the surroundings (inside the rims, behind the grille, gaps) neither get much light from the
//    sky nor mirror much. The model says how much they see: the paint in its picture, all plain parts at their corners;
//  - the car's mirror image in the garage, a copy upside down, is lit like the car it shows, but without glaring spots.
#ifndef SLIPLINE_CAR_INCLUDED
#define SLIPLINE_CAR_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    half4 _EmissionColor;
    half _Metallic;
    half _Smoothness;
    half _Coat;
    half _SeenInUv;
CBUFFER_END

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);
TEXTURE2D(_SurfaceMap); // roughness in green, metal in blue, as in glTF; in red how much of a plain surface's shine it has
SAMPLER(sampler_SurfaceMap);
TEXTURE2D(_EmissionMap);
SAMPLER(sampler_EmissionMap);

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
};

Varyings CarVertex(Attributes v)
{
    Varyings o;
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.uv = v.uv;
    float up = GetOddNegativeScale(); // -1 in the mirror image: from here on it is where the car is
    o.positionWS.y *= up;
    o.normalWS.y *= up;
    return o;
}

half CarShadow(float3 positionWS)
{
    half s = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
    return lerp(s, half(1.0), GetMainLightShadowFade(positionWS));
}

// Roughness of a surface that turns by "spread" within a pixel (Tokuyoshi and Kaplanyan 2019)
float CarRough(float rough, float spread)
{
    float a = rough * rough;
    return sqrt(sqrt(saturate(a * a + spread)));
}

// Highlight of the sun: see DirectBRDFSpecular in URP's BRDF.hlsl
half CarGlint(float3 n, float3 v, float3 l, float rough)
{
    float3 h = SafeNormalize(l + v);
    float noh = saturate(dot(n, h)), loh = saturate(dot(l, h));
    float a = max(rough * rough, 0.0078), a2 = a * a, d = noh * noh * (a2 - 1.0) + 1.00001;
    return half(min(a2 / (d * d * max(0.1, loh * loh) * (a * 4.0 + 2.0)), 100.0));
}

half3 CarSurroundings(half3 direction, half rough)
{
    half4 c = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, direction, PerceptualRoughnessToMipmapLevel(rough));
    return half3(DecodeHDREnvironment(c, unity_SpecCube0_HDR));
}

// How much of what a surface mirrors is not hidden by the car, if it sees a share "seen" of all directions (Lagarde and
// de Rousiers 2014)
half CarFree(float seen, float nov, float rough)
{
    return half(saturate(pow(nov + seen, exp2(-16.0 * rough * rough - 1.0)) - 1.0 + seen));
}

half4 CarFragment(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
{
    half4 map = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv), tint = map * _BaseColor;
    half4 surface = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_SurfaceMap, i.uv);
    half metal = _Metallic * surface.b;
    float3 n = normalize(i.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
    float3 eye = _WorldSpaceCameraPos;
    eye.y *= GetOddNegativeScale();
    float3 v = normalize(eye - i.positionWS), l = _MainLightPosition.xyz;
    half3 r = half3(reflect(-v, n));

    float3 du = ddx(i.normalWS), dv = ddy(i.normalWS);
    float spread = min(0.5 * (dot(du, du) + dot(dv, dv)), 0.4);
    float rough = CarRough((1.0 - _Smoothness) * surface.g, spread), rough2 = rough * rough;

    half3 sun = _MainLightColor.rgb * (CarShadow(i.positionWS) * half(saturate(dot(n, l))));
    float nov = saturate(dot(n, v));
    half away = 1.0h - half(nov), away2 = away * away, edge = away2 * away2;
    half into = 0.96h * (1.0h - metal); // this share of the light gets into the surface and comes out in its colour
    half3 shiny = lerp((0.04h * surface.r).xxx, tint.rgb, metal);

    float open = lerp(1.0, i.uv.y, _SeenInUv);          // the share of the sky's light that gets here; the paint's picture
    float seen = lerp(open, saturate(map.r * 1.05), _Coat); // is already darker in such places

    half3 c = tint.rgb * (into * tint.a) * (sun + half3(SampleSH(half3(n))) * half(open)) // of glass only the tint fades, not what it reflects
            + shiny * sun * CarGlint(n, v, l, rough)
            + CarSurroundings(r, half(rough)) * lerp(shiny, half(saturate(2.0 - rough - into)).xxx, edge) * (half(1.0 / (1.0 + rough2 * rough2)) * CarFree(seen, nov, rough));

    if (_Coat > 0.0h)
    {
        float thin = CarRough(0.08, spread);
        half f = _Coat * (0.04h + 0.96h * edge * away);
        c = c * (1.0h - f) + (CarSurroundings(r, half(thin)) * CarFree(seen, nov, thin) + sun * CarGlint(n, v, l, thin)) * f;
    }
    c += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
    if (GetOddNegativeScale() < 0.0) c *= 0.5h / max(0.5h, max(c.r, max(c.g, c.b))); // glaring spots get darker, not paler
    return half4(min(c, 1.2h), tint.a);
}

// ---- shadows

float3 _LightDirection;

float4 CarShadowVertex(Attributes v) : SV_POSITION
{
    float4 p = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS), _LightDirection));
#if UNITY_REVERSED_Z
    p.z = min(p.z, UNITY_NEAR_CLIP_VALUE);
#else
    p.z = max(p.z, UNITY_NEAR_CLIP_VALUE);
#endif
    return p;
}

// ---- depth only (used when something asks for the depth of the scene)

float4 CarDepthVertex(Attributes v) : SV_POSITION { return TransformWorldToHClip(TransformObjectToWorld(v.positionOS.xyz)); }

half4 CarNothing() : SV_Target { return 0; }
#endif
