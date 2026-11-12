// Open sea for the menu backdrop (built-in render pipeline)
// Four Gerstner waves moved on the GPU in world space, so the mesh can follow the camera without the sea moving
// Shading: deep/crest color lit by the sun, sky reflection by fresnel, sun glint, foam on crests, fade to the horizon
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
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            float4 _DeepColor, _CrestColor, _SkyColor, _HorizonColor, _FoamColor;
            float _WaveScale, _WaveSpeed, _WaveFade, _FoamHeight, _Glint, _GlintStrength, _FadeStart, _FadeEnd;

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
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 toCamera = _WorldSpaceCameraPos - i.world;
                float distanceToCamera = length(toCamera);
                float3 v = toCamera / distanceToCamera;
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 sun = _LightColor0.rgb;

                // Body color: darker in troughs, lighter on crests, soft sun light
                float crest = saturate(i.height * 1.2 + 0.45);
                float3 body = lerp(_DeepColor.rgb, _CrestColor.rgb, crest);
                body *= 0.55 + 0.45 * saturate(dot(n, l)) * sun;

                // Grazing angles reflect the sky
                float fresnel = 0.03 + 0.97 * pow(1.0 - saturate(dot(n, v)), 5.0);
                float3 color = lerp(body, _SkyColor.rgb, fresnel);

                float3 h = normalize(l + v);
                color += sun * pow(saturate(dot(n, h)), _Glint) * _GlintStrength;

                float foam = smoothstep(_FoamHeight, _FoamHeight + 0.25, i.height * _WaveScale);
                color = lerp(color, _FoamColor.rgb, foam * 0.75);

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
