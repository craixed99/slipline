// All materials of the car. See Shaders/Car.hlsl; MaterialLibrary.cs makes the materials.
Shader "Slipline/Car"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Colour (alpha: how much glass is tinted)", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _SurfaceMap("Roughness (green) and metal (blue)", 2D) = "white" {}
        _Metallic("Metal", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.5
        _Coat("Clear coat over the paint", Range(0, 1)) = 0
        _SeenInUv("The second texture coordinate is how much of the surroundings a place sees", Range(0, 1)) = 0
        [NoScaleOffset] _EmissionMap("Texture of its own light", 2D) = "white" {}
        [HDR] _EmissionColor("Its own light", Color) = (0, 0, 0, 0)
        _DstBlend("What stays of the background: 0 = nothing, 10 = one minus alpha", Float) = 0
        _ZWrite("Hides what is behind it", Float) = 1
        _Cull("Which side is not drawn: 0 = none, 2 = the back", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_Cull]

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CarVertex
            #pragma fragment CarFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/Slipline/Shaders/Car.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CarShadowVertex
            #pragma fragment CarNothing
            #include "Assets/Slipline/Shaders/Car.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CarDepthVertex
            #pragma fragment CarNothing
            #include "Assets/Slipline/Shaders/Car.hlsl"
            ENDHLSL
        }
    }
}
