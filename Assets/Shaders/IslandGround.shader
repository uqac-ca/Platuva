// Ground of the island under the board, all procedural (no textures):
// dry earth with grain, pebbles and ripples on the flat top, sand and wet sand on the beaches, layered rock on steep sides.
// The hex grid lines are drawn here (no meshes), only inside the playable area.
// Textures are mapped on world x and z, the mesh needs no uvs.
Shader "Platuva/IslandGround"
{
    Properties
    {
        _TopColor ("Top (dry earth)", Color) = (0.86, 0.79, 0.62, 1)
        _TopDark ("Top darker patches", Color) = (0.74, 0.66, 0.50, 1)
        _SandColor ("Beach sand", Color) = (0.93, 0.85, 0.66, 1)
        _WetColor ("Wet sand", Color) = (0.52, 0.44, 0.34, 1)
        _RockLight ("Rock light", Color) = (0.62, 0.57, 0.52, 1)
        _RockDark ("Rock dark", Color) = (0.34, 0.31, 0.30, 1)
        _DeepTint ("Under water tint", Color) = (0.12, 0.38, 0.45, 1)
        _GridColor ("Grid line", Color) = (0.55, 0.48, 0.36, 1)
        _LineWidth ("Grid line width", Float) = 0.05
        _NormalStrength ("Normal strength", Range(0, 2)) = 0.7
        _HexSize ("Hex size", Float) = 1
        _BoardRadius ("Board radius in cells", Float) = 10
        _SeaLevel ("Sea level", Float) = -0.65
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.0

        fixed4 _TopColor, _TopDark, _SandColor, _WetColor, _RockLight, _RockDark, _DeepTint, _GridColor;
        float _LineWidth, _NormalStrength, _HexSize, _BoardRadius, _SeaLevel;

        struct Input
        {
            float3 worldPos;
            float3 geoNormal;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.geoNormal = UnityObjectToWorldNormal(v.normal);
            // The normal map is mapped on world x and z
            float3 t = normalize(float3(1, 0, 0) - v.normal * v.normal.x);
            v.tangent = float4(t, -1);
        }

        float hash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float vnoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                        lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
        }

        float fbm(float2 p)
        {
            float a = 0.5, s = 0;
            for (int i = 0; i < 4; i++)
            {
                s += a * vnoise(p);
                p = p * 2.03 + 17.1;
                a *= 0.5;
            }
            return s;
        }

        // Small bumps of the ground: soft relief, ripples and grain
        float bump(float2 p)
        {
            float ripple = sin((p.x * 0.8 + p.y * 0.6 + fbm(p * 0.5) * 5.0) * 6.0) * 0.5 + 0.5;
            return fbm(p * 2.2) * 0.6 + ripple * 0.12 + vnoise(p * 17.0) * 0.28;
        }

        // Pebbles: one per cell at most, dark rounded dots
        float pebbles(float2 p)
        {
            float2 cell = floor(p);
            float2 f = frac(p) - 0.5;
            float h = hash(cell);
            float2 offset = (float2(hash(cell + 3.1), hash(cell + 7.7)) - 0.5) * 0.5;
            float size = 0.10 + h * 0.10;
            return step(0.72, h) * (1 - smoothstep(size * 0.6, size, length(f - offset)));
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 wp = IN.worldPos;
            float2 xz = wp.xz;
            float3 n = normalize(IN.geoNormal);

            // The sea is drawn by another camera, so the island is cut right under the waterline
            // (it would show through the water otherwise), the cut is hidden by a line of foam
            clip(wp.y - (_SeaLevel - 0.05));

            // Relief: finite differences of the bump function
            const float eps = 0.03;
            float b0 = bump(xz);
            float bx = bump(xz + float2(eps, 0));
            float bz = bump(xz + float2(0, eps));
            float2 grad = float2(bx - b0, bz - b0) / eps;

            // ---- flat top: earth with patches, grain and pebbles
            float patches = fbm(xz * 0.35);
            float3 top = lerp(_TopColor.rgb, _TopDark.rgb, smoothstep(0.35, 0.7, patches));
            top *= 0.9 + 0.2 * vnoise(xz * 24.0);
            float peb = pebbles(xz * 3.2);
            top = lerp(top, top * 0.55, peb);

            // ---- beach: lighter sand with ripples, darker and shinier when wet near the waterline
            float3 sand = _SandColor.rgb * (0.92 + 0.16 * vnoise(xz * 30.0));
            sand *= 0.94 + 0.12 * sin((xz.x * 0.8 + xz.y * 0.6 + fbm(xz * 0.5) * 5.0) * 6.0);
            float wet = 1 - smoothstep(_SeaLevel + 0.02, _SeaLevel + 0.45, wp.y);
            sand = lerp(sand, _WetColor.rgb, wet * 0.9);

            // ---- steep sides: strata of rock
            float2 strataUv = float2(xz.x * 0.8 + xz.y * 0.55, wp.y * 4.0);
            float strata = fbm(strataUv * float2(0.9, 1.0) + fbm(xz * 0.4) * 2.0);
            float bands = smoothstep(0.35, 0.65, frac(wp.y * 3.2 + strata * 2.2));
            float3 rock = lerp(_RockDark.rgb, _RockLight.rgb, saturate(bands * 0.7 + strata * 0.5));
            rock *= 0.85 + 0.3 * vnoise(float2(xz.x + xz.y, wp.y) * 9.0);

            // Which one: flat top above the beach, sand on the slope, rock when steep
            float flatTop = smoothstep(-0.12, -0.02, wp.y) * smoothstep(0.985, 0.995, n.y);
            float cliff = 1 - smoothstep(0.80, 0.93, n.y);
            float3 albedo = lerp(sand, top, flatTop);
            albedo = lerp(albedo, rock, cliff);

            // Under the sea: blue and dark
            float depth = saturate((_SeaLevel - wp.y) / 1.2);
            albedo = lerp(albedo, albedo * _DeepTint.rgb * 1.7, saturate(depth * 2.0) * 0.9);

            // ---- hex grid lines, inside the board only
            float size = _HexSize;
            float2 p = xz / size;
            float qf = 0.57735027 * p.x - 0.33333333 * p.y;
            float rf = 0.66666667 * p.y;
            float sf = -qf - rf;
            float rq = round(qf), rr = round(rf), rs = round(sf);
            float dq = abs(rq - qf), dr = abs(rr - rf), ds = abs(rs - sf);
            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            float2 center = size * float2(1.7320508 * (rq + rr * 0.5), 1.5 * rr);
            float2 l = xz - center;
            float d = max(abs(l.x), max(abs(0.5 * l.x + 0.8660254 * l.y), abs(-0.5 * l.x + 0.8660254 * l.y)));
            float edge = size * 0.8660254 - d;
            float cells = max(abs(rq), max(abs(rr), abs(rq + rr)));
            float inside = step(cells, _BoardRadius + 0.01) * flatTop;
            float aa = fwidth(edge) * 1.2 + 1e-4;
            float gridLine = (1 - smoothstep(_LineWidth * 0.5, _LineWidth * 0.5 + aa, edge)) * inside;
            albedo = lerp(albedo, _GridColor.rgb * (0.9 + 0.2 * vnoise(xz * 12.0)), gridLine * 0.8);

            // Foam where the water laps the shore, wobbling with the waves
            float wobble = (fbm(xz * 1.3 + _Time.y * float2(0.15, 0.1)) - 0.5) * 0.09;
            float foam = 1 - smoothstep(0.0, 0.07, wp.y - (_SeaLevel - 0.03 + wobble));
            albedo = lerp(albedo, float3(0.95, 0.97, 0.97), foam * (1 - cliff * 0.5));

            float smooth = lerp(0.12, 0.45, wet * (1 - flatTop));
            smooth = lerp(smooth, 0.08, cliff);

            float strength = _NormalStrength * lerp(1.0, 0.45, gridLine) * (1 - cliff * 0.6);
            o.Albedo = albedo;
            o.Normal = normalize(float3(-grad * 0.035 * strength, 1));
            o.Smoothness = smooth;
            o.Metallic = 0;
            o.Occlusion = lerp(0.82, 1.0, saturate(b0 * 1.4));
        }
        ENDCG
    }
    FallBack "Diffuse"
}
