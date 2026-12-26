// Everything solid in the town: streets, pavements, meadows, houses, roofs, cars, signs. See Shaders/Town.hlsl.
Shader "Slipline/Town"
{
    Properties
    {
        [NoScaleOffset] _BaseMap("Texture (alpha: wall, frame or glass)", 2D) = "white" {}
        _UvScale("Texture repeats over the range of a coordinate", Float) = 1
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
            #pragma vertex TownVertex
            #pragma fragment TownFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Slipline/Shaders/Town.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex TownShadowVertex
            #pragma fragment TownShadowFragment
            #include "Assets/Slipline/Shaders/Town.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex TownDepthVertex
            #pragma fragment TownShadowFragment
            #include "Assets/Slipline/Shaders/Town.hlsl"
            ENDHLSL
        }
    }
}
