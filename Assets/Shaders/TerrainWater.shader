// Lake water over the carved basins. uv0.x is the water depth set by TerrainBuilder: it fades the waves,
// colors the water, drives the shore foam and the soft edge.
// Four Gerstner waves plus scrolling ripples, premultiplied alpha keeps the specular.
Shader "Platuva/TerrainWater"
{
    Properties
    {
        _ShallowColor ("Shallow color", Color) = (0.28, 0.78, 0.78, 1)
        _DeepColor ("Deep color", Color) = (0.03, 0.22, 0.42, 1)
        _DepthRange ("Depth for the deep color", Float) = 0.3
        _AlphaShallow ("Opacity in the shallows", Range(0, 1)) = 0.35
        _AlphaDeep ("Opacity when deep", Range(0, 1)) = 0.9
        _EdgeSoftness ("Edge softness", Float) = 0.05
        _Normal ("Ripples (normal)", 2D) = "bump" {}
        _NormalScale ("Ripple strength", Range(0, 2)) = 0.8
        _Foam ("Foam", 2D) = "white" {}
        _FoamColor ("Foam color", Color) = (0.95, 0.98, 1, 1)
        _FoamWidth ("Shore foam width", Float) = 0.12
        _CrestFoam ("Foam on wave crests", Range(0, 1)) = 0.35
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        [Header(Waves)]
        _WaveA ("Wave A (dir x, dir z, steepness, length)", Vector) = (1, 0.3, 0.22, 0.9)
        _WaveB ("Wave B", Vector) = (-0.4, 1, 0.18, 0.55)
        _WaveC ("Wave C", Vector) = (0.7, -0.8, 0.14, 0.33)
        _WaveD ("Wave D", Vector) = (-1, -0.5, 0.1, 1.5)
        _WaveSpeed ("Wave speed", Float) = 0.55
        _WaveFade ("Depth where waves are full", Float) = 0.12
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off

        CGPROGRAM
        #pragma surface surf Standard alpha:premul vertex:vert noshadow
        #pragma target 3.0

        sampler2D _Normal, _Foam;
        fixed4 _ShallowColor, _DeepColor, _FoamColor;
        float _DepthRange, _AlphaShallow, _AlphaDeep, _EdgeSoftness, _NormalScale;
        float _FoamWidth, _CrestFoam, _Smoothness;
        float4 _WaveA, _WaveB, _WaveC, _WaveD;
        float _WaveSpeed, _WaveFade;

        struct Input
        {
            float3 worldPos;
            float depth;
            float crest;
        };

        // Gerstner wave, returns the displacement
        float3 Gerstner(float4 wave, float3 p, float amount, inout float3 tangent, inout float3 binormal)
        {
            float steepness = wave.z * amount;
            float k = 6.2831853 / wave.w;
            float c = sqrt(9.8 / k) * _WaveSpeed;
            float2 d = normalize(wave.xy);
            float f = k * (dot(d, p.xz) - c * _Time.y);
            float a = steepness / k;
            float s = sin(f), co = cos(f);
            tangent += float3(-d.x * d.x * steepness * s, d.x * steepness * co, -d.x * d.y * steepness * s);
            binormal += float3(-d.x * d.y * steepness * s, d.y * steepness * co, -d.y * d.y * steepness * s);
            return float3(d.x * a * co, a * s, d.y * a * co);
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float depth = v.texcoord.x;
            // No waves at the shore
            float amount = saturate(depth / _WaveFade);

            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 tangent = float3(1, 0, 0);
            float3 binormal = float3(0, 0, 1);
            float3 move = 0;
            move += Gerstner(_WaveA, wp, amount, tangent, binormal);
            move += Gerstner(_WaveB, wp, amount, tangent, binormal);
            move += Gerstner(_WaveC, wp, amount, tangent, binormal);
            move += Gerstner(_WaveD, wp, amount, tangent, binormal);

            float3 normal = normalize(cross(binormal, tangent));
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, move);
            v.normal = normalize(mul((float3x3)unity_WorldToObject, normal));
            // Ripples are mapped on world x and z
            v.tangent = float4(normalize(float3(1, 0, 0) - v.normal * v.normal.x), -1);

            o.depth = depth;
            o.crest = move.y;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float depth = IN.depth;
            clip(depth);

            float2 uv = IN.worldPos.xz;
            float t = _Time.y;
            float3 n1 = tex2D(_Normal, uv * 0.55 + float2(t * 0.021, t * 0.013)).rgb * 2 - 1;
            float3 n2 = tex2D(_Normal, uv * 1.35 + float2(-t * 0.017, t * 0.03)).rgb * 2 - 1;
            float3 n3 = tex2D(_Normal, uv * 3.1 + float2(t * 0.04, -t * 0.02)).rgb * 2 - 1;
            float2 nxy = (n1.xy + n2.xy * 0.6 + n3.xy * 0.18) * _NormalScale;
            o.Normal = normalize(float3(nxy, 1));

            float d = saturate(depth / _DepthRange);
            float3 water = lerp(_ShallowColor.rgb, _DeepColor.rgb, pow(d, 0.75));

            // Foam: along the shore, and on the crests of the waves
            float f1 = tex2D(_Foam, uv * 1.7 + float2(t * 0.03, t * 0.017)).r;
            float f2 = tex2D(_Foam, uv * 2.9 - float2(t * 0.022, t * 0.034)).r;
            float foamTex = saturate(f1 * f2 * 2.2);
            float shore = 1 - saturate(depth / _FoamWidth);
            shore *= 0.75 + 0.25 * sin(t * 1.3 + uv.x * 4 + uv.y * 3);
            float crest = smoothstep(0.02, 0.05, IN.crest) * _CrestFoam;
            float foam = saturate(shore * (0.25 + foamTex * 1.5) + crest * foamTex);

            o.Albedo = lerp(water, _FoamColor.rgb, foam);
            float alpha = lerp(_AlphaShallow, _AlphaDeep, d);
            alpha = max(alpha, foam * 0.95) * saturate(depth / _EdgeSoftness);
            o.Alpha = alpha;
            o.Metallic = 0;
            o.Smoothness = lerp(_Smoothness, 0.3, foam);
        }
        ENDCG
    }
    FallBack "Transparent/Diffuse"
}
