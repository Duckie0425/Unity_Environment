// SupraNova - soft pastel gradient skybox for URP.
Shader "SupraNova/PastelGradientSky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.61, 0.79, 0.94, 1)
        _HorizonColor ("Horizon", Color) = (0.98, 0.85, 0.79, 1)
        _BottomColor ("Bottom", Color) = (0.96, 0.89, 0.81, 1)
        _SunColor ("Sun Glow", Color) = (1, 0.93, 0.82, 1)
        _SunDir ("Sun Direction (towards sun)", Vector) = (-0.664, 0.707, -0.242, 0)
        _SunSize ("Sun Size", Range(0.001, 0.2)) = 0.03
        _Exponent ("Gradient Softness", Range(0.1, 4)) = 0.55
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor, _HorizonColor, _BottomColor, _SunColor;
                float4 _SunDir;
                float _SunSize, _Exponent;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = pow(saturate(d.y), _Exponent);
                float down = saturate(-d.y * 4.0);
                half3 c = lerp(_HorizonColor.rgb, _TopColor.rgb, up);
                c = lerp(c, _BottomColor.rgb, down);
                float s = dot(d, normalize(_SunDir.xyz));
                float sun = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.6, s);
                float glow = pow(saturate(s), 8.0) * 0.25;
                c += _SunColor.rgb * (sun + glow);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
