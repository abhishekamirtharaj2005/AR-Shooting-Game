Shader "ProjectPhoton/URP/PhotonImpactGlow"
{
    Properties
    {
        [HDR] _TintColor ("Tint Color", Color) = (0.05, 0.88, 1.0, 1.0)
        _Falloff ("Radial Falloff", Range(1.0, 8.0)) = 3.0
        _Intensity ("Intensity", Range(0.2, 4.0)) = 1.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PhotonImpactGlowUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                half _Falloff;
                half _Intensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = (half2)IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half d = length(IN.uv - half2(0.5h, 0.5h)) * 2.0h;
                half glow = pow(saturate(1.0h - d), _Falloff);
                half3 col = _TintColor.rgb * IN.color.rgb * (_Intensity * glow);
                half alpha = saturate(glow * _TintColor.a * IN.color.a);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
