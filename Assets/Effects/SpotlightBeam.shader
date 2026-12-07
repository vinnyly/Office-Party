Shader "Office Party/Spotlight Beam"
{
    Properties
    {
        [HDR] _BeamColor("Beam Color", Color) = (1, 0.4, 0.75, 1)
        _BeamStrength("Beam Strength", Float) = 0.7
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend One One
            ColorMask RGB
            Cull Front
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                float _BeamStrength;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                VertexPositionInputs position = GetVertexPositionInputs(positionOS);
                Varyings result;
                result.positionCS = position.positionCS;
                result.positionWS = position.positionWS;
                return result;
            }

            void IncludeBoundary(float t, inout float first, inout float last)
            {
                if (t < 0.0 || t > 1.0) return;
                first = min(first, t);
                last = max(last, t);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Integrate only between the near side of the beam bounds and the first opaque surface.
                float exitDepth = -TransformWorldToView(input.positionWS).z;
                float3 originWS = lerp(GetCameraPositionWS(),
                    input.positionWS + GetWorldSpaceNormalizeViewDir(input.positionWS) * exitDepth,
                    unity_OrthoParams.w);
                float3 origin = TransformWorldToObject(originWS);
                float3 ray = TransformWorldToObject(input.positionWS) - origin;
                float3 invRay = (step(0.0, ray) * 2.0 - 1.0) / max(abs(ray), 0.00001);
                float3 sideA = (float3(-1.0, -1.0, 0.0) - origin) * invRay;
                float3 sideB = (float3(1.0, 1.0, 1.0) - origin) * invRay;
                float3 entry = min(sideA, sideB);
                float start = max(0.0, max(entry.x, max(entry.y, entry.z)));

                float rawDepth = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                float sceneDepth = unity_OrthoParams.w > 0.5
                    ? LinearDepthToEyeDepth(rawDepth) : LinearEyeDepth(rawDepth, _ZBufferParams);
                float stop = min(1.0, sceneDepth / max(exitDepth, 0.0001));
                clip(stop - start - 0.0001);

                // Solve x² + y² = z² for the ray segment already clipped to the box and scene depth.
                // Sampling only inside the cone keeps narrow sections continuous at the lens.
                float3 segmentStart = origin + ray * start;
                float3 segment = ray * (stop - start);
                float a = dot(segment.xy, segment.xy) - segment.z * segment.z;
                float b = 2.0 * (dot(segmentStart.xy, segment.xy) - segmentStart.z * segment.z);
                float c = dot(segmentStart.xy, segmentStart.xy) - segmentStart.z * segmentStart.z;
                float first = c <= 0.0 ? 0.0 : 1.0;
                float last = a + b + c <= 0.0 ? 1.0 : 0.0;
                float discriminant = b * b - 4.0 * a * c;
                if (abs(a) > 0.000001 && discriminant >= 0.0)
                {
                    float root = sqrt(discriminant);
                    IncludeBoundary((-b - root) / (2.0 * a), first, last);
                    IncludeBoundary((-b + root) / (2.0 * a), first, last);
                }
                else if (abs(a) <= 0.000001 && abs(b) > 0.000001)
                {
                    IncludeBoundary(-c / b, first, last);
                }
                clip(last - first - 0.0001);

                const int sampleCount = 6;
                float stepSize = (last - first) / sampleCount;
                float density = 0.0;
                [unroll]
                for (int i = 0; i < sampleCount; i++)
                {
                    float3 samplePosition = segmentStart + segment * (first + (i + 0.5) * stepSize);
                    float width = max(samplePosition.z, 0.02);
                    float edge = saturate(1.0 - dot(samplePosition.xy, samplePosition.xy) / (width * width));
                    density += edge * edge * (1.0 - smoothstep(0.56, 1.0, samplePosition.z));
                }
                float lightPath = density * stepSize * (stop - start) * distance(originWS, input.positionWS);
                return half4(_BeamColor.rgb * (_BeamStrength * lightPath), 0.0);
            }
            ENDHLSL
        }
    }
}
