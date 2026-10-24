// Blends up to 6 biome patterns using per vertex weights (uv1.xyzw, uv2.xy),
// sampled in world space so patterns continue across tiles
Shader "Platuva/BiomeTerrain"
{
    Properties
    {
        _Patterns ("Patterns", 2DArray) = "" {}
        _PatternScale ("Pattern Scale", Float) = 0.5
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5
        #pragma require 2darray

        UNITY_DECLARE_TEX2DARRAY(_Patterns);
        float _PatternScale;
        half _Glossiness;

        struct Input
        {
            float3 worldPos;
            float4 weightsA;
            float2 weightsB;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.weightsA = v.texcoord1;
            o.weightsB = v.texcoord2.xy;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.worldPos.xz * _PatternScale;
            float w[6] = { IN.weightsA.x, IN.weightsA.y, IN.weightsA.z, IN.weightsA.w, IN.weightsB.x, IN.weightsB.y };

            fixed3 color = 0;
            for (int i = 0; i < 6; i++)
                color += UNITY_SAMPLE_TEX2DARRAY(_Patterns, float3(uv, i)).rgb * w[i];

            o.Albedo = color;
            o.Smoothness = _Glossiness;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
