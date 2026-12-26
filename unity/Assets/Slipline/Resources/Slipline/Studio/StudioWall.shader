// The garage's wall, used as the sky. Also its lamps, which only the reflections show: _Light holds their colour (w = 1).
Shader "Slipline/Studio Wall"
{
    Properties
    {
        _Light("Colour of a lamp (linear), w: 1 = it is a lamp", Vector) = (0, 0, 0, 0)
        _Soft("How far in from its edges it reaches full strength (across, up; 0.5 = in the middle)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "PreviewType" = "Skybox" }

        Pass
        {
            Name "Wall"
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WallVertex
            #pragma fragment WallFragment
            #include "Assets/Slipline/Shaders/Studio.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Light;
                float4 _Soft;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                float2 on : TEXCOORD1; // place on a lamp: -0.5..0.5
            };

            Varyings WallVertex(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.direction = mul((float3x3)GetObjectToWorldMatrix(), positionOS.xyz);
                o.on = positionOS.xy;
                return o;
            }

            half4 WallFragment(Varyings i) : SV_Target
            {
                half3 wall = StudioGrain(StudioBack(normalize(i.direction), 1.0), i.positionCS.xy);
                float2 lamp = smoothstep(0.0, _Soft.xy + 1e-4, 0.5 - abs(i.on));
                return half4(lerp(wall, half3(_Light.rgb), half(_Light.w)), lerp(1.0h, half(lamp.x * lamp.y), half(_Light.w)));
            }
            ENDHLSL
        }
    }
}
