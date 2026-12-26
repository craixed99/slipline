// The map "Test": bare concrete in square slabs, with narrow joints between them that show how fast and which way the car goes.
// All of it is worked out from the place on the ground. The light is the town's, see Shaders/Town.hlsl.
Shader "Slipline/Flat Ground"
{
    Properties
    {
        [NoScaleOffset] _BaseMap("Grain", 2D) = "white" {}
        _UvScale("Pictures of the grain per metre", Float) = 0.125
        _Shine("Shine", Range(0, 1)) = 0.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex GroundVertex
            #pragma fragment GroundFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Slipline/Shaders/Town.hlsl"

            static const float Slab = 6.0, Joint = 0.035; // m
            static const float Period = 240.0;            // m, as in FlatGround.cs: the mesh moves on by this much at a time
            static const half3 Concrete = half3(0.30, 0.295, 0.28);

            struct GroundVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 at : TEXCOORD0; // place on the mesh (m): small numbers, however far the car goes
                float3 positionWS : TEXCOORD1;
            };

            GroundVaryings GroundVertex(float4 positionOS : POSITION)
            {
                GroundVaryings o;
                o.at = positionOS.xz;
                o.positionWS = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 GroundFragment(GroundVaryings i) : SV_Target
            {
                float2 pixel = max(fwidth(i.at), 1e-4); // m
                float2 slab = i.at / Slab, id = floor(slab);
                // how much of the pixel lies on a joint: far away they fade instead of flickering
                float2 off = (0.5 - abs(frac(slab) - 0.5)) * Slab;
                float2 covered = saturate((min(off + 0.5 * pixel, 0.5 * Joint) - max(off - 0.5 * pixel, -0.5 * Joint)) / pixel);
                half joint = half(max(covered.x, covered.y));
                // no two slabs were cast alike
                id -= Period / Slab * floor(id / (Period / Slab));
                float chance = frac(sin(dot(id, float2(12.9898, 78.233))) * 43758.5453);
                half tone = half(1.0 + (chance - 0.5) * 0.14 * saturate(1.5 - max(pixel.x, pixel.y) / Slab * 3.0));

                Varyings v;
                v.positionCS = i.positionCS;
                v.uv = i.at * _UvScale;
                v.positionWS = i.positionWS;
                v.normalWS = half3(0, 1, 0);
                v.tint = half4(Concrete * (tone * (1.0h - 0.6h * joint)), 1);
                return TownFragment(v);
            }
            ENDHLSL
        }
    }
}
