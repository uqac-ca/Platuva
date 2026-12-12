// Open sea, for the menu backdrop and around the island in game (built-in render pipeline)
// Four Gerstner waves moved on the GPU in world space, so the mesh can follow the camera without the sea moving
// Shading: deep/crest color lit by the sun, sky reflection by fresnel, sun glint, foam on crests, fade to the horizon
// Opaque and drawn by the main camera with the board: what lies under the waterline is hidden.
// In game (globals set by Board): lighter shallow water and foam where tiles come out of the sea, read from the
// camera depth texture (the sea has no shadow caster pass, so it is not in it), and the board grid on the water
Shader "Platuva/Ocean"
{
    Properties
    {
        _DeepColor ("Deep water", Color) = (0.02, 0.13, 0.22, 1)
        _CrestColor ("Wave crest water", Color) = (0.07, 0.36, 0.44, 1)
        _SkyColor ("Sky reflection", Color) = (0.55, 0.7, 0.85, 1)
        _HorizonColor ("Horizon", Color) = (0.75, 0.82, 0.88, 1)
        _FoamColor ("Foam", Color) = (0.92, 0.96, 1, 1)
        _WaveScale ("Wave size", Range(0, 2)) = 1
        _WaveSpeed ("Wave speed", Range(0, 3)) = 1
        _WaveFade ("Waves flatten past", Float) = 220
        _FoamHeight ("Foam from height", Float) = 0.45
        _Glint ("Sun glint sharpness", Float) = 600
        _GlintStrength ("Sun glint strength", Float) = 4
        _FadeStart ("Horizon fade start", Float) = 60
        _FadeEnd ("Horizon fade end", Float) = 700
        [Header(Ripples)]
        _Ripples ("Ripples (normal)", 2D) = "bump" {}
        _RippleStrength ("Ripple strength", Range(0, 1)) = 0.25
        _RippleFade ("Ripples fade past", Float) = 80
        [Header(Shore)]
        _ShallowColor ("Shallow water", Color) = (0.12, 0.46, 0.48, 1)
        _ShallowDepth ("Shallow over", Float) = 0.6
        _ShoreFoam ("Shore foam width", Float) = 0.12
        [Header(Board)]
        _GridColor ("Grid on the water", Color) = (0.85, 0.95, 1, 0.2)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            float4 _DeepColor, _CrestColor, _SkyColor, _HorizonColor, _FoamColor;
            float _WaveScale, _WaveSpeed, _WaveFade, _FoamHeight, _Glint, _GlintStrength, _FadeStart, _FadeEnd;
            sampler2D _Ripples;
            float _RippleStrength, _RippleFade;
            float4 _ShallowColor, _GridColor;
            float _ShallowDepth, _ShoreFoam;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            // Set by Board on the open sea: x hex size, y radius in cells, z line width, w on
            float4 _PlatuvaSeaGrid;
            // xz board center, w on
            float4 _PlatuvaSeaCenter;
            float4 _PlatuvaSeaCenterColor;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float height : TEXCOORD2;
                // Where the point was before the waves moved it: the grid stays still on the water
                float2 rest : TEXCOORD3;
                float4 screen : TEXCOORD4;
            };

            // xy direction, z steepness, w wavelength
            static const float4 Waves[4] =
            {
                float4(1.0, 0.35, 0.20, 21.0),
                float4(-0.45, 1.0, 0.17, 12.5),
                float4(0.75, -0.6, 0.14, 7.0),
                float4(-0.95, -0.3, 0.11, 3.9),
            };

            // Gerstner wave: points move in circles, crests get sharp, troughs wide
            float3 Gerstner(float4 wave, float3 p, float fade, inout float3 tangent, inout float3 binormal)
            {
                float steepness = wave.z * fade * _WaveScale;
                float k = UNITY_TWO_PI / wave.w;
                float speed = sqrt(9.8 / k) * _WaveSpeed;
                float2 d = normalize(wave.xy);
                float f = k * (dot(d, p.xz) - speed * _Time.y);
                float a = steepness / k;
                float s = sin(f);
                float c = cos(f);

                tangent += float3(-d.x * d.x * steepness * s, d.x * steepness * c, -d.x * d.y * steepness * s);
                binormal += float3(-d.x * d.y * steepness * s, d.y * steepness * c, -d.y * d.y * steepness * s);
                return float3(d.x * a * c, a * s, d.y * a * c);
            }

            v2f vert (appdata v)
            {
                v2f o;
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.rest = world.xz;
                // Far waves are smaller than a pixel and only flicker
                float fade = saturate(1.0 - distance(world.xz, _WorldSpaceCameraPos.xz) / _WaveFade);

                float3 tangent = float3(1, 0, 0);
                float3 binormal = float3(0, 0, 1);
                float3 offset = 0;
                for (int i = 0; i < 4; i++) offset += Gerstner(Waves[i], world, fade, tangent, binormal);
                world += offset;

                o.world = world;
                o.normal = normalize(cross(binormal, tangent));
                o.height = offset.y;
                o.pos = UnityWorldToClipPos(world);
                o.screen = ComputeScreenPos(o.pos);
                COMPUTE_EYEDEPTH(o.screen.z);
                return o;
            }

            // Distance to the nearest hex edge (pointy top hexes, as Hex.ToPosition), and the cell's ring
            float HexEdge(float2 xz, float size, out float ring, out float2 center)
            {
                float2 p = xz / size;
                float qf = 0.57735027 * p.x - 0.33333333 * p.y;
                float rf = 0.66666667 * p.y;
                float sf = -qf - rf;
                float rq = round(qf), rr = round(rf), rs = round(sf);
                float dq = abs(rq - qf), dr = abs(rr - rf), ds = abs(rs - sf);
                if (dq > dr && dq > ds) rq = -rr - rs;
                else if (dr > ds) rr = -rq - rs;
                center = size * float2(1.7320508 * (rq + rr * 0.5), 1.5 * rr);
                float2 l = xz - center;
                float d = max(abs(l.x), max(abs(0.5 * l.x + 0.8660254 * l.y), abs(-0.5 * l.x + 0.8660254 * l.y)));
                ring = max(abs(rq), max(abs(rr), abs(rq + rr)));
                return size * 0.8660254 - d;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 toCamera = _WorldSpaceCameraPos - i.world;
                float distanceToCamera = length(toCamera);
                float3 v = toCamera / distanceToCamera;
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 sun = _LightColor0.rgb;

                // Small ripples on top of the waves, gone in the distance where they would shimmer
                float t = _Time.y;
                float rippleFade = saturate(1.0 - distanceToCamera / _RippleFade) * _RippleStrength;
                float2 r1 = tex2D(_Ripples, i.world.xz * 0.21 + float2(t * 0.018, t * 0.011)).xy * 2 - 1;
                float2 r2 = tex2D(_Ripples, i.world.xz * 0.53 + float2(-t * 0.014, t * 0.024)).xy * 2 - 1;
                float3 n = normalize(i.normal + float3(r1.x + r2.x * 0.6, 0, r1.y + r2.y * 0.6) * rippleFade);

                // Body color: darker in troughs, lighter on crests, soft sun light
                float crest = saturate(i.height * 1.2 + 0.45);
                float3 body = lerp(_DeepColor.rgb, _CrestColor.rgb, crest);

                // Depth of water over what lies under it (the tiles), from the camera depth texture
                float sceneDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)));
                // Along the view ray, then straight down
                float under = max(0, sceneDepth - i.screen.z) * distanceToCamera / max(i.screen.z, 1e-3) * max(v.y, 0.05);
                float shallow = 1 - smoothstep(0, _ShallowDepth, under);
                body = lerp(body, _ShallowColor.rgb, shallow * 0.6);

                body *= 0.55 + 0.45 * saturate(dot(n, l)) * sun;

                // Grazing angles reflect the sky
                float fresnel = 0.03 + 0.97 * pow(1.0 - saturate(dot(n, v)), 5.0);
                float3 color = lerp(body, _SkyColor.rgb, fresnel);

                float3 h = normalize(l + v);
                color += sun * pow(saturate(dot(n, h)), _Glint) * _GlintStrength;

                float foam = smoothstep(_FoamHeight, _FoamHeight + 0.25, i.height * _WaveScale);
                // Lapping foam where the tiles meet the water, broken up and moving
                float lap = 0.5 + 0.5 * sin(t * 1.6 + (r1.x + r1.y) * 3.0 + i.rest.x * 1.7 + i.rest.y * 1.3);
                float shore = 1 - smoothstep(0, _ShoreFoam * (0.6 + 0.8 * lap), under);
                foam = max(foam, shore * saturate(0.55 + r2.x * 0.6));
                color = lerp(color, _FoamColor.rgb, foam * 0.8);

                // The board on the water: the first hex, then the grid lines inside the board
                if (_PlatuvaSeaGrid.x > 0)
                {
                    float2 xz = i.rest - _PlatuvaSeaCenter.xz;
                    float ring;
                    float2 center;
                    float edge = HexEdge(xz, _PlatuvaSeaGrid.x, ring, center);
                    float aa = fwidth(edge) * 1.2 + 1e-4;
                    float inside = step(ring, _PlatuvaSeaGrid.y + 0.01);

                    float first = (ring < 0.5) * _PlatuvaSeaCenter.w;
                    float rim = 1 - smoothstep(0.06, 0.06 + aa, edge);
                    color = lerp(color, _PlatuvaSeaCenterColor.rgb * (0.75 + 0.25 * saturate(dot(n, l))), first * lerp(0.45, 0.9, rim));

                    float width = _PlatuvaSeaGrid.z * 0.5;
                    float gridLine = (1 - smoothstep(width, width + aa, edge)) * inside * _PlatuvaSeaGrid.w * (1 - first);
                    color = lerp(color, _GridColor.rgb, gridLine * _GridColor.a);
                }

                // Melt into the sky at the horizon
                float haze = smoothstep(_FadeStart, _FadeEnd, distanceToCamera);
                color = lerp(color, _HorizonColor.rgb, haze);
                return fixed4(color, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
