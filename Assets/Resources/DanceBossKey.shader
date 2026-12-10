Shader "Office Party/Dance Boss Key"
{
    Properties
    {
        [PerRendererData] _MainTex ("Worker Logo", 2D) = "white" {}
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
                half alpha : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;

            Varyings Vert(Attributes input)
            {
                Varyings result;
                result.position = UnityObjectToClipPos(input.position);
                result.uv = input.uv;
                result.alpha = input.color.a;
                return result;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 logo = tex2D(_MainTex, input.uv);
                half brightness = max(max(logo.r, logo.g), logo.b);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    brightness = LinearToGammaSpaceExact(brightness);
                #endif
                half silhouette = smoothstep(0.19, 0.28, brightness);
                return half4(0, 0, 0, logo.a * input.alpha * silhouette);
            }
            ENDCG
        }
    }
}
