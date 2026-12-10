// SupraNova - soft warm contact shadow / AO blob (multiply) placed under props.
Shader "SupraNova/ContactShadow"
{
    Properties
    {
        _ShadowColor ("Shadow Color", Color) = (0.55, 0.36, 0.22, 1)
        _Strength ("Strength", Range(0,1)) = 0.55
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Contact"
            Tags { "LightMode"="UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _ShadowColor;
                float _Strength;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert (Attributes i) { Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.uv = i.uv; return o; }
            half4 frag (Varyings i) : SV_Target
            {
                float r = length(i.uv - 0.5) * 2.0;
                float a = saturate(1.0 - r);
                a = a * a * (3.0 - 2.0 * a) * _Strength;
                return half4(lerp(float3(1,1,1), _ShadowColor.rgb, a), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
