// SupraNova - cozy shallow-ocean glass water (v3). Hand-written URP HLSL.
// Smooth rippled glass: analytic wave normals + ripple noise, refraction via URP Opaque Texture,
// shallow aqua -> turquoise -> teal/blue with a slow noise-driven drift toward green,
// caustics, glossy spec + sparkles, soft white foam at the shore (depth baked in UV0.x by the builder),
// foam rings + spreading ripple rings around rocks (_Rock0.._Rock5 = xz, waterline radius),
// and bioluminescent cyan foam / wave edges at night (_CozyNight global, set by CozyLightingMode).
Shader "SupraNova/CozyWaterHLSL"
{
    Properties
    {
        _ShallowColor ("Shallow (clear aqua)", Color) = (0.80, 0.97, 0.93, 1)
        _MidColor ("Mid (vivid turquoise)", Color) = (0.12, 0.80, 0.80, 1)
        _DeepColor ("Deep (teal blue)", Color) = (0.06, 0.45, 0.62, 1)
        _GreenColor ("Green drift", Color) = (0.25, 0.80, 0.55, 1)
        _GreenAmount ("Green Drift Amount", Range(0,1)) = 0.45
        _ShallowAlpha ("Shallow Opacity", Range(0,1)) = 0.04
        _DeepAlpha ("Deep Opacity", Range(0,1)) = 0.78
        _DeepDepth ("Deep Depth", Float) = 2.3
        _WaveHeight ("Wave Height", Float) = 0.07
        _Refraction ("Use Refraction (needs Opaque Texture)", Range(0,1)) = 1
        _RefractStrength ("Refraction Strength", Float) = 0.025
        _Gloss ("Gloss", Float) = 260
        _SpecBoost ("Specular Boost", Float) = 3
        _FoamWidth ("Shore Foam Width", Range(0,0.4)) = 0.085
        _WaveLines ("Wave Line Strength", Range(0,2)) = 0.95
        [HDR] _GlowColor ("Night Glow (bioluminescence)", Color) = (0.25, 1.6, 2.6, 1)
        _Rock0 ("Rock 0 (x, z, radius)", Vector) = (0, 0, -1, 0)
        _Rock1 ("Rock 1", Vector) = (0, 0, -1, 0)
        _Rock2 ("Rock 2", Vector) = (0, 0, -1, 0)
        _Rock3 ("Rock 3", Vector) = (0, 0, -1, 0)
        _Rock4 ("Rock 4", Vector) = (0, 0, -1, 0)
        _Rock5 ("Rock 5", Vector) = (0, 0, -1, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "CozyWater"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _MidColor, _DeepColor, _GreenColor, _GlowColor;
                float _GreenAmount, _ShallowAlpha, _DeepAlpha, _DeepDepth, _WaveHeight;
                float _Refraction, _RefractStrength, _Gloss, _SpecBoost, _FoamWidth, _WaveLines;
                float4 _Rock0, _Rock1, _Rock2, _Rock3, _Rock4, _Rock5;
            CBUFFER_END
            float _CozyNight;
            // finger trail / splashes (CozyWaterTrail): xy = position, z = birth time, w = 1 trail point, 2 splash
            float4 _CozyTrail[48];
            float _CozyTrailOn;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float2 data       : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                float3 normalWS   : TEXCOORD4;
                float  swash      : TEXCOORD5;
                float  rising     : TEXCOORD6;
            };

            Varyings vert (Attributes i)
            {
                float depth = i.uv.x;
                float mask = i.uv.y * saturate(depth * 1.5);
                float t = _TimeParameters.x;
                float3 p = i.positionOS.xyz;
                float a1 = p.x * 0.9 + t * 1.2, a2 = p.z * 1.3 + t * 0.9 + 1.3, a3 = (p.x - p.z) * 2.1 + t * 2.0;
                float w = sin(a1) * 0.6 + sin(a2) * 0.4 + sin(a3) * 0.25;
                float dwdx = cos(a1) * 0.54 + cos(a3) * 0.525;
                float dwdz = cos(a2) * 0.52 - cos(a3) * 0.525;
                float amp = _WaveHeight * mask;
                p.y += w * amp;
                // swash: the whole water surface gently rises and falls, so the waterline laps up the sand and back
                // surge measured from the Sandcastle video: one wave every ~5 s, rushes up in ~30% of the cycle,
                // drains over the rest; strongest in the shallows so a thin sheet runs up the beach and back
                float ph = frac(t / 5.0 + p.z * 0.012 + sin(p.z * 0.09) * 0.04);
                float runup = ph < 0.3 ? smoothstep(0.0, 0.3, ph) : 1.0 - pow(smoothstep(0.3, 1.0, ph), 0.8);
                float shoreW = 1.0 - saturate(depth / 1.1);
                float swash = (-0.07 + 0.29 * runup) * shoreW * i.uv.y + sin(t * 1.3 + p.z * 0.4) * 0.012 * i.uv.y;
                p.y += swash;
                VertexPositionInputs vp = GetVertexPositionInputs(p);
                Varyings o;
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.screenPos = ComputeScreenPos(vp.positionCS);
                o.data = float2(depth, w * mask);
                o.fogFactor = ComputeFogFactor(vp.positionCS.z);
                o.normalWS = normalize(float3(-dwdx * amp, 1.0, -dwdz * amp));
                o.swash = swash;
                o.rising = ph < 0.32 ? 1.0 - ph / 0.32 * 0.4 : saturate(1.0 - (ph - 0.32) * 3.0) * 0.6;
                return o;
            }

            float WHash31(float3 p) { float3 p3 = frac(p * 0.1031); p3 += dot(p3, p3.zyx + 31.32); return frac((p3.x + p3.y) * p3.z); } // well-distributed hash (no visible repeats)
            float WNoise(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(WHash31(i), WHash31(i + float3(1,0,0)), f.x), lerp(WHash31(i + float3(0,1,0)), WHash31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(WHash31(i + float3(0,0,1)), WHash31(i + float3(1,0,1)), f.x), lerp(WHash31(i + float3(0,1,1)), WHash31(i + float3(1,1,1)), f.x), f.y), f.z);
            }

            float2 WHash22(float2 p) { float3 a = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); a += dot(a, a.yzx + 33.33); return frac((a.xx + a.yz) * a.zy); }
            // soft round anti-aliased points: distance to a jittered cell centre, sized with fwidth, twinkling over time
            float SoftPoints(float2 uv, float t, float density, float radius)
            {
                float2 cellId = floor(uv); float2 fu = frac(uv);
                float best = 0.0;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 o = float2(x, y);
                    float2 h = WHash22(cellId + o);
                    if (h.x > density) continue;
                    float2 c = o + 0.15 + 0.7 * WHash22(cellId + o + 17.3);
                    float dist = length(fu - c);
                    float tw = 0.5 + 0.5 * sin(t * (2.0 + 3.0 * h.y) + h.y * 40.0);
                    float r = radius * (0.6 + 0.4 * h.y);
                    best = max(best, (1.0 - smoothstep(r * 0.25, r, dist)) * tw * tw);
                }
                return best;
            }

            void RockRing(float4 r, float2 xz, float t, float wob, inout float foam, inout float ripple, inout float2 rippleN)
            {
                if (r.z <= 0.0) return;
                float2 dv = xz - r.xy;
                float dist = length(dv);
                float dd = dist - r.z;
                foam = max(foam, 1.0 - smoothstep(0.0 + 0.03 * wob, 0.09 + 0.04 * wob, dd));
                float ph = dd * 1.2 - t * 0.45;
                float ringW = exp(-max(dd, 0.0) * 0.5) * step(0.0, dd);
                float fw = max(fwidth(ph), 1e-4);
                float brk = smoothstep(0.42, 0.72, WNoise(float3(xz * 2.1 + r.xy, t * 0.35))) * smoothstep(0.3, 0.6, WNoise(float3(xz * 5.3, t * 0.6 + 2.0)));
                ringW *= exp(-max(dd, 0.0) * 0.9) * step(dd, 1.8);
                float ring = (1.0 - smoothstep(0.05, 0.2 + fw * 1.5, abs(frac(ph + WNoise(float3(xz * 1.7, t * 0.2)) * 0.35) - 0.5))) * ringW * brk * 0.3;
                ripple = max(ripple, ring);
                rippleN += (dv / max(dist, 1e-3)) * cos(ph * 6.2831) * ringW * 0.18;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float depth = max(i.data.x + i.swash, 0.0);
                float crest = saturate(i.data.y * 0.8);
                float ds_pre = smoothstep(0.0, 1.0, saturate(max(i.data.x, 0.0) / _DeepDepth));
                float3 posWS = i.positionWS;
                float t = _TimeParameters.x;
                float night = saturate(_CozyNight);

                // smooth rippled-glass normal
                float2 q = posWS.xz;
                // non-repeating ripples: gradients of two drifting noise octaves (domain-warped, rotated) instead of sine waves
                float2 wq = q + float2(WNoise(float3(q * 0.21, t * 0.07)), WNoise(float3(q * 0.21 + 5.3, t * 0.07))) * 2.4;
                float2 qa = float2(wq.x * 0.80 + wq.y * 0.60, -wq.x * 0.60 + wq.y * 0.80) * 1.25 + float2(t * 0.22, t * 0.15);
                float2 qb = float2(wq.x * 0.31 - wq.y * 0.95, wq.x * 0.95 + wq.y * 0.31) * 2.9 - float2(t * 0.31, -t * 0.12);
                const float ee = 0.12;
                float na = WNoise(float3(qa, t * 0.35)), nb = WNoise(float3(qb, t * 0.5 + 3.0));
                float r1 = ((WNoise(float3(qa + float2(ee, 0), t * 0.35)) - na) + (WNoise(float3(qb + float2(ee, 0), t * 0.5 + 3.0)) - nb) * 0.55) / ee * 0.8;
                float r2 = ((WNoise(float3(qa + float2(0, ee), t * 0.35)) - na) + (WNoise(float3(qb + float2(0, ee), t * 0.5 + 3.0)) - nb) * 0.55) / ee * 0.8;
                float r3 = 0.0;
                float wob = 0.5 * sin(posWS.x * 1.7 + t * 1.5) + 0.5 * sin(posWS.z * 1.4 - t * 1.2);
                float rockFoam = 0.0, ripple = 0.0;
                float2 rippleN = float2(0, 0);
                RockRing(_Rock0, q, t, wob, rockFoam, ripple, rippleN);
                RockRing(_Rock1, q, t, wob, rockFoam, ripple, rippleN);
                RockRing(_Rock2, q, t, wob, rockFoam, ripple, rippleN);
                RockRing(_Rock3, q, t, wob, rockFoam, ripple, rippleN);
                RockRing(_Rock4, q, t, wob, rockFoam, ripple, rippleN);
                RockRing(_Rock5, q, t, wob, rockFoam, ripple, rippleN);
                // finger trail: foamy wake right behind the finger + ripple rings spreading out; clicks make bigger splash rings
                if (_CozyTrailOn > 0.5)
                {
                    [loop] for (int ti = 0; ti < 48; ti++)
                    {
                        float4 tp = _CozyTrail[ti];
                        float age = t - tp.z;
                        if (tp.w < 0.5 || age < 0.0 || age > 4.5) continue;
                        float big = tp.w > 1.5 ? 1.0 : 0.0;
                        float dd = length(q - tp.xy);
                        float froth = 0.6 + 0.4 * WNoise(float3(q * 6.0, t * 2.0 + ti));
                        float core = (1.0 - smoothstep(0.0, 0.14 + age * 0.06 + big * 0.25, dd)) * exp(-age * (1.8 - big * 0.6)) * froth;
                        float ringR = 0.15 + age * (0.8 + big * 0.7);
                        float rw = 0.05 + age * 0.05;
                        float ringv = (1.0 - smoothstep(0.0, rw, abs(dd - ringR))) * exp(-age * (1.2 - big * 0.4)) * (1.0 + big);
                        float ring2 = big * (1.0 - smoothstep(0.0, rw, abs(dd - ringR * 0.6))) * exp(-age * 1.4);
                        rockFoam = max(rockFoam, saturate(core * 0.95 + (ringv + ring2) * 0.3));
                        ripple = max(ripple, saturate(ringv + ring2));
                        float2 dirv = (q - tp.xy) / max(dd, 1e-3);
                        rippleN += dirv * (ringv + ring2) * 0.22 * cos((dd - ringR) * 25.0);
                    }
                }
                float calm = lerp(0.45, 1.0, ds_pre);
                float3 n = normalize(i.normalWS + float3((r1 * 0.055 + r3 * 0.02) * calm + rippleN.x * 0.6, 0.0, (r2 * 0.055 + r3 * 0.02) * calm + rippleN.y * 0.6));

                Light mainLight = GetMainLight();
                float3 ld = mainLight.direction;
                float3 lightCol = mainLight.color;
                float3 viewDir = normalize(_WorldSpaceCameraPos - posWS);
                float3 halfDir = normalize(ld + viewDir);

                // colour: clear aqua -> vivid turquoise -> teal/blue, with slow drift toward green
                float d = saturate(depth / _DeepDepth);
                float ds = smoothstep(0.0, 1.0, d);
                float3 tint = d < 0.45 ? lerp(_ShallowColor.rgb, _MidColor.rgb, d / 0.45) : lerp(_MidColor.rgb, _DeepColor.rgb, (d - 0.45) / 0.55);
                float gn = WNoise(float3(posWS.xz * 0.09, t * 0.05)) * 0.7 + WNoise(float3(posWS.xz * 0.23 + 3.1, t * 0.08)) * 0.3;
                tint = lerp(tint, _GreenColor.rgb * lerp(1.0, 0.7, ds), smoothstep(0.4, 0.85, gn) * _GreenAmount * (0.3 + 0.7 * saturate(d * 2.0)) * (1.0 - 0.8 * night));
                tint = lerp(tint, tint * float3(0.12, 0.2, 0.42), night);
                float ndl = saturate(dot(n, ld));
                float3 body = tint * (0.82 + 0.25 * ndl);
                float opacity = lerp(_ShallowAlpha, _DeepAlpha, ds);

                // caustic shimmer on the surface in shallows
                float2 cw = posWS.xz * 0.9 + float2(WNoise(float3(posWS.xz * 0.3, t * 0.1)), WNoise(float3(posWS.xz * 0.3 + 7.7, t * 0.1))) * 1.6;
                float ca = WNoise(float3(cw * 1.7, t * 0.45)), cb = WNoise(float3(cw * 1.7 + 13.1, t * 0.38 + 4.0));
                float caus = pow(saturate(1.0 - abs(ca - cb) * 7.0), 3.0) * 0.8 * (1.0 - ds) * (1.0 - night) * smoothstep(0.02, 0.35, depth) * 0.6;

                // gloss, sparkle, fresnel
                float nh = saturate(dot(n, halfDir));
                float spec = min(pow(nh, _Gloss) * _SpecBoost + pow(nh, 40.0) * 0.06, 2.0);
                // sparkles: rotated + jittered UVs (no grid), soft round points, fade with distance and grazing view
                float2 spUv = float2(posWS.x * 0.866 - posWS.z * 0.5, posWS.x * 0.5 + posWS.z * 0.866) * 5.0 + float2(t * 0.15, -t * 0.1);
                float pts = SoftPoints(spUv, t, 0.22, 0.32);
                float camDist = length(_WorldSpaceCameraPos - posWS);
                float spFade = saturate(1.0 - camDist / 70.0) * smoothstep(0.05, 0.35, dot(i.normalWS, viewDir));
                float sparkle = pts * spFade * saturate(crest * 0.6 + 0.3) * pow(nh, 6.0) * 0.5;
                float cell = SoftPoints(spUv * 0.7 + 9.1, t * 0.6, 0.12, 0.28) * spFade;
                float fres = pow(1.0 - saturate(dot(n, viewDir)), 4.0);

                // soft white foam: shore line + second broken line + rock rings
                float fe = _FoamWidth * (0.45 + 1.1 * i.rising) + 0.03 * wob;
                float lipBreak = 0.65 + 0.35 * WNoise(float3(posWS.xz * 3.5, t * 1.5));
                float shoreFoam = (1.0 - smoothstep(fe - 0.035, fe + 0.035, depth)) * lerp(0.55, 1.0, i.rising) * lipBreak;
                // wave lines rolling in toward the shore, growing brighter as they arrive, broken up by noise
                float line2 = 0.0;
                [unroll] for (int wv = 0; wv < 2; wv++)
                {
                    float wp = frac(t / 5.0 + posWS.z * 0.012 + wv * 0.5 + WNoise(float3(posWS.xz * 0.12, 3.0 + wv)) * 0.08);   // arrives as the surge starts
                    float target = (1.0 - wp) * 0.5 + 0.03;
                    float lw = 0.02 + 0.06 * wp * wp;
                    float brk = smoothstep(0.35, 0.6, WNoise(float3(posWS.xz * 0.9 + wv * 7.0, t * 0.15)));
                    line2 = max(line2, (1.0 - smoothstep(0.0, lw, abs(depth - target))) * smoothstep(0.0, 0.25, wp) * (1.0 - smoothstep(0.92, 1.0, wp)) * (0.35 + 0.65 * wp) * brk * (wv == 0 ? 1.0 : 0.4));
                }
                float f = saturate(shoreFoam + line2 * _WaveLines + rockFoam);
                // crests only glow in sparse, noise-broken patches (the wave crests come from regular sines and tiled into a grid)
                float crestN = crest * smoothstep(0.6, 0.85, WNoise(float3(posWS.xz * 0.55, t * 0.25))) * smoothstep(0.4, 0.7, WNoise(float3(posWS.xz * 1.9 + 4.2, t * 0.4)));
                float edgeGlow = saturate(f + crestN * 0.35 * saturate(1.0 - d * 0.8) + ripple * 0.12);

                float3 hi = float3(1, 1, 1);
                float3 foamCol = lerp(hi, _GlowColor.rgb, night);
                float3 col;
                float alpha;
                if (_Refraction > 0.5)
                {
                    float2 suv = i.screenPos.xy / i.screenPos.w;
                    float2 ruv = suv + (n.xz - i.normalWS.xz) * _RefractStrength * (0.4 + ds) * 3.0;
                    float3 sceneCol = SampleSceneColor(ruv);
                    float3 absorb = lerp(float3(1, 1, 1), lerp(_MidColor.rgb * 1.3, tint * 1.25, saturate(d * 1.5)), saturate(0.3 + d * 1.6) * smoothstep(0.0, 0.12, depth));
                    float3 through = min(sceneCol, 1.1) * absorb;
                    col = lerp(through, body, opacity);
                    col += caus * 0.18 * lightCol * lerp(float3(1,1,1), _MidColor.rgb, 0.4);
                    col = lerp(col, lerp(hi, tint, night), fres * 0.1);
                    col += min(spec * lerp(0.06, 1.0, ds * ds) + sparkle * lerp(0.3, 1.0, ds), 0.3) * lightCol;
                    col += ripple * 0.06 * lerp(hi, _GlowColor.rgb * 0.6, night);
                    col = lerp(col, foamCol, f);
                    col += _GlowColor.rgb * night * (edgeGlow * 0.6 + sparkle * 0.5 + cell * saturate(1.0 - d) * 0.15);
                    alpha = 1.0;
                }
                else
                {
                    col = body; alpha = opacity;
                    col = lerp(col, hi, caus * 0.6); alpha = saturate(alpha + caus * 0.25);
                    col = lerp(col, hi, fres * 0.3); alpha = saturate(alpha + fres * 0.25);
                    col += min(spec * lerp(0.06, 1.0, ds * ds) + sparkle * lerp(0.3, 1.0, ds), 0.55) * lightCol; alpha = saturate(alpha + saturate(spec + sparkle));
                    col += ripple * 0.15; alpha = saturate(alpha + ripple * 0.15);
                    col = lerp(col, foamCol, f); alpha = lerp(alpha, 1.0, f);
                    col += _GlowColor.rgb * night * edgeGlow * 0.6;
                }
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
