// Gaussian blur for the backdrop camera (sea and sky behind the board)
// Pass 0 horizontal, pass 1 vertical (9 taps through 5 bilinear fetches), pass 2 mixes the sharp and blurred images
Shader "Hidden/Platuva/BackdropBlur"
{
    Properties
    {
        _MainTex ("", 2D) = "white" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _BlurTex;
    float _Offset;
    float _Amount;

    float4 Blur(float2 uv, float2 direction)
    {
        float2 near = direction * 1.3846153846 * _Offset * _MainTex_TexelSize.xy;
        float2 far = direction * 3.2307692308 * _Offset * _MainTex_TexelSize.xy;
        float4 color = tex2D(_MainTex, uv) * 0.2270270270;
        color += (tex2D(_MainTex, uv + near) + tex2D(_MainTex, uv - near)) * 0.3162162162;
        color += (tex2D(_MainTex, uv + far) + tex2D(_MainTex, uv - far)) * 0.0702702703;
        return color;
    }

    float4 FragHorizontal (v2f_img i) : SV_Target { return Blur(i.uv, float2(1, 0)); }
    float4 FragVertical (v2f_img i) : SV_Target { return Blur(i.uv, float2(0, 1)); }
    float4 FragMix (v2f_img i) : SV_Target { return lerp(tex2D(_MainTex, i.uv), tex2D(_BlurTex, i.uv), _Amount); }
    ENDCG

    SubShader
    {
        ZTest Always Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragHorizontal
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragVertical
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragMix
            ENDCG
        }
    }
    FallBack Off
}
