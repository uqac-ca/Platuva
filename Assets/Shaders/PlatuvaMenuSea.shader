// Platuva - Mer de l'écran titre (Built-in Render Pipeline, Unity 2022.3)
// Même rendu que la maquette web : mer calculée au pixel, ciel, soleil, écume autour de l'île.
// S'utilise sur une Image UI plein écran (l'outil "Platuva > Construire le menu" s'en charge).
// Le script MenuIntro anime _SunY (lever du soleil) et _Stat (bouillonnement et onde de l'île).

Shader "Platuva/MenuSea"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _SunY ("Hauteur du soleil", Range(-0.15, 0.2)) = 0.055
        _Stat ("Statue (x, z, bouillonnement, temps)", Vector) = (-35.36, 110, 0, 20)
        _Res ("Résolution écran", Vector) = (1920, 1080, 0, 0)
        _Yaw ("Rotation caméra", Float) = 0
        _SeaTime ("Temps de la mer (piloté par MenuIntro, -1 = horloge Unity)", Float) = -1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Opaque" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "False" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float _SunY;
            float _Yaw;
            float _SeaTime;
            float4 _Stat;
            float4 _Res;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float3 Sky (float3 d, float3 sun, float time)
            {
                float h = max(d.y, 0.0);
                float day = smoothstep(-0.12, 0.06, sun.y);
                float3 hor = lerp(float3(0.10, 0.10, 0.20), float3(1.0, 0.60, 0.33), day);
                float3 mid = lerp(float3(0.05, 0.06, 0.15), float3(0.80, 0.38, 0.38), day);
                float3 top = lerp(float3(0.015, 0.02, 0.06), float3(0.15, 0.19, 0.38), day);
                float3 c = lerp(hor, mid, smoothstep(0.0, 0.10, h));
                c = lerp(c, top, smoothstep(0.07, 0.55, h));
                float s = max(dot(d, sun), 0.0);
                float glow = smoothstep(-0.14, 0.02, sun.y);
                c += float3(1.0, 0.70, 0.40) * pow(s, 6.0) * 0.45 * glow;
                c += float3(1.0, 0.85, 0.60) * pow(s, 80.0) * 0.9 * glow;
                c += float3(1.0, 0.95, 0.85) * smoothstep(0.99935, 0.99960, s) * 2.5;
                float band = smoothstep(0.02, 0.05, h) * (1.0 - smoothstep(0.05, 0.12, h));
                c = lerp(c, float3(0.55, 0.30, 0.38) * day, band * 0.35 * (0.6 + 0.4 * sin(d.x * 14.0 + time * 0.02)));
                return c;
            }

            float2 Waves (float2 p, float dist, float time, out float h)
            {
                float2 g = float2(0.0, 0.0);
                h = 0.0;
                float amp = 0.42;
                float freq = 0.14;
                [unroll]
                for (int i = 0; i < 14; i++)
                {
                    float a = (float)i * 2.39996;
                    float2 dir = normalize(lerp(float2(cos(a), sin(a)), float2(0.25, 1.0), 0.45));
                    float w = sqrt(9.81 * freq);
                    float ph = freq * dot(dir, p) + w * time + (float)i * 1.7;
                    float fade = 1.0 / (1.0 + dist * freq * 0.035);
                    float e = exp(sin(ph) - 1.0);
                    h += amp * e * fade;
                    g += amp * e * cos(ph) * freq * dir * fade;
                    p += dir * e * cos(ph) * amp * 0.6;
                    amp *= 0.74;
                    freq *= 1.31;
                }
                return g;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float time = _SeaTime >= 0 ? _SeaTime : _Time.y;
                float3 sun = normalize(float3(0.33, _SunY, 1.0));
                float2 res = max(_Res.xy, float2(1.0, 1.0));
                float2 fragCoord = i.uv * res;
                float2 uv = (fragCoord - 0.5 * res) / res.y;
                float3 rd = normalize(float3(uv.x, uv.y, 1.4));
                float cy = cos(_Yaw);
                float sy = sin(_Yaw);
                rd = float3(cy * rd.x + sy * rd.z, rd.y, -sy * rd.x + cy * rd.z);
                float3 ro = float3(0.0, 2.4, 0.0);
                float3 col;

                if (rd.y >= 0.0)
                {
                    col = Sky(rd, sun, time);
                }
                else
                {
                    float t = ro.y / (-rd.y);
                    float3 p = ro + rd * t;
                    float h;
                    float2 g = Waves(p.xz, t, time, h);

                    // Onde et bouillonnement autour de l'île
                    float2 dc = p.xz - _Stat.xy;
                    float dd = length(dc) + 1e-3;
                    float2 dn = dc / dd;
                    float front = 21.0 + 8.0 * _Stat.w;
                    float env = step(0.0, _Stat.w) * exp(-0.22 * max(_Stat.w, 0.0)) * smoothstep(front, front - 6.0, dd) * exp(-0.03 * dd);
                    float ph2 = 0.7 * (dd - 8.0 * _Stat.w);
                    h += 0.9 * env * sin(ph2);
                    g += 0.9 * env * 0.9 * cos(ph2) * dn;
                    float boil = _Stat.z * (1.0 - smoothstep(12.0, 28.0 + 8.0 * _Stat.z, dd));
                    float bn = sin(p.x * 1.7 + time * 5.0) * sin(p.z * 2.3 - time * 4.3) + sin((p.x + p.z) * 3.1 + time * 7.0) * 0.5;
                    g += boil * float2(cos(p.x * 1.7 + time * 5.0), cos(p.z * 2.3 - time * 4.3)) * 0.9;
                    h += boil * bn * 0.6;

                    float3 n = normalize(float3(-g.x * 1.7, 1.0, -g.y * 1.7));
                    float ndv = saturate(dot(n, -rd));
                    float fres = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
                    float3 r = reflect(rd, n);
                    r.y = abs(r.y);
                    float3 rc = Sky(r, sun, time) * 0.72 + float3(0.0, 0.02, 0.05);
                    float day = smoothstep(-0.12, 0.06, sun.y);
                    float diff = max(dot(n, sun), 0.0) * day;
                    float3 deep = float3(0.015, 0.075, 0.12) * (0.35 + 0.65 * day);
                    float3 sss = float3(0.06, 0.30, 0.32);
                    float3 body = lerp(deep, sss * (0.3 + 0.7 * day), saturate(h * 0.55) * 0.55) * (0.55 + 0.6 * diff);
                    body += float3(0.35, 0.16, 0.08) * 0.12 * day;
                    col = lerp(body, rc, fres);
                    float sp = max(dot(r, sun), 0.0);
                    float lit = smoothstep(-0.02, 0.03, sun.y);
                    col += float3(1.0, 0.80, 0.55) * (pow(sp, 700.0) * 9.0 + pow(sp, 90.0) * 0.6) * lit;
                    float foam = smoothstep(0.95, 1.35, h) * (1.0 - smoothstep(25.0, 90.0, t));
                    col = lerp(col, float3(1.0, 0.86, 0.74) * (0.25 + 0.75 * day), foam * 0.55);
                    float shore = 0.45 * smoothstep(15.0, 19.0, dd) * (1.0 - smoothstep(20.0, 25.0, dd)) * smoothstep(0.0, 2.5, _Stat.w)
                                * (0.6 + 0.4 * sin(atan2(dc.y, dc.x) * 9.0 + time * 1.5));
                    float sf = boil * smoothstep(-0.4, 0.9, bn + h * 0.3) + shore + env * smoothstep(0.5, 1.0, sin(ph2)) * 0.5;
                    col = lerp(col, float3(1.0, 0.90, 0.80) * (0.3 + 0.7 * day), saturate(sf) * 0.85);
                    float fog = 1.0 - exp(-t * 0.0035);
                    col = lerp(col, Sky(normalize(float3(rd.x, 0.002, rd.z)), sun, time) * 0.92, fog);
                }

                col = col / (1.0 + col * 0.35);
                float2 q = i.uv;
                col *= 0.55 + 0.45 * pow(max(16.0 * q.x * q.y * (1.0 - q.x) * (1.0 - q.y), 1e-5), 0.18);
                col = pow(max(col, 0.0), 0.95);
                #ifndef UNITY_COLORSPACE_GAMMA
                col = GammaToLinearSpace(col);
                #endif
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
