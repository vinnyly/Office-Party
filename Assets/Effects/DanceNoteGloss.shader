Shader "Office Party/Dance Note Gloss"
{
    Properties
    {
        [PerRendererData] _MainTex ("Note Shape", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;

            Varyings Vert(Attributes input)
            {
                Varyings result;
                result.position = UnityObjectToClipPos(input.position);
                result.uv = input.uv;
                result.color = input.color;
                return result;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half shape = tex2D(_MainTex, input.uv).a;
                half gloss = smoothstep(0.48, 0.92, input.uv.y) * 0.28;
                half3 face = lerp(input.color.rgb * 0.88, half3(1, 1, 1), gloss);
                float diagonal = input.uv.x + (1.0 - input.uv.y) * 0.52;
                float glintPosition = lerp(-0.30, 2.15, frac(_Time.y * 0.72));
                half glint = 1.0 - smoothstep(0.028, 0.23, abs(diagonal - glintPosition));
                face = lerp(face, half3(1, 1, 1), glint * 0.62);
                return half4(face, shape * input.color.a);
            }
            ENDCG
        }
    }
}
