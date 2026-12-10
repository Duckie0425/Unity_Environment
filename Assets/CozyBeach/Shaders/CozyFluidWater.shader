// SupraNova - CozyFluidWater: the simulated water surface (CozyFluidSim).
// Vertices sit at sand + water depth; dry cells tuck under the sand. Colour by real depth
// (pale see-through shelf -> turquoise -> deep blue), refraction of the sand below via the URP Opaque
// Texture, sky reflection, sun glints, small ripples that follow the flow, simulated foam broken into
// bubbly streaks, a cyan glow at night and a translucent cross-section on the tile's sides.
// Colour properties use the same names as CozyWaterHLSL, so CozyLookApplier / Looks drive it too.
Shader "SupraNova/CozyFluidWater"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.62, 0.86, 0.80, 1)
        _MidColor ("Mid", Color) = (0.20, 0.70, 0.69, 1)
        _DeepColor ("Deep", Color) = (0.11, 0.49, 0.60, 1)
        _GreenColor ("Green drift (unused)", Color) = (0.25, 0.80, 0.55, 1)
        _GreenAmount ("Green Amount (unused)", Range(0,1)) = 0
        _ShallowAlpha ("Shallow Opacity", Range(0,1)) = 0.08
        _DeepAlpha ("Deep Opacity", Range(0,1)) = 0.8
        _DeepDepth ("Deep Depth", Float) = 1.5
        _RefractStrength ("Refraction Strength", Float) = 0.03
        _FoamWidth ("Foam Width (unused)", Range(0,0.4)) = 0.1
        _WaveLines ("Wave Lines (unused)", Range(0,2)) = 1
        _Gloss ("Gloss", Float) = 900
        _SpecBoost ("Specular Boost", Float) = 1.2
        _Ripples ("Ripple Detail", Range(0,1)) = 0.35
        _FoamAmount ("Foam Visibility", Range(0,2)) = 1
        [HDR] _GlowColor ("Night Glow", Color) = (0.25, 1.6, 2.6, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "FluidWater"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _MidColor, _DeepColor, _GreenColor, _GlowColor;
                float _GreenAmount, _ShallowAlpha, _DeepAlpha, _DeepDepth, _RefractStrength, _FoamWidth, _WaveLines;
                float _Gloss, _SpecBoost, _Ripples, _FoamAmount;
            CBUFFER_END
            TEXTURE2D(_FluidTex); SAMPLER(sampler_FluidTex);
            TEXTURE2D(_FluidVel); SAMPLER(sampler_FluidVel);
            float4 _FluidRect, _FluidTexel;
            float _FluidTime, _CozyNight;
            float4 _FluidCursor;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float3 sideN : TEXCOORD2;
                float side : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            float4 FluidAt(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_FluidTex, sampler_FluidTex, uv, 0); }

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 pw = TransformObjectToWorld(i.positionOS.xyz);
                float4 fl = FluidAt(i.uv);
                float t = fl.x, w = fl.y;
                if (i.uv2.y > 0.5) pw.y = i.uv2.x > 0.5 ? t : t + w;          // side wall from sand top to water top
                else pw.y = t + w - 0.04 * (1.0 - smoothstep(0.001, 0.012, w)); // dry cells tuck under the sand
                o.positionWS = pw;
                o.positionCS = TransformWorldToHClip(pw);
                o.uv = i.uv;
                o.sideN = TransformObjectToWorldNormal(i.normalOS);
                o.side = i.uv2.y;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash31(float3 p) { float3 p3 = frac(p * 0.1031); p3 += dot(p3, p3.zyx + 31.32); return frac((p3.x + p3.y) * p3.z); }
            float Noise3(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1,0,0)), f.x), lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x), lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float Fbm(float3 x) { return Noise3(x) * 0.55 + Noise3(x * 2.3 + 5.2) * 0.3 + Noise3(x * 5.1 + 1.7) * 0.15; }

            half4 frag (Varyings i) : SV_Target
            {
                float3 pw = i.positionWS;
                float4 fl = FluidAt(i.uv);
                float depth = fl.y, foam = fl.w;
                float4 vel = SAMPLE_TEXTURE2D_LOD(_FluidVel, sampler_FluidVel, i.uv, 0);
                float t = _FluidTime;
                Light l = GetMainLight(TransformWorldToShadowCoord(pw));
                float sh = lerp(0.55, 1.0, l.shadowAttenuation);
                float3 v = normalize(_WorldSpaceCameraPos - pw);

                // depth colour + opacity
                float3 wc = lerp(_ShallowColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.5, depth));
                wc = lerp(wc, _DeepColor.rgb, smoothstep(0.5, _DeepDepth, depth));
                float a = lerp(_ShallowAlpha, _DeepAlpha, smoothstep(0.15, _DeepDepth, depth));

                if (i.side > 0.5)
                {
                    if (dot(i.sideN, v) < 0.0) discard;   // only the walls facing the camera, never the far ones seen through the water
                    // cross-section of the water on the tile wall: bright translucent blue, lighter near the surface
                    float3 n = normalize(i.sideN);
                    float3 lit = wc * (SampleSH(n) + l.color * 0.35);
                    float3 side = lerp(lit * 0.85, lerp(lit, _ShallowColor.rgb, 0.25), 0.5);
                    side = MixFog(side, i.fogFactor);
                    return half4(side, 0.82 * smoothstep(0.005, 0.05, depth));
                }

                // surface normal from the simulated height + small ripples that drift with the flow
                float cx = _FluidRect.z * _FluidTexel.x, cz = _FluidRect.w * _FluidTexel.y;
                float sl = dot(FluidAt(i.uv - float2(_FluidTexel.x, 0)).xy, float2(1, 1)), sr = dot(FluidAt(i.uv + float2(_FluidTexel.x, 0)).xy, float2(1, 1));
                float sd = dot(FluidAt(i.uv - float2(0, _FluidTexel.y)).xy, float2(1, 1)), su = dot(FluidAt(i.uv + float2(0, _FluidTexel.y)).xy, float2(1, 1));
                float3 n = normalize(float3((sl - sr) / (2.0 * cx), 1.0, (sd - su) / (2.0 * cz)));
                float2 q = pw.xz * 2.2 - vel.xy * 0.35 * t * 0.15;
                float e = 0.08;
                float r0 = Fbm(float3(q, t * 0.6));
                float2 rg = float2(Fbm(float3(q + float2(e, 0), t * 0.6)) - r0, Fbm(float3(q + float2(0, e), t * 0.6)) - r0) / e;
                float rAmt = _Ripples * (0.35 + 0.65 * saturate(vel.w * 0.8)) * smoothstep(0.01, 0.15, depth);
                n = normalize(n - float3(rg.x, 0, rg.y) * 0.12 * rAmt);

                // refraction of the sand / objects under the water (needs URP Opaque Texture)
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float2 ruv = suv + n.xz * _RefractStrength * saturate(depth * 3.0);
                float3 under = SampleSceneColor(ruv);
                float3 trans = under * lerp(float3(1, 1, 1), wc * 1.15, saturate(depth * 1.2));
                float ndl = saturate(dot(n, l.direction));
                float3 body = wc * (0.78 + 0.3 * ndl * sh) * lerp(float3(1, 1, 1), l.color, 0.35);
                float3 col = lerp(trans, body, a);

                // sky reflection + sun glint
                float ndv = saturate(dot(n, v));
                float fres = 0.02 + 0.25 * pow(1.0 - ndv, 5.0);
                float3 sky = lerp(unity_FogColor.rgb, float3(1, 1, 1), 0.4);
                col = lerp(col, sky, fres);
                float3 h = normalize(l.direction + v);
                // sun glints: tight highlight broken into sparkles by the ripples (no big glare blob)
                float glint = pow(saturate(dot(n, h)), _Gloss) + pow(saturate(dot(n, h)), _Gloss * 0.08) * 0.05 * step(0.72, r0);
                col += l.color * glint * _SpecBoost * l.shadowAttenuation;

                // simulated foam, broken into bubbly streaks stretched along the flow
                float2 fq = pw.xz * 5.0;
                float2 fdir = vel.xy / max(vel.w, 0.2);
                fq += fdir * dot(fq, fdir) * -0.2;
                float fn = Fbm(float3(fq, t * 0.35));
                float fv = foam * _FoamAmount;
                float core = smoothstep(0.12, 0.28, fv + (fn - 0.5) * 0.14);            // crisp white band at the wave front
                float lace = smoothstep(0.58, 0.78, fn) * smoothstep(0.03, 0.1, fv) * (1.0 - core);   // bubbly swirls it leaves behind
                float bubbles = saturate(core + lace * 0.8);
                float3 foamCol = float3(0.97, 0.98, 0.96) * (SampleSH(float3(0, 1, 0)) * 0.6 + l.color * 0.7 * sh);
                col = lerp(col, foamCol, bubbles * 0.96);
                col += _GlowColor.rgb * bubbles * _CozyNight * 0.6;

                // thin water at the edge fades out softly; foam can stay visible on very thin water
                float cd = length(pw.xz - _FluidCursor.xy);
                col = lerp(col, float3(1, 1, 1), _FluidCursor.w * 0.55 * (1.0 - smoothstep(0.0, 0.05, abs(cd - _FluidCursor.z))));
                float edge = smoothstep(0.002, 0.035, depth);
                float alpha = max(edge, bubbles * smoothstep(0.0005, 0.006, depth));
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
