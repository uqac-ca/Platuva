// Biome terrain: up to 6 biomes blended by per vertex weights (uv1, uv2) and by height,
// texture arrays sampled in world space. Steep ground keeps its own biome, projected triplanar so it does not
// stretch: a tile reads as its type only (a volcano cone keeps its basalt and glow). Lava cracks glow.
// uv3: x water height, y lake influence, z cell level, w lava. Water tints and wets the ground.
// Lava pools in the volcano craters: molten rock flowing under a cracked crust, glowing and pulsing.
Shader "Platuva/BiomeTerrain"
{
    Properties
    {
        _Patterns ("Color (rgb) + height (a)", 2DArray) = "" {}
        _Details ("Normal xy, smoothness, emission", 2DArray) = "" {}
        _Caustics ("Caustics", 2D) = "black" {}
        _PatternScale ("Pattern scale (repeats per unit)", Float) = 0.6
        _NormalStrength ("Normal strength", Range(0, 2)) = 1
        _BlendSoftness ("Biome blend softness", Range(0.02, 0.6)) = 0.2
        _HeightInfluence ("Height influence on blending", Range(0, 1.5)) = 0.8
        _MacroScale ("Color variation scale", Float) = 0.09
        _MacroStrength ("Color variation strength", Range(0, 0.6)) = 0.22
        _CliffStart ("Cliff starts (normal.y)", Range(0, 1)) = 0.88
        _CliffEnd ("Cliff full (normal.y)", Range(0, 1)) = 0.62
        _LavaStrength ("Lava glow", Range(0, 6)) = 2.4
        _WaterTint ("Under water tint", Color) = (0.25, 0.62, 0.7, 1)
        _WaterAbsorb ("Under water absorption", Float) = 3.0
        _CausticsStrength ("Caustics strength", Range(0, 3)) = 1.2
        _LavaHot ("Lava hot", Color) = (1, 0.78, 0.25, 1)
        _LavaCool ("Lava cooler", Color) = (0.95, 0.22, 0.03, 1)
        _LavaCrust ("Lava crust", Color) = (0.09, 0.04, 0.03, 1)
        _LavaPoolGlow ("Lava pool glow", Range(0, 8)) = 3.2
        _LavaFlow ("Lava flow speed", Float) = 0.12
        _HatchSpacing ("Height map: volcano hatching spacing", Float) = 0.16
        _HatchDarkness ("Height map: volcano hatching darkness", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.5
        #pragma require 2darray

        UNITY_DECLARE_TEX2DARRAY(_Patterns);
        UNITY_DECLARE_TEX2DARRAY(_Details);
        sampler2D _Caustics;
        float _PatternScale, _NormalStrength, _BlendSoftness, _HeightInfluence;
        float _MacroScale, _MacroStrength;
        float _CliffStart, _CliffEnd;
        float _LavaStrength, _WaterAbsorb, _CausticsStrength;
        fixed4 _WaterTint;
        fixed4 _LavaHot, _LavaCool, _LavaCrust;
        float _LavaPoolGlow, _LavaFlow;
        float _HatchSpacing, _HatchDarkness;
        // Set by Tile.Heatmap
        float _PlatuvaHeatmap;
        fixed4 _PlatuvaHeat0, _PlatuvaHeat1, _PlatuvaHeat2, _PlatuvaHeat3, _PlatuvaHeat4, _PlatuvaHeat5;

        struct Input
        {
            float3 worldPos;
            float3 geoNormal;
            float4 weightsA;
            float2 weightsB;
            float4 water;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.weightsA = v.texcoord1;
            o.weightsB = v.texcoord2.xy;
            o.water = v.texcoord3;
            o.geoNormal = UnityObjectToWorldNormal(v.normal);
            // Textures are mapped on world x and z
            float3 t = normalize(float3(1, 0, 0) - v.normal * v.normal.x);
            v.tangent = float4(t, -1);
        }

        float hash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float valueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                        lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
        }

        // One layer of the arrays projected on the three axes, blended by the normal (bn)
        void Triplanar(float layer, float3 wp, float3 bn, out float3 color, out float4 detail)
        {
            float3 sx = float3(wp.zy * _PatternScale, layer);
            float3 sy = float3(wp.xz * _PatternScale, layer);
            float3 sz = float3(wp.xy * _PatternScale, layer);
            color = UNITY_SAMPLE_TEX2DARRAY(_Patterns, sx).rgb * bn.x
                  + UNITY_SAMPLE_TEX2DARRAY(_Patterns, sy).rgb * bn.y
                  + UNITY_SAMPLE_TEX2DARRAY(_Patterns, sz).rgb * bn.z;
            detail = UNITY_SAMPLE_TEX2DARRAY(_Details, sx) * bn.x
                   + UNITY_SAMPLE_TEX2DARRAY(_Details, sy) * bn.y
                   + UNITY_SAMPLE_TEX2DARRAY(_Details, sz) * bn.z;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 wp = IN.worldPos;
            float2 uv = wp.xz * _PatternScale;
            // Second sample, turned and larger, hides the tiling
            float2 uv2 = float2(0.8 * wp.x - 0.6 * wp.z, 0.6 * wp.x + 0.8 * wp.z) * _PatternScale * 0.43 + float2(0.37, 0.71);

            float w[6] = { IN.weightsA.x, IN.weightsA.y, IN.weightsA.z, IN.weightsA.w, IN.weightsB.x, IN.weightsB.y };

            float4 color[6];
            float4 detail[6];
            float score[6];
            float best = 0;
            for (int i = 0; i < 6; i++)
            {
                float4 a1 = UNITY_SAMPLE_TEX2DARRAY(_Patterns, float3(uv, i));
                float4 a2 = UNITY_SAMPLE_TEX2DARRAY(_Patterns, float3(uv2, i));
                color[i] = float4(lerp(a1.rgb, a2.rgb, 0.4), a1.a);
                detail[i] = UNITY_SAMPLE_TEX2DARRAY(_Details, float3(uv, i));
                score[i] = w[i] + (color[i].a - 0.5) * _HeightInfluence * saturate(w[i] * 3.0);
                best = max(best, score[i]);
            }

            float total = 0;
            float3 albedo = 0;
            float2 nxy = 0;
            float smooth = 0, emission = 0, height = 0;
            for (int j = 0; j < 6; j++)
            {
                float p = saturate(score[j] - best + _BlendSoftness) * saturate(w[j] * 20.0);
                total += p;
                albedo += color[j].rgb * p;
                nxy += (detail[j].rg * 2 - 1) * p;
                smooth += detail[j].b * p;
                emission += detail[j].a * p;
                height += color[j].a * p;
            }
            float inv = 1.0 / max(total, 1e-4);
            albedo *= inv; nxy *= inv; smooth *= inv; emission *= inv; height *= inv;

            // Steep ground (hex borders, cones, the island's edge) keeps the texture of its own biome, projected
            // from the sides so it does not stretch: the two strongest biomes there, by their weights
            float3 n = normalize(IN.geoNormal);
            float cliff = 1 - smoothstep(_CliffEnd, _CliffStart, n.y);
            if (cliff > 0.001)
            {
                float3 bn = pow(abs(n), 4);
                bn /= (bn.x + bn.y + bn.z);

                int a = 0, b = 0;
                float wa = -1, wb = -1;
                for (int k = 0; k < 6; k++)
                {
                    if (w[k] > wa) { b = a; wb = wa; a = k; wa = w[k]; }
                    else if (w[k] > wb) { b = k; wb = w[k]; }
                }

                float3 wall;
                float4 wallDetail;
                Triplanar(a, wp, bn, wall, wallDetail);
                // Continuous where the two swap: both halves weigh the same there
                float share = wb > 0.001 ? wb / (wa + wb) : 0;
                if (share > 0.001)
                {
                    float3 otherWall;
                    float4 otherDetail;
                    Triplanar(b, wp, bn, otherWall, otherDetail);
                    wall = lerp(wall, otherWall, share);
                    wallDetail = lerp(wallDetail, otherDetail, share);
                }

                albedo = lerp(albedo, wall * 0.92, cliff);
                smooth = lerp(smooth, wallDetail.b, cliff);
                emission = lerp(emission, wallDetail.a, cliff);
                // The normal map is mapped from above
                nxy *= 1 - cliff * 0.8;
            }

            // Large scale color variation
            float macro = valueNoise(wp.xz * _MacroScale) * 0.65 + valueNoise(wp.xz * _MacroScale * 2.7 + 7.3) * 0.35;
            albedo *= 1 + (macro - 0.5) * _MacroStrength * 2;

            // Water above this point, faded by the lake influence in water.y
            float lake = saturate(IN.water.y * 8.0);
            float depth = IN.water.x - wp.y;
            if (depth > 0)
            {
                float fade = saturate(depth / 0.02) * lake;
                float absorb = 1 - exp(-depth * _WaterAbsorb);
                albedo = lerp(albedo, albedo * _WaterTint.rgb * 1.9, absorb * 0.85 * fade);
                float t = _Time.y;
                float c1 = tex2D(_Caustics, wp.xz * 0.42 + float2(t * 0.035, t * 0.02)).r;
                float c2 = tex2D(_Caustics, wp.xz * 0.31 + float2(-t * 0.025, t * 0.03)).r;
                float caustics = pow(saturate(c1 * c2 * 2.4), 1.6) * exp(-depth * 2.5) * fade;
                o.Emission = albedo * caustics * _CausticsStrength;
            }
            else
            {
                // Wet ground right above the waterline
                float wet = (1 - saturate(-depth / 0.07)) * lake;
                albedo *= lerp(1, 0.68, wet);
                smooth = lerp(smooth, 0.55, wet * 0.8);
            }

            o.Albedo = albedo;
            o.Normal = normalize(float3(nxy * _NormalStrength, 1));
            o.Smoothness = smooth;
            o.Metallic = 0;
            o.Occlusion = lerp(0.6, 1.0, saturate(height * 1.4));
            o.Emission += albedo * emission * _LavaStrength;

            // Lava pool at the bottom of a crater
            float lavaMask = IN.water.w;
            if (lavaMask > 0.001)
            {
                float t = _Time.y * _LavaFlow;
                float2 lp = wp.xz * 7.0;
                // Warped noise drifting two ways: slow churning of the molten rock
                float2 warp = float2(valueNoise(lp * 0.5 + t * float2(1.3, 0.4)), valueNoise(lp * 0.5 + 5.2 - t * float2(0.5, 1.1)));
                float heat = valueNoise(lp + warp * 2.5 - t * 2.0) * 0.6 + valueNoise(lp * 2.3 - warp * 1.5 + t * 3.0) * 0.4;
                // Dark plates of crust floating on it, thinner where it is hottest
                float crust = smoothstep(0.52, 0.68, valueNoise(lp * 1.4 + warp * 1.8 + t * 1.2)) * (1 - smoothstep(0.55, 0.8, heat));
                // The rim of the pool is ragged and cooler
                float edge = saturate((lavaMask - 0.5) * 2.5 + (valueNoise(wp.xz * 11.0) - 0.5) * 1.4 + 0.5);
                crust = saturate(crust + (1 - edge) * 0.6);
                float pulse = 0.82 + 0.18 * sin(_Time.y * 1.7 + heat * 6.2831);

                float3 molten = lerp(_LavaCool.rgb, _LavaHot.rgb, smoothstep(0.3, 0.8, heat));
                float3 lavaColor = lerp(molten, _LavaCrust.rgb, crust);
                float pool = smoothstep(0.0, 0.35, edge) * lavaMask;
                o.Albedo = lerp(o.Albedo, lavaColor * 0.5, pool);
                o.Smoothness = lerp(o.Smoothness, lerp(0.75, 0.25, crust), pool);
                o.Normal = normalize(lerp(o.Normal, float3(0, 0, 1), pool * (1 - crust)));
                o.Emission = lerp(o.Emission, molten * (1 - crust * 0.92) * _LavaPoolGlow * pulse, pool);
            }

            if (_PlatuvaHeatmap > 0.5)
            {
                // Height map colors
                float4 heat[6] = { _PlatuvaHeat0, _PlatuvaHeat1, _PlatuvaHeat2, _PlatuvaHeat3, _PlatuvaHeat4, _PlatuvaHeat5 };
                int level = clamp((int)(IN.water.z + 0.5) - 1, 0, 5);
                o.Albedo = heat[level].rgb;
                // Volcano hexes are hatched (biome 0 is the volcano, see BiomeSet.IndexOf): told apart without color
                float volcano = smoothstep(0.42, 0.6, IN.weightsA.x);
                if (volcano > 0.001)
                {
                    float u = (wp.x + wp.z) * 0.70710678 / _HatchSpacing;
                    float aa = fwidth(u) * 0.75 + 1e-4;
                    float d = abs(frac(u) - 0.5);
                    float hatch = 1 - smoothstep(0.2 - aa, 0.2 + aa, d);
                    o.Albedo *= 1 - hatch * volcano * _HatchDarkness;
                }
                o.Emission = 0;
                o.Smoothness = 0.15;
                o.Occlusion = lerp(0.8, 1.0, saturate(height * 1.4));
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
