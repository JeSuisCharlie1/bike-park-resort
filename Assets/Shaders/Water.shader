// The resort's water: flat-shaded facets coloured from the palette atlas, like the land,
// but alive. Still water swells gently, so its facets catch the sun in turn, and running
// water flashes paler quads that travel down the stream and down its falls.
//
// The mesh says what each face is in its second set of coordinates:
//   x  how far down the stream the face is, in stations
//   y  which lane of the stream it is in, from one bank to the other
//   z  how much the surface swells there (still water 1, running water 0)
//   w  how the water runs: 0 still, 1 running, 2 falling
Shader "Bike Park Resort/Water"
{
    Properties
    {
        [MainTexture] _BaseMap("Palette atlas", 2D) = "white" {}
        _WaveHeight("Swell height (m)", Float) = 0.14
        _WaveLength("Swell length (m)", Float) = 11
        _WaveSpeed("Swell speed", Float) = 0.8
        _Glint("Sun glint", Range(0, 2)) = 0.55
        _Gloss("Glint tightness", Float) = 40
        _FlowSpeed("Flow speed (stations per second)", Float) = 5
        _FallWhite("White of the falls", Range(0, 1)) = 0.85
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
            float _WaveHeight;
            float _WaveLength;
            float _WaveSpeed;
            float _Glint;
            float _Gloss;
            float _FlowSpeed;
            float _FallWhite;
        CBUFFER_END

        // Two swells crossing each other, so no crest runs straight across the lake.
        float3 Swell(float3 positionWS, float amount)
        {
            float pace = 6.2831853 / max(_WaveLength, 0.01);
            float time = _Time.y * _WaveSpeed;
            float first = sin(dot(positionWS.xz, float2(0.8, 0.6)) * pace + time);
            float second = sin(dot(positionWS.xz, float2(-0.45, 0.9)) * pace * 1.7 - time * 1.3);
            positionWS.y += _WaveHeight * amount * 0.5 * (first + second);
            return positionWS;
        }

        // Facets have no shared corners: each one's normal is read off the surface itself.
        float3 FacetNormal(float3 positionWS)
        {
            float3 normal = normalize(cross(ddy(positionWS), ddx(positionWS)));
            // Water always shows its upper side.
            return normal.y < 0.0 ? -normal : normal;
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
                float2 uv : TEXCOORD0;
                float4 flow : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                nointerpolation float4 flow : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = Swell(TransformObjectToWorld(input.positionOS.xyz), input.flow.z);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.flow = input.flow;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 colour = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;

                // Paler quads travel down the stream, one lane out of step with the next.
                float beat = frac(input.flow.x * 0.19 + input.flow.y * 0.37 - _Time.y * _FlowSpeed * 0.19);
                float running = step(0.5, input.flow.w) * step(input.flow.w, 1.5);
                float falling = step(1.5, input.flow.w);
                colour *= 1.0 + 0.12 * running * step(0.78, beat);
                colour = lerp(colour, half3(1.0, 1.0, 1.0), _FallWhite * falling * step(0.45, beat));

                float3 normal = FacetNormal(input.positionWS);
                // The sun comes with the land's shadows and the clouds' on it.
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1.0, 1.0, 1.0, 1.0));
                half3 sunlight = sun.color * (sun.distanceAttenuation * sun.shadowAttenuation);
                half3 lit = colour * (sunlight * saturate(dot(normal, sun.direction)) + SampleSH(normal));

                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 halfway = normalize(sun.direction + view);
                lit += sunlight * _Glint * pow(saturate(dot(normal, halfway)), _Gloss);
                return half4(lit, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 flow : TEXCOORD1;
            };

            float4 Vertex(Attributes input) : SV_POSITION
            {
                return TransformWorldToHClip(Swell(TransformObjectToWorld(input.positionOS.xyz), input.flow.z));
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

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 flow : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = Swell(TransformObjectToWorld(input.positionOS.xyz), input.flow.z);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                return half4(FacetNormal(input.positionWS), 0.0);
            }
            ENDHLSL
        }
    }
}
