// SupraNova - CozyFluidSand: the simulated sand surface (CozyFluidSim).
// Vertices are lifted by the sand height texture; colour comes from the active Look's sand palette,
// darkened by the wet-sand memory, tinted by water depth, with caustics, soft dark pebbles,
// faint ripple marks and a glossy sheen on freshly wet sand. The skirt verts make the tile's sides.
Shader "SupraNova/CozyFluidSand"
{
    Properties
    {
        _Wrap ("Soft Wrap", Range(0,1)) = 0.4
        _Speckle ("Pebble Speckles", Range(0,1)) = 0.55
        _SpeckleScale ("Speckle Scale", Float) = 9
        _Ripple ("Ripple Marks", Range(0,2)) = 0.6
        _WetGloss ("Wet Sand Gloss", Range(0,1)) = 0.45
        _Caustics ("Caustics", Range(0,3)) = 1.2
        _SideColor ("Tile Side Colour", Color) = (0.86, 0.74, 0.6, 1)
        _Brightness ("Sand Brightness", Range(0.5,1.5)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Wrap, _Speckle, _SpeckleScale, _Ripple, _WetGloss, _Caustics, _Brightness;
            half4 _SideColor;
        CBUFFER_END
        TEXTURE2D(_FluidTex); SAMPLER(sampler_FluidTex);
        float4 _FluidRect, _FluidTexel;
        float _FluidBase;

        float4 FluidAt(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_FluidTex, sampler_FluidTex, uv, 0); }

        // object-space grid vertex -> displaced world position
        float3 FluidSandPos(float3 posOS, float2 uv, float2 uv2)
        {
            float3 pw = TransformObjectToWorld(posOS);
            float t = FluidAt(uv).x;
            pw.y = (uv2.y > 0.5 && uv2.x > 0.5) ? _FluidBase : t;
            return pw;
        }
        float3 FluidSandNormal(float2 uv)
        {
            float cx = _FluidRect.z * _FluidTexel.x, cz = _FluidRect.w * _FluidTexel.y;
            float l = FluidAt(uv - float2(_FluidTexel.x, 0)).x, r = FluidAt(uv + float2(_FluidTexel.x, 0)).x;
            float d = FluidAt(uv - float2(0, _FluidTexel.y)).x, u = FluidAt(uv + float2(0, _FluidTexel.y)).x;
            return normalize(float3((l - r) / (2.0 * cx), 1.0, (d - u) / (2.0 * cz)));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _CozyRimColor, _CozyRimDir, _CozyShadowWarm, _CozyCausticTint;
            float _CozyPaletteOn;
            float4 _FluidCursor;
            float4 _CozySandDry, _CozySandPale, _CozySandDamp, _CozySandWet, _CozySandShallow, _CozySandDeep, _CozySandPropTint;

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

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 pw = FluidSandPos(i.positionOS.xyz, i.uv, i.uv2);
                o.positionWS = pw;
                o.positionCS = TransformWorldToHClip(pw);
                o.uv = i.uv;
                o.sideN = TransformObjectToWorldNormal(i.normalOS);
                o.side = i.uv2.y;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Hash31(float3 p) { float3 p3 = frac(p * 0.1031); p3 += dot(p3, p3.zyx + 31.32); return frac((p3.x + p3.y) * p3.z); }
            float Noise3(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1,0,0)), f.x), lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x), lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float Fbm(float3 x) { return Noise3(x) * 0.6 + Noise3(x * 2.7 + 5.2) * 0.3 + Noise3(x * 6.1 + 1.7) * 0.1; }
            float Caustic(float2 xz, float t)
            {
                float2 w = xz * 0.9 + float2(Noise3(float3(xz * 0.3, t * 0.1)), Noise3(float3(xz * 0.3 + 7.7, t * 0.1))) * 1.6;
                float a = Noise3(float3(w * 1.7, t * 0.45));
                float b = Noise3(float3(w * 1.7 + 13.1, t * 0.38 + 4.0));
                return pow(saturate(1.0 - abs(a - b) * 7.0), 3.0);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 pw = i.positionWS;
                bool on = _CozyPaletteOn > 0.5;
                float3 dry = on ? _CozySandDry.rgb : float3(0.79, 0.50, 0.30);
                float3 pale = on ? _CozySandPale.rgb : float3(0.83, 0.56, 0.36);
                float3 damp = on ? _CozySandDamp.rgb : float3(0.60, 0.38, 0.22);
                float3 wetC = on ? _CozySandWet.rgb : float3(0.34, 0.20, 0.10);
                float3 shal = on ? _CozySandShallow.rgb : float3(0.67, 0.45, 0.26);
                float3 deep = on ? _CozySandDeep.rgb : float3(0.42, 0.28, 0.15);

                float4 fl = FluidAt(i.uv);
                float depth = fl.y, wet = fl.z;
                float3 n;
                float3 albedo;
                float gloss = 0.0;
                if (i.side > 0.5)
                {
                    // tile side: light packed sand with soft horizontal strata
                    n = normalize(i.sideN);
                    float strata = Noise3(float3(pw.x * 0.4 + pw.z * 0.4, pw.y * 3.0, 1.0));
                    albedo = _SideColor.rgb * (on ? _CozySandPropTint.rgb : float3(1, 1, 1)) * (0.92 + 0.12 * strata);
                }
                else
                {
                    n = FluidSandNormal(i.uv);
                    float pn = Fbm(float3(pw.xz * 0.22, 2.0));
                    float3 top = lerp(dry, pale, pn);
                    // wet memory: fresh = dark & glossy, drying back through damp to dry
                    float3 c = lerp(top, damp, smoothstep(0.0, 0.7, wet) * 0.85);
                    c = lerp(c, lerp(damp, wetC, 0.3), smoothstep(0.85, 1.0, wet) * 0.5);
                    gloss = smoothstep(0.7, 1.0, wet) * (1.0 - smoothstep(0.02, 0.15, depth));
                    // under water: lighter shelf sand, darker in the deep
                    float under = smoothstep(0.0, 0.05, depth);
                    float3 sub = lerp(shal, deep, smoothstep(0.35, 1.6, depth));
                    c = lerp(c, sub, under);
                    // grain variation + soft dark pebbles
                    c *= 1.0 + (Fbm(pw * 1.6) - 0.5) * 0.14;
                    // wrack line: pebbles and bits washed up where the highest waves stop (a band on the sand height)
                    float wh = fl.x + (Noise3(float3(pw.xz * 0.6, 9.0)) - 0.5) * 0.06;
                    float wrack = smoothstep(0.17, 0.2, wh) * (1.0 - smoothstep(0.24, 0.29, wh)) * (0.5 + 0.5 * Noise3(float3(pw.xz * 1.3, 5.0)));
                    float2 suv = float2(pw.x * 0.8 + pw.z * 0.6, -pw.x * 0.6 + pw.z * 0.8) * _SpeckleScale;
                    float2 sId = floor(suv), sf = frac(suv);
                    float dots = 0.0;
                    [unroll] for (int sy = -1; sy <= 1; sy++)
                    [unroll] for (int sx = -1; sx <= 1; sx++)
                    {
                        float2 so = float2(sx, sy);
                        if (Hash21(sId + so) > 0.16 + wrack * 0.5) continue;
                        float2 cc = so + 0.2 + 0.6 * float2(Hash21(sId + so + 7.1), Hash21(sId + so + 3.7));
                        float r = 0.1 + 0.14 * Hash21(sId + so + 1.3) + wrack * 0.08;
                        float aa = max(fwidth(suv.x), 1e-4) * 1.2;
                        dots = max(dots, 1.0 - smoothstep(r - aa, r + aa, length(sf - cc)));
                    }
                    float sMod = max(smoothstep(0.35, 0.75, Fbm(pw * 0.35 + 3.0)), wrack * 1.4);      // pebbles gather in patches and on the wrack line
                    c = lerp(c, c * float3(0.42, 0.36, 0.32), _Speckle * dots * sMod * saturate(1.0 - fwidth(suv.x) * 1.5));
                    // faint ripple marks on wet and submerged sand
                    float2 rq = pw.xz;
                    float ph = dot(rq, float2(0.35, 1.0) * 3.2) + Noise3(float3(rq * 0.3, 1.3)) * 6.0;
                    float rfade = _Ripple * saturate(wet + under) * (0.4 + 0.6 * Noise3(float3(rq * 0.4, 4.0))) * saturate(1.0 - fwidth(ph) * 0.45);
                    n = normalize(n + float3(-cos(ph) * 0.35, 0, -cos(ph)) * 0.06 * rfade);
                    c *= 1.0 - 0.06 * rfade * (0.5 + 0.5 * sin(ph));
                    // grain: sand-grain normal noise + albedo variation + tiny glints, faded when grains are sub-pixel
                    float3 gp = pw * 38.0;
                    float g0 = Noise3(gp), ge = 0.35;
                    float3 gg = float3(Noise3(gp + float3(ge, 0, 0)) - g0, Noise3(gp + float3(0, ge, 0)) - g0, Noise3(gp + float3(0, 0, ge)) - g0) / ge;
                    float gfade = saturate(1.0 - length(fwidth(gp)) * 0.35);
                    n = normalize(n - gg * 0.22 * gfade);
                    float coarse = Noise3(pw * 9.0);
                    c *= 1.0 + ((g0 - 0.5) * 0.16 * gfade + (coarse - 0.5) * 0.08);
                    gloss = max(gloss, step(0.93, Hash21(floor(pw.xz * 60.0))) * 0.35 * gfade);   // sparkling grains
                    // faint wind micro-ripples on dry sand (the raked ridges themselves are real geometry)
                    float mph = dot(pw.xz, float2(0.62, 0.78)) * 11.0 + Noise3(float3(pw.xz * 0.8, 2.0)) * 5.0;
                    float mfade = (1.0 - saturate(wet + under)) * saturate(1.0 - fwidth(mph) * 0.5) * (0.4 + 0.6 * Noise3(float3(pw.xz * 0.5, 8.0)));
                    n = normalize(n + float3(-cos(mph) * 0.62, 0, -cos(mph) * 0.78) * 0.05 * mfade);
                    albedo = c * _Brightness;
                }

                float4 shadowCoord = TransformWorldToShadowCoord(pw);
                Light l = GetMainLight(shadowCoord);
                float atten = l.shadowAttenuation * l.distanceAttenuation;
                float ndl = dot(n, l.direction);
                float wrap = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                float3 v = normalize(_WorldSpaceCameraPos - pw);
                float3 h = normalize(l.direction + v);
                float spec = pow(saturate(dot(n, h)), lerp(20.0, 160.0, gloss)) * lerp(0.03, 0.9 * _WetGloss, gloss);
                float ao = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoF = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                    ao = aoF.indirectAmbientOcclusion;
                #endif
                half3 col = albedo * (l.color * wrap * atten + SampleSH(n) * ao) + l.color * spec * atten;
                col += albedo * _CozyShadowWarm.rgb * (1.0 - atten * saturate(ndl + 0.2)) * _CozyShadowWarm.a * ao;
                float3 rimDir = normalize(_CozyRimDir.xyz + float3(0, 0.001, 0));
                col += albedo * _CozyRimColor.rgb * saturate(dot(n, rimDir)) * _CozyRimColor.a * 0.3;
                if (i.side < 0.5 && depth > 0.003)
                {
                    float2 cq = pw.xz * 1.6;
                    float c = Caustic(cq, _TimeParameters.x) * smoothstep(0.003, 0.08, depth) * (1.0 - saturate(depth / 2.2)) * saturate(1.0 - length(fwidth(cq)) * 2.5);
                    col += lerp(_CozyCausticTint.rgb, float3(1, 1, 1), 0.5) * c * _Caustics * atten * 0.55 * (1.0 - smoothstep(0.6, 2.4, depth));
                }
                if (i.side < 0.5)
                {
                    float cd = length(pw.xz - _FluidCursor.xy);
                    col = lerp(col, float3(1, 1, 1), _FluidCursor.w * 0.55 * (1.0 - smoothstep(0.0, 0.05, abs(cd - _FluidCursor.z))));
                }
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vertShadow (Attributes i)
            {
                Varyings o;
                float3 pw = FluidSandPos(i.positionOS.xyz, i.uv, i.uv2);
                float3 nw = i.uv2.y > 0.5 ? TransformObjectToWorldNormal(i.normalOS) : FluidSandNormal(i.uv);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - pw);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(pw, nw, ld));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }
            half4 fragShadow (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vertDepth (Attributes i) { Varyings o; o.positionCS = TransformWorldToHClip(FluidSandPos(i.positionOS.xyz, i.uv, i.uv2)); return o; }
            half4 fragDepth (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; float side : TEXCOORD2; };
            Varyings vertDN (Attributes i)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(FluidSandPos(i.positionOS.xyz, i.uv, i.uv2));
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv; o.side = i.uv2.y;
                return o;
            }
            half4 fragDN (Varyings i) : SV_Target
            {
                float3 n = i.side > 0.5 ? normalize(i.normalWS) : FluidSandNormal(i.uv);
                return half4(NormalizeNormalPerPixel(n), 0.0);
            }
            ENDHLSL
        }
    }
}
