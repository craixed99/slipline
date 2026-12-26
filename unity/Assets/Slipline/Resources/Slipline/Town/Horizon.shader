// What can be seen beyond the town: hills and towers as silhouettes in the haze, always as far away as the sky.
// The mesh holds directions, made by tools/build-town/horizon.py. Tint: colour, alpha: how much of it is left in the haze.
Shader "Slipline/Horizon"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+400" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex HorizonVertex
            #pragma fragment HorizonFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0; // x: 0 = the farthest layer, 1 = the nearest
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 tint : TEXCOORD0;
            };

            Varyings HorizonVertex(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(GetCameraPositionWS() + TransformObjectToWorld(v.positionOS.xyz) * 4.0);
                // behind everything in the town, before the sky, and each layer before the farther ones
                float before = (1.0 + 8.0 * v.uv.x) * 2e-6 * o.positionCS.w;
#if UNITY_REVERSED_Z
                o.positionCS.z = before;
#else
                o.positionCS.z = o.positionCS.w - 2.0 * before;
#endif
                o.tint = half4(pow(max(v.color.rgb, 0.001h), 2.2h), v.color.a);
                return o;
            }

            half4 HorizonFragment(Varyings i) : SV_Target
            {
                return half4(lerp(half3(unity_FogColor.rgb), i.tint.rgb, i.tint.a), 1.0h);
            }
            ENDHLSL
        }
    }
}
