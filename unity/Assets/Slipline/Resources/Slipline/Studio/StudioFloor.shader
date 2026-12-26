// The garage's floor: lit in the middle, fading into the wall, with the car's shadow and a thin ring round it. It lets a little
// of the car's mirror image through, which hangs below it.
Shader "Slipline/Studio Floor"
{
    Properties
    {
        _Car("Direction of the car's nose (x, z), half its length and width", Vector) = (0, -1, 2.24, 0.87)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FloorVertex
            #pragma fragment FloorFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Slipline/Shaders/Studio.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Car;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings FloorVertex(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 FloorFragment(Varyings i) : SV_Target
            {
                float3 w = i.positionWS, v = normalize(_WorldSpaceCameraPos - w);
                float r = length(w.xz);
                half3 wall = StudioBack(normalize(float3(-v.x, 0.0, -v.z)), smoothstep(-1.0, 13.0, w.z)); // seen beyond this place

                // how far it is to the outline of the car: no light gets under it
                float2 q = abs(float2(dot(w.xz, _Car.xy), w.x * _Car.y - w.z * _Car.x)) - (_Car.zw - 0.45);
                float gap = max(length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - 0.33, 0.0);
                float open = 1.0 - 0.86 * exp(-gap * gap / 0.22), pool = exp(-r * r / 30.0);

                half key = half(saturate(_MainLightPosition.y)) * MainLightRealtimeShadow(TransformWorldToShadowCoord(w));
                half3 c = StudioFloor * (_MainLightColor.rgb * (key * half(pool * 1.05)) + StudioAir * half(open * (0.35 + 0.65 * pool)));
                c = lerp(c, StudioRing, half(smoothstep(0.035, 0.012, abs(r - 3.05)) * 0.55));

                float join = smoothstep(3.2, 13.0, r), flat = 1.0 - saturate(v.y);
                float mirror = (0.10 + 0.42 * flat * flat * flat * flat) * (1.0 - join);
                return half4(StudioGrain(lerp(c, wall, half(join)), i.positionCS.xy), half(1.0 - mirror));
            }
            ENDHLSL
        }
    }
}
