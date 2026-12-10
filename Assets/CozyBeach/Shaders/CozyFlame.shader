// SupraNova - CozyFlame: additive, flickering, layered torch flame (hot core via stacked layers).
Shader "SupraNova/CozyFlame"
{
    Properties
    {
        [HDR] _Color ("Flame Color", Color) = (4, 1.2, 0.2, 1)
        [HDR] _TipColor ("Tip Color", Color) = (1.2, 0.15, 0.02, 1)
        _Flicker ("Flicker", Float) = 1
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Flame"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half4 _TipColor; float _Flicker; float _Seed;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float h : TEXCOORD2; };
            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 p = i.positionOS.xyz;
                float h = saturate(p.y);
                float t = _TimeParameters.x * 6.0 + _Seed * 13.7;
                float sway = h * h * _Flicker;
                p.x += (sin(t + p.y * 7.0) * 0.18 + sin(t * 1.7 + 2.0) * 0.08) * sway;
                p.z += (cos(t * 1.3 + p.y * 6.0) * 0.15) * sway;
                p.y *= 1.0 + 0.12 * sin(t * 2.3) * _Flicker;
                float3 pw = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(pw);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewWS = _WorldSpaceCameraPos - pw;
                o.h = h;
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                float facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float soft = pow(facing, 1.6);
                float3 c = lerp(_Color.rgb, _TipColor.rgb, smoothstep(0.25, 1.0, i.h));
                float fade = (1.0 - smoothstep(0.55, 1.0, i.h)) * smoothstep(0.0, 0.08, i.h);
                return half4(c * soft * fade, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
