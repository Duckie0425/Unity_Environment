// SupraNova - CozyLit v3: smooth stylized-realistic lit shader for the cozy beach.
// Vertex colors, soft wrap diffuse, procedural albedo + normal noise, speckles, soft spec,
// warm lifted shadows, lavender rim (global, set by CozyLightingMode), caustics below the water line,
// emission, and additional (torch / lantern) point lights.
Shader "SupraNova/CozyLit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Wrap ("Soft Wrap", Range(0,1)) = 0.45
        _Noise ("Albedo Noise", Range(0,1)) = 0.2
        _NoiseScale ("Albedo Noise Scale", Float) = 1.5
        _Bump ("Normal Noise", Range(0,1)) = 0.2
        _BumpScale ("Normal Noise Scale", Float) = 3
        _Speckle ("Speckle Amount", Range(0,1)) = 0
        _SpeckleScale ("Speckle Scale", Float) = 14
        _Gloss ("Gloss", Float) = 24
        _Spec ("Specular", Range(0,1)) = 0.08
        _Caustics ("Caustics Below Water", Range(0,2)) = 1
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        _BumpFine ("Fine Grain Normal", Range(0,1)) = 0
        _BumpFineScale ("Fine Grain Scale", Float) = 24
        _Ripple ("Sand Ripples", Range(0,2)) = 0
        _RoughVar ("Roughness Variation", Range(0,1)) = 0
        _Grain ("Vertical Grain (bark)", Range(0,1)) = 0
        _Translucency ("Leaf Translucency", Range(0,1)) = 0
        _FlipBack ("Flip Backface Normal", Float) = 1
        _RimScale ("Rim Scale", Range(0,1)) = 1
        _SandPalette ("Sand Palette Mode (vertex data)", Float) = 0
        _SandPropTint ("Follow Look Sand Tint", Float) = 0
        _FoliageTint ("Follow Look Foliage Tint", Float) = 0
        _WindAmount ("Wind Amount", Range(0,3)) = 0
        _Haze ("Haze toward fog colour (distant world)", Range(0,1)) = 0
        _WindBaseY ("Wind Base Height (world y of the plant base)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _Wrap, _Noise, _NoiseScale, _Bump, _BumpScale, _Speckle, _SpeckleScale, _Gloss, _Spec, _Caustics;
            half4 _EmissionColor;
            float _BumpFine, _BumpFineScale, _Ripple, _RoughVar, _Grain, _Translucency, _FlipBack, _Cull, _RimScale;
            float _SandPalette, _SandPropTint, _FoliageTint, _WindAmount, _WindBaseY, _Haze;
        CBUFFER_END
        // wind (CozyLookApplier): xy = direction, z = strength, w = speed
        float4 _CozyWind;
        // bend grows with height above the plant's base, so trunks stay planted and every part of one plant
        // (trunk, crown, coconuts) moves together. Slow lean + rolling gusts + fast leaf flutter.
        // underwater plants (base below sea level) sway with the water instead of the wind:
        // the simulated flow when the Water Lab runs (_CozyFluidOn), else a 5 s back-and-forth surge
        float _CozyFluidOn;
        float4 _FluidRect;
        TEXTURE2D(_FluidVel); SAMPLER(sampler_FluidVel);
        float3 CozyWaterSway(float3 posWS, float h)
        {
            float t = _TimeParameters.x;
            float2 flow;
            if (_CozyFluidOn > 0.5)
            {
                float2 uv = (posWS.xz - _FluidRect.xy) / max(_FluidRect.zw, 1e-3);
                flow = SAMPLE_TEXTURE2D_LOD(_FluidVel, sampler_FluidVel, uv, 0).xy;
            }
            else flow = float2(1.0, 0.15) * sin(t * 1.2566 - posWS.x * 0.35) * 0.8;
            flow = clamp(flow, -2.0, 2.0);
            float ph = dot(posWS.xz, float2(1.7, 2.3));
            float wob = sin(t * 2.1 + ph) * 0.035 + sin(t * 3.7 + posWS.x * 3.1) * 0.012;   // lazy individual drift
            float3 off = float3(flow.x, 0, flow.y) * 0.3 * pow(h, 1.2) + float3(wob, 0, wob * 0.7) * min(h, 1.0);
            off *= _WindAmount;
            off.y -= length(off.xz) * 0.25 * saturate(h * 2.0);
            return off;
        }
        float3 CozyWindOffset(float3 posWS)
        {
            if (_WindAmount <= 0.0) return float3(0, 0, 0);
            float h = max(posWS.y - _WindBaseY, 0.0);
            if (_WindBaseY < -0.05) return CozyWaterSway(posWS, h);
            if (_CozyWind.z <= 0.0) return float3(0, 0, 0);
            float t = _TimeParameters.x * max(_CozyWind.w, 0.01);
            float2 d = normalize(_CozyWind.xy + float2(1e-4, 0));
            float along = dot(posWS.xz, d);
            float gust = 0.55 + 0.45 * sin(t * 0.45 - along * 0.18) * sin(t * 0.21 - along * 0.07 + 1.3);
            float sway = 0.65 + 0.35 * sin(t * 1.1 + along * 0.6 + posWS.x * 0.3);
            float bend = pow(h, 1.5) * 0.06 * sway * gust;
            float flutter = sin(t * 5.1 + dot(posWS, float3(3.1, 2.3, 2.9))) * 0.012 * min(h, 1.5);
            float side = sin(t * 0.9 + along * 0.4) * 0.25 * bend;
            float3 off = float3(d.x, 0, d.y) * (bend + flutter) + float3(-d.y, 0, d.x) * side;
            off *= _CozyWind.z * _WindAmount;
            off.y -= length(off.xz) * 0.18 * saturate(h);
            return off;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // Mode-driven globals (CozyLightingMode)
            float4 _CozyRimColor;
            float4 _CozyRimDir;
            float4 _CozyShadowWarm;
            float4 _CozyCausticTint;
            // Look Lab palette globals (CozyLookApplier)
            float _CozyPaletteOn;
            float4 _CozySandDry, _CozySandPale, _CozySandDamp, _CozySandWet, _CozySandShallow, _CozySandDeep;
            float4 _CozySandPropTint, _CozyFoliageTint;
            float _CozyFoliageSat;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 pws = TransformObjectToWorld(i.positionOS.xyz);
                pws += CozyWindOffset(pws);
                o.positionCS = TransformWorldToHClip(pws);
                o.positionWS = pws;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.color = i.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float CozyHash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float CozyHash31(float3 p) { float3 p3 = frac(p * 0.1031); p3 += dot(p3, p3.zyx + 31.32); return frac((p3.x + p3.y) * p3.z); }
            float CozyNoise(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(CozyHash31(i), CozyHash31(i + float3(1,0,0)), f.x),
                                 lerp(CozyHash31(i + float3(0,1,0)), CozyHash31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(CozyHash31(i + float3(0,0,1)), CozyHash31(i + float3(1,0,1)), f.x),
                                 lerp(CozyHash31(i + float3(0,1,1)), CozyHash31(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float CozyFbm(float3 x) { return CozyNoise(x) * 0.6 + CozyNoise(x * 2.7 + 5.2) * 0.3 + CozyNoise(x * 6.1 + 1.7) * 0.1; }

            float CozyCaustic(float2 xz, float t)
            {
                // non-repeating caustic web: thin bright lines where two drifting, domain-warped noise fields cross
                float2 w = xz * 0.9 + float2(CozyNoise(float3(xz * 0.3, t * 0.1)), CozyNoise(float3(xz * 0.3 + 7.7, t * 0.1))) * 1.6;
                float a = CozyNoise(float3(w * 1.7, t * 0.45));
                float b = CozyNoise(float3(w * 1.7 + 13.1, t * 0.38 + 4.0));
                return pow(saturate(1.0 - abs(a - b) * 7.0), 3.0) * 0.8;
            }

            float SandSS(float a, float b, float x) { return smoothstep(a, b, x); }
            // sand colour from vertex data (r = height, g = wet-patch noise, b = warm noise) + the active Look's palette
            half3 CozySandPalette(float4 data, float3 pw)
            {
                bool on = _CozyPaletteOn > 0.5;
                float3 dry = on ? _CozySandDry.rgb : float3(0.7913, 0.3968, 0.2307);
                float3 pale = on ? _CozySandPale.rgb : float3(0.8308, 0.4621, 0.2789);
                float3 damp = on ? _CozySandDamp.rgb : float3(0.6038, 0.3140, 0.1620);
                float3 wet = on ? _CozySandWet.rgb : float3(0.3419, 0.1746, 0.0802);
                float3 shal = on ? _CozySandShallow.rgb : float3(0.6724, 0.4233, 0.2307);
                float3 deep = on ? _CozySandDeep.rgb : float3(0.4233, 0.2623, 0.1329);
                float h = data.r * 4.0 - 1.5;
                float pn = CozyNoise(float3(pw.xz * 0.18, 2.0));
                float3 top = lerp(dry, pale, pn);
                float3 c = lerp(damp, dry, saturate((h - 0.12) / 0.33));
                c = lerp(c, top, SandSS(0.4, 0.5, h));
                c = lerp(wet, c, SandSS(0.2, 0.34, h));   // wet band = whole wave run-up zone
                float3 under = lerp(lerp(wet, shal, SandSS(-0.12, -0.45, h)), deep, SandSS(-0.55, -1.1, h));
                c = lerp(under, c, SandSS(-0.16, -0.08, h));
                float pm = SandSS(0.58, 0.72, data.g) * 0.65 * (1.0 - SandSS(0.4, 0.8, h)) * step(-0.1, h);
                c = lerp(c, wet, pm);
                float warm = (data.b - 0.5) * 0.05;
                return half3(c.r * (1.0 + warm), c.g, c.b * (1.0 - warm));
            }

            half4 frag (Varyings i, FRONT_FACE_TYPE ff : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 pw = i.positionWS;
                float3 n = normalize(i.normalWS);
                if (_FlipBack > 0.5) n *= IS_FRONT_VFACE(ff, 1.0, -1.0);
                float3 grainScale = float3(1.0, lerp(1.0, 0.12, _Grain), 1.0);
                // procedural normal detail
                float e = 0.15;
                float3 bp = pw * grainScale * _BumpScale;
                float b0 = CozyFbm(bp);
                float3 grad = float3(CozyFbm(bp + float3(e,0,0)) - b0, CozyFbm(bp + float3(0,e,0)) - b0, CozyFbm(bp + float3(0,0,e)) - b0) / e;
                n = normalize(n - grad * _Bump * 0.35);
                // fine grain normal detail (sand grains, rock pores), faded when sub-pixel
                if (_BumpFine > 0.0)
                {
                    float3 fp = pw * _BumpFineScale;
                    float f0 = CozyNoise(fp);
                    float ef = 0.2;
                    float3 gf = float3(CozyNoise(fp + float3(ef,0,0)) - f0, CozyNoise(fp + float3(0,ef,0)) - f0, CozyNoise(fp + float3(0,0,ef)) - f0) / ef;
                    float fadeF = saturate(1.0 - length(fwidth(fp)) * 0.6);
                    n = normalize(n - gf * _BumpFine * 0.12 * fadeF);
                }

                half3 albedo = _SandPalette > 0.5 ? _BaseColor.rgb * CozySandPalette(i.color, pw) : _BaseColor.rgb * i.color.rgb;
                if (_CozyPaletteOn > 0.5)
                {
                    if (_SandPropTint > 0.5) albedo *= _CozySandPropTint.rgb;
                    if (_FoliageTint > 0.5)
                    {
                        float lum = dot(albedo, float3(0.2126, 0.7152, 0.0722));
                        albedo = max(lerp(lum.xxx, albedo, _CozyFoliageSat), 0.0) * _CozyFoliageTint.rgb;
                    }
                }
                float vn = CozyFbm(pw * grainScale * _NoiseScale);
                albedo *= 1.0 + (vn - 0.5) * _Noise;
                albedo = lerp(albedo, albedo * half3(1.05, 0.97, 0.92), saturate((vn - 0.5) * 2.0) * _Noise);
                // soft round speckle grains: jittered cells on rotated UVs, smooth edges sized by fwidth, value-noise modulated
                float2 suv = float2(pw.x * 0.8 + pw.z * 0.6, -pw.x * 0.6 + pw.z * 0.8) * _SpeckleScale;
                float2 sId = floor(suv); float2 sf = frac(suv);
                float dots = 0.0;
                [unroll] for (int sy = -1; sy <= 1; sy++)
                [unroll] for (int sx = -1; sx <= 1; sx++)
                {
                    float2 so = float2(sx, sy);
                    float hh = CozyHash21(sId + so);
                    if (hh > 0.3) continue;
                    float2 c = so + 0.2 + 0.6 * float2(CozyHash21(sId + so + 7.1), CozyHash21(sId + so + 3.7));
                    float r = 0.16 + 0.12 * CozyHash21(sId + so + 1.3);
                    float aa = max(fwidth(suv.x), 1e-4) * 1.2;
                    dots = max(dots, 1.0 - smoothstep(r - aa, r + aa, length(sf - c)));
                }
                float sFade = saturate(1.0 - fwidth(suv.x) * 1.5); // fade grains when smaller than a pixel
                float sMod = 0.6 + 0.8 * CozyFbm(pw * _SpeckleScale * 0.15);
                albedo *= 1.0 - _Speckle * dots * sFade * sMod * 0.26;

                // wind-blown sand ripples (normal + slight trough darkening), only on up-facing sand
                if (_Ripple > 0.0)
                {
                    float2 rq = pw.xz;
                    float warp = CozyNoise(float3(rq * 0.35, 1.3)) * 3.0 + CozyNoise(float3(rq * 1.1, 7.7)) * 0.6;
                    float2 rdir = float2(0.55, 0.83) * 3.6;
                    float ph = dot(rq, rdir) + warp * 2.0;
                    float rfade = _Ripple * saturate(n.y * 2.0 - 1.0) * (0.45 + 0.55 * CozyNoise(float3(rq * 0.45, 4.0))) * saturate(1.0 - fwidth(ph) * 0.45);
                    float rs = sin(ph), rc = cos(ph);
                    float sharp = rs * abs(rs);
                    n = normalize(n + float3(-rc * rdir.x, 0.0, -rc * rdir.y) * 0.075 * rfade);
                    albedo *= 1.0 - 0.16 * rfade * (0.5 - 0.5 * sharp);
                    albedo *= 1.0 + 0.05 * rfade * saturate(sharp);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(pw);
                Light l = GetMainLight(shadowCoord);
                float atten = l.shadowAttenuation * l.distanceAttenuation;
                float ndl = dot(n, l.direction);
                float wrap = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                float3 viewDir = normalize(_WorldSpaceCameraPos - pw);
                float3 h = normalize(l.direction + viewDir);
                float glossV = _Gloss * lerp(1.0, 0.35 + 1.3 * vn, _RoughVar);
                float spec = pow(saturate(dot(n, h)), glossV) * _Spec * lerp(1.0, 0.4 + 1.2 * vn, _RoughVar);

                float ao = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoF = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                    ao = aoF.indirectAmbientOcclusion;
                    atten *= lerp(1.0, aoF.directAmbientOcclusion, 0.5);
                #endif

                half3 col = albedo * (l.color * wrap * atten + SampleSH(n) * ao) + l.color * spec * atten;
                // warm, lifted shadow fill (never black / blue-grey)
                col += albedo * _CozyShadowWarm.rgb * (1.0 - atten * saturate(ndl + 0.2)) * _CozyShadowWarm.a * ao;
                // soft leaf translucency when backlit
                col += albedo * half3(1.05, 1.18, 0.55) * l.color * _Translucency * atten * (pow(saturate(dot(viewDir, -l.direction)), 2.0) * 0.8 + saturate(-ndl) * 0.35);
                // lavender / pink rim from behind
                float3 rimDir = normalize(_CozyRimDir.xyz + float3(0, 0.001, 0));
                float fres = pow(1.0 - saturate(dot(n, viewDir)), 3.0);
                col += _CozyRimColor.rgb * fres * saturate(dot(n, rimDir) * 0.5 + 0.5) * _CozyRimColor.a * _RimScale;
                col += albedo * _CozyRimColor.rgb * saturate(dot(n, rimDir)) * _CozyRimColor.a * 0.35 * _RimScale;
                // caustics on anything below the water line
                if (pw.y < 0.0)
                {
                    float depth = -pw.y;
                    float c = CozyCaustic(pw.xz, _TimeParameters.x) * saturate(depth * 4.0) * (1.0 - saturate(depth / 2.6));
                    col += _CozyCausticTint.rgb * c * _Caustics * atten * 0.12;
                    col *= lerp(1.0, 0.88, saturate(depth / 2.5));
                }

                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = pw;
                    inputData.normalWS = n;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light al = GetAdditionalLight(lightIndex, pw);
                        float andl = saturate((dot(n, al.direction) + _Wrap) / (1.0 + _Wrap));
                        col += albedo * al.color * andl * al.distanceAttenuation * al.shadowAttenuation;
                    LIGHT_LOOP_END
                #endif

                col += _EmissionColor.rgb;
                col = MixFog(col, i.fogFactor);
                col = lerp(col, unity_FogColor.rgb * lerp(0.92, 1.04, saturate(dot(col, float3(0.3, 0.6, 0.1)) * 2.0)), _Haze);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vertShadow (Attributes i)
            {
                Varyings o;
                float3 pw = TransformObjectToWorld(i.positionOS.xyz);
                pw += CozyWindOffset(pw);
                float3 nw = TransformObjectToWorldNormal(i.normalOS);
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
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vertDepth (Attributes i) { Varyings o; float3 pw = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(pw + CozyWindOffset(pw)); return o; }
            half fragDepth (Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vertDN (Attributes i) { Varyings o; float3 pw = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(pw + CozyWindOffset(pw)); o.normalWS = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 fragDN (Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
