// SupraNova - SeamlessWater (WaterLab): clear, depth-driven water for the CozyFluidSim surface.
// Written as a new shader so Claude's CozyFluidWater stays untouched.
//  - real water depth from the camera depth texture (surface height minus the reconstructed bottom)
//  - exponential absorption: clear pale aqua shallows -> turquoise -> deep blue
//  - refraction of the sand bottom through the URP Opaque Texture
//  - per-pixel soft shore foam band from the depth intersection (also rings every rock / prop)
//  - two scrolling, mip-mapped procedural normal maps, gentle Fresnel, soft clamped specular
//  - subtle soft caustics on the bottom, only in the shallows
//  - glassy darker-blue cross-section on the tile's side walls
Shader "SupraNova/SeamlessWater"
{
    Properties
    {
        _ShallowColor ("Shallow (in-scatter)", Color) = (0.62, 0.90, 0.86, 1)
        _MidColor ("Turquoise (in-scatter)", Color) = (0.10, 0.70, 0.74, 1)
        _DeepColor ("Deep (in-scatter)", Color) = (0.05, 0.30, 0.55, 1)
        _Absorb ("Absorption RGB per unit", Vector) = (1.5, 0.34, 0.24, 0)
        _ScatterDepth ("Scatter Depth", Float) = 1.25
        _DeepDepth ("Deep Depth", Float) = 2.2
        _NormalTex ("Ripple Normal (procedural)", 2D) = "bump" {}
        _NormalScaleA ("Ripple A Tiling", Float) = 0.22
        _NormalScaleB ("Ripple B Tiling", Float) = 0.53
        _NormalStrength ("Ripple Strength", Range(0,1)) = 0.35
        _SimNormal ("Sim Wave Normal Amount", Range(0,1)) = 0.35
        _Refract ("Refraction", Float) = 0.035
        _Gloss ("Gloss", Float) = 420
        _Spec ("Specular", Float) = 0.55
        _SpecClamp ("Specular Clamp", Float) = 0.7
        _FresnelAmt ("Fresnel Reflection", Range(0,1)) = 0.45
        _FoamWidth ("Shore Foam Width", Float) = 0.16
        _FoamAmount ("Foam Amount", Range(0,2)) = 1
        _SimFoam ("Simulated Wave Foam", Range(0,1)) = 0.45
        _Caustics ("Shallow Caustics", Range(0,1)) = 0.16
        _EdgeFade ("Edge Fade Depth", Float) = 0.035
        _SideTop ("Side Wall Top", Color) = (0.16, 0.62, 0.70, 1)
        _SideBottom ("Side Wall Bottom", Color) = (0.03, 0.17, 0.36, 1)
        [HDR] _GlowColor ("Night Glow", Color) = (0.25, 1.6, 2.6, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "SeamlessWater"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _MidColor, _DeepColor, _SideTop, _SideBottom, _GlowColor;
                float4 _Absorb, _NormalTex_ST;
                float _ScatterDepth, _DeepDepth, _NormalScaleA, _NormalScaleB, _NormalStrength, _SimNormal, _Refract;
                float _Gloss, _Spec, _SpecClamp, _FresnelAmt, _FoamWidth, _FoamAmount, _SimFoam, _Caustics, _EdgeFade;
            CBUFFER_END
            TEXTURE2D(_NormalTex); SAMPLER(sampler_NormalTex);
            TEXTURE2D(_FluidTex); SAMPLER(sampler_FluidTex);
            float4 _FluidRect, _FluidTexel;
            float _FluidTime, _CozyNight;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float3 sideN : TEXCOORD2;
                float side : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                float surfY : TEXCOORD5;
            };

            float4 FluidAt(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_FluidTex, sampler_FluidTex, uv, 0); }

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 pw = TransformObjectToWorld(i.positionOS.xyz);
                float4 fl = FluidAt(i.uv);
                float t = fl.x, w = fl.y;
                if (i.uv2.y > 0.5) pw.y = i.uv2.x > 0.5 ? t : t + w;
                else pw.y = t + w - 0.04 * (1.0 - smoothstep(0.001, 0.012, w));
                o.positionWS = pw;
                o.positionCS = TransformWorldToHClip(pw);
                o.uv = i.uv;
                o.sideN = TransformObjectToWorldNormal(i.normalOS);
                o.side = i.uv2.y;
                o.surfY = t + w;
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

            float3 BottomWS(float2 suv)
            {
                #if UNITY_REVERSED_Z
                    float raw = SampleSceneDepth(suv);
                #else
                    float raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, SampleSceneDepth(suv));
                #endif
                return ComputeWorldSpacePosition(suv, raw, UNITY_MATRIX_I_VP);
            }

            float3 RippleN(float2 xz, float t)
            {
                float2 ua = xz * _NormalScaleA + float2(t * 0.021, t * 0.013);
                float2 ub = float2(xz.x * 0.8 - xz.y * 0.6, xz.x * 0.6 + xz.y * 0.8) * _NormalScaleB + float2(-t * 0.017, t * 0.027);
                float3 na = SAMPLE_TEXTURE2D(_NormalTex, sampler_NormalTex, ua).xyz * 2.0 - 1.0;
                float3 nb = SAMPLE_TEXTURE2D(_NormalTex, sampler_NormalTex, ub).xyz * 2.0 - 1.0;
                // whiteout blend, tangent space z = up
                float3 n = normalize(float3(na.xy + nb.xy, na.z * nb.z));
                return float3(n.x, n.z, n.y); // to world (x, up, z)
            }

            float SoftCaustic(float2 p, float t)
            {
                float2 q = p * 1.15;
                float a = sin(q.x * 1.7 + t * 0.9 + sin(q.y * 1.3 + t * 0.6) * 1.6);
                float b = sin(q.y * 1.9 - t * 0.7 + sin(q.x * 1.5 - t * 0.5) * 1.6);
                float c = sin((q.x + q.y) * 1.2 + t * 0.4 + a);
                float v = 1.0 - abs(a + b + c) * 0.42;
                return pow(saturate(v), 6.0);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 pw = i.positionWS;
                float t = _TimeParameters.x;
                Light l = GetMainLight(TransformWorldToShadowCoord(pw));
                float sh = lerp(0.6, 1.0, l.shadowAttenuation);
                float3 v = normalize(_WorldSpaceCameraPos - pw);
                float night = saturate(_CozyNight);

                if (i.side > 0.5)
                {
                    if (dot(i.sideN, v) < 0.0) discard;
                    // glassy cross-section: lighter just under the surface, dark blue toward the bottom
                    float below = max(i.surfY - pw.y, 0.0);
                    float g = 1.0 - exp(-below * 0.9);
                    float3 wall = lerp(_SideTop.rgb, _SideBottom.rgb, g);
                    wall *= (0.75 + 0.25 * saturate(dot(normalize(i.sideN), l.direction) * 0.5 + 0.5)) * lerp(float3(1,1,1), l.color, 0.25);
                    wall += float3(0.9, 0.97, 1.0) * (1.0 - smoothstep(0.0, 0.06, below)) * 0.35;   // bright meniscus line at the top
                    float fresW = pow(1.0 - saturate(dot(normalize(i.sideN), v)), 3.0);
                    wall = lerp(wall, wall * 1.25 + 0.05, fresW * 0.4);
                    wall = lerp(wall, wall * float3(0.25, 0.4, 0.75), night * 0.8);
                    float wa = 0.9 * smoothstep(0.003, 0.04, i.surfY - pw.y + 0.04);
                    return half4(MixFog(wall, i.fogFactor), wa);
                }

                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 bot = BottomWS(suv);
                float dV = max(pw.y - bot.y, 0.0);                         // vertical water depth at this pixel
                float dRay = max(length(bot - pw), 0.0);                   // path length through the water
                dRay = min(dRay, dV * 3.0 + 0.05);

                // normals: two scrolling fine ripple maps + a little of the simulated wave slope
                float4 fl = FluidAt(i.uv);
                float cx = _FluidRect.z * _FluidTexel.x, cz = _FluidRect.w * _FluidTexel.y;
                float hl = dot(FluidAt(i.uv - float2(_FluidTexel.x, 0)).xy, float2(1, 1)), hr = dot(FluidAt(i.uv + float2(_FluidTexel.x, 0)).xy, float2(1, 1));
                float hd = dot(FluidAt(i.uv - float2(0, _FluidTexel.y)).xy, float2(1, 1)), hu = dot(FluidAt(i.uv + float2(0, _FluidTexel.y)).xy, float2(1, 1));
                float3 simN = normalize(float3((hl - hr) / (2.0 * cx) * _SimNormal, 1.0, (hd - hu) / (2.0 * cz) * _SimNormal));
                float3 rn = RippleN(pw.xz, t);
                float ripAmt = _NormalStrength * smoothstep(0.0, 0.12, dV);
                float3 n = normalize(simN + float3(rn.x, 0, rn.z) * ripAmt);

                // refraction: offset by the ripple normal, rejected if it would pick up something in front of the water
                float2 off = n.xz * _Refract * saturate(dV * 1.5);
                float2 ruv = suv + off;
                float3 botR = BottomWS(ruv);
                if (botR.y > pw.y) { ruv = suv; botR = bot; }
                float dR = max(pw.y - botR.y, 0.0);
                float pathR = min(max(length(botR - pw), 0.0), dR * 3.0 + 0.05);
                float3 under = SampleSceneColor(ruv);

                // subtle soft caustics on the bottom, only where the water is shallow
                float caus = SoftCaustic(botR.xz, t) * smoothstep(0.02, 0.2, dR) * exp(-dR * 1.6) * _Caustics * (1.0 - night);
                under += under * caus * l.color * 1.2;

                // exponential absorption + in-scattered water colour
                float path = lerp(dR, pathR, 0.5);
                float3 T = exp(-_Absorb.xyz * path);
                float sd = 1.0 - exp(-path / _ScatterDepth);
                float3 scat = lerp(_ShallowColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.55, sd));
                scat = lerp(scat, _DeepColor.rgb, smoothstep(0.55, 1.0, 1.0 - exp(-dR / _DeepDepth)) );
                float ndl = saturate(dot(n, l.direction));
                float3 light = (SampleSH(float3(0, 1, 0)) * 0.55 + l.color * (0.45 + 0.25 * ndl) * sh);
                float3 col = under * T + scat * light * (1.0 - T.g * 0.85 - 0.15 * T.b) ;

                // gentle Fresnel sky reflection (muted, never a mirror)
                float ndv = saturate(dot(n, v));
                float fres = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
                float3 sky = lerp(unity_FogColor.rgb, float3(0.78, 0.9, 0.97), 0.55);
                col = lerp(col, sky * lerp(1.0, 0.2, night), saturate(fres * _FresnelAmt) * smoothstep(0.0, 0.1, dV));

                // soft, broken specular: tight lobe on the ripples, clamped so it never blooms into a blotch
                float3 h = normalize(l.direction + v);
                float nh = saturate(dot(n, h));
                float spec = pow(nh, _Gloss) * _Spec + pow(nh, _Gloss * 0.12) * 0.03;
                spec *= 0.55 + 0.45 * smoothstep(0.35, 0.75, Noise3(float3(pw.xz * 1.7, t * 0.3)));
                col += l.color * min(spec, _SpecClamp) * l.shadowAttenuation * smoothstep(0.0, 0.08, dV);

                // shore foam: soft band from the depth intersection with a noisy, animated edge (rings rocks too)
                float fnz = Fbm(float3(pw.xz * 2.6, t * 0.25));
                float fnz2 = Noise3(float3(pw.xz * 7.0 + t * 0.15, t * 0.4));
                float band = 1.0 - smoothstep(0.0, _FoamWidth * (0.6 + 0.8 * fnz), dV);
                float foam = smoothstep(0.25, 0.65, band * (0.55 + 0.6 * fnz2));
                float lace = (1.0 - smoothstep(0.0, 0.035, abs(dV - _FoamWidth * (1.5 + 0.6 * fnz)))) * smoothstep(0.55, 0.75, fnz2) * 0.55;
                float simF = smoothstep(0.16, 0.42, fl.w + (fnz - 0.5) * 0.15) * _SimFoam;
                foam = saturate((foam + lace + simF * smoothstep(0.5, 0.8, fnz2 + 0.25)) * _FoamAmount);
                float3 foamCol = float3(0.97, 0.98, 0.96) * (SampleSH(float3(0, 1, 0)) * 0.55 + l.color * 0.6 * sh);
                col = lerp(col, foamCol, foam * 0.92);
                col += _GlowColor.rgb * foam * night * 0.6;

                col = min(col, 1.25);
                // seamless edge: the surface fades out per pixel as the depth reaches zero
                float alpha = saturate(smoothstep(0.0, _EdgeFade, dV) + foam * smoothstep(0.0, 0.006, dV));
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
