Shader "Office Party/Dance Fever Rainbow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Key Shape", 2D) = "white" {}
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
                float hue = input.uv.x - _Time.y * 0.7;
                half3 spectrum = saturate(abs(frac(hue + float3(0.0, 0.6667, 0.3333)) * 6.0 - 3.0) - 1.0);
                half alpha = tex2D(_MainTex, input.uv).a * input.color.a;
                return half4(0.40h + spectrum * 0.60h, alpha);
            }
            ENDCG
        }
    }
}
