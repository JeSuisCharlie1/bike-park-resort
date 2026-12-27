// Everything solid in the resort: the ground, the trees and rocks, trails and riders. Each
// face takes one flat colour from the palette atlas and is lit by the sun and the sky, matte,
// with the shadows of the land and of the clouds. Plants lean and sway in the wind: their
// corners say how much of it they take, so rocks and the ground stay still.
Shader "Bike Park Resort/Land"
{
    Properties
    {
        [MainTexture] _BaseMap("Palette atlas", 2D) = "white" {}
        _SwayLean("Lean in a gust (share of the plant's height)", Range(0, 0.1)) = 0.02
        _SwayFlutter("Flutter (share of the plant's height)", Range(0, 0.05)) = 0.008
        _GustLength("Length of a gust (m)", Float) = 160
        _GustPace("Pace of the gusts", Float) = 0.9
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float _SwayLean;
            float _SwayFlutter;
            float _GustLength;
            float _GustPace;
        CBUFFER_END

        // Set by the game's wind: the way it blows across the ground in x and z, how hard things sway in w.
        float4 _ResortWind;

        // A corner's note: in x how much of the wind it takes, none at the plant's foot; in y the
        // plant's own beat, from 0 to 1; in z the plant's height in metres. Two corners at the same
        // place carry the same note, so faces stay joined as they move.
        float3 Sway(float3 positionWS, float4 note)
        {
            float reach = note.x * note.z * _ResortWind.w;
            float2 wind = _ResortWind.xz;
            float beat = note.y * 6.2831853;
            // Gusts roll across the land the way the wind blows; between two of them plants stand back up.
            float gust = 0.5 + 0.5 * sin(dot(positionWS.xz, wind) * (6.2831853 / max(_GustLength, 0.01)) - _Time.y * _GustPace);
            float along = _SwayLean * (0.3 + 0.7 * gust) + _SwayFlutter * sin(_Time.y * 2.3 + beat);
            float across = _SwayFlutter * 0.6 * sin(_Time.y * 1.7 + beat * 1.7);
            positionWS.xz += reach * (wind * along + float2(-wind.y, wind.x) * across);
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 note : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = Sway(TransformObjectToWorld(input.positionOS.xyz), input.note);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                // Matte: a surface gives back all but the few hundredths of the light that would have been its sheen.
                half3 colour = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * 0.96;
                float3 normal = normalize(input.normalWS);

                // The sun comes with the land's shadows and the clouds' on it.
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1.0, 1.0, 1.0, 1.0));
                half3 sunlight = sun.color * (sun.distanceAttenuation * sun.shadowAttenuation);
                half3 lit = colour * (sunlight * saturate(dot(normal, sun.direction)) + SampleSH(normal));
                return half4(lit, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Set by the pipeline for the light whose shadows are being drawn.
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 note : TEXCOORD1;
            };

            float4 Vertex(Attributes input) : SV_POSITION
            {
                // The shadow sways with the plant that casts it.
                float3 positionWS = Sway(TransformObjectToWorld(input.positionOS.xyz), input.note);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 rays = normalize(_LightPosition - positionWS);
            #else
                float3 rays = _LightDirection;
            #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, rays)));
            }

            half4 Fragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 note : TEXCOORD1;
            };

            float4 Vertex(Attributes input) : SV_POSITION
            {
                return TransformWorldToHClip(Sway(TransformObjectToWorld(input.positionOS.xyz), input.note));
            }

            half4 Fragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 note : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(input.positionOS.xyz), input.note));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
