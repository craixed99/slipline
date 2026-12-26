// Leaves, hedges, railings and wire mesh: flat shapes cut out by the texture, seen from both sides. See Shaders/Town.hlsl.
Shader "Slipline/Town Leaf"
{
    Properties
    {
        [NoScaleOffset] _BaseMap("Texture (alpha: shape)", 2D) = "white" {}
        _UvScale("Texture repeats over the range of a coordinate", Float) = 1
        _Shine("Shine", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex TownVertex
            #pragma fragment LeafFragment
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
            #pragma fragment LeafShadowFragment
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
            #pragma fragment LeafShadowFragment
            #include "Assets/Slipline/Shaders/Town.hlsl"
            ENDHLSL
        }
    }
}
