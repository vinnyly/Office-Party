Shader "Office Party/Captured Player Outline"
{
    Properties
    {
        _WidthPixels ("Outline Width (Pixels)", Float) = 4
        [HDR] _OutlineColor ("Outline Color", Color) = (1.8, 0.01, 0.035, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _WidthPixels;
                half4 _OutlineColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 normalCS = mul(UNITY_MATRIX_VP, float4(normalWS, 0.0));

                // Differentiate the perspective divide and normalize the offset in screen pixels.
                float2 screenSize = _ScaledScreenParams.xy;
                float2 direction = (normalCS.xy * positionCS.w - positionCS.xy * normalCS.w) * screenSize;
                direction *= rsqrt(max(dot(direction, direction), 1e-8));
                positionCS.xy += 2.0 * _WidthPixels * positionCS.w * direction / screenSize;
                return positionCS;
            }

            half4 Frag() : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
