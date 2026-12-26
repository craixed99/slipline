// The garage's wall, used as the sky. Also its lamps, which only the reflections show: _Light holds their colour (w = 1).
Shader "Slipline/Studio Wall"
{
    Properties
    {
        _Light("Colour of a lamp (linear), w: 1 = it is a lamp", Vector) = (0, 0, 0, 0)
        _Solid("Writes depth: 1 for lamps", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "PreviewType" = "Skybox" }

        Pass
        {
            Name "Wall"
            Cull Off
            ZWrite [_Solid]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WallVertex
            #pragma fragment WallFragment
            #include "Assets/Slipline/Shaders/Studio.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Light;
                float _Solid;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings WallVertex(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.direction = mul((float3x3)GetObjectToWorldMatrix(), positionOS.xyz);
                return o;
            }

            half4 WallFragment(Varyings i) : SV_Target
            {
                half3 wall = StudioGrain(StudioBack(normalize(i.direction), 1.0), i.positionCS.xy);
                return half4(lerp(wall, half3(_Light.rgb), half(_Light.w)), 1.0h);
            }
            ENDHLSL
        }
    }
}
