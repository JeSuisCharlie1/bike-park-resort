// The soft shadow the block of land casts on the table it stands on: a rounded square,
// dark under the block and fading out around it. Nothing is under the table, so it shows
// against the sky's own colour.
Shader "Bike Park Resort/Table Shadow"
{
    Properties
    {
        _Color("Shadow", Color) = (0.3, 0.36, 0.44, 0.5)
        _Block("Share of the sheet under the block", Range(0, 1)) = 0.6
        _Roundness("Roundness of the corners", Range(0, 0.5)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Block;
                float _Roundness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                // How far outside the block's rounded outline this point is, from 0 at the outline to 1 at the sheet's edge.
                float2 fromCentre = abs(input.uv - 0.5) * 2.0;
                float2 beyond = max(fromCentre - (_Block - _Roundness), 0.0);
                float outside = saturate((length(beyond) - _Roundness) / max(1.0 - _Block, 0.001));
                float fade = 1.0 - outside;
                return half4(_Color.rgb, _Color.a * fade * fade);
            }
            ENDHLSL
        }
    }
}
