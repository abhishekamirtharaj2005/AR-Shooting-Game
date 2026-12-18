Shader "ProjectPhoton/URP/PhotonHologramPanel"
{
    Properties
    {
        _BaseColor ("Hologram Color", Color) = (0.05, 0.88, 1.0, 0.55)
        _RimColor ("Fresnel Rim Color", Color) = (0.61, 0.36, 1.0, 1.0)
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.5
        _ScanlineDensity ("Scanline Density", Float) = 90.0
        _ScanlineSpeed ("Scanline Speed", Float) = 2.0
        _ScanlineStrength ("Scanline Strength", Range(0.0, 0.5)) = 0.18
        _HitFlash ("Hit Flash", Range(0.0, 1.0)) = 0.0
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
            Name "PhotonHologramUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half3 viewDirWS : TEXCOORD1;
                half2 uv : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                half _FresnelPower;
                half _ScanlineDensity;
                half _ScanlineSpeed;
                half _ScanlineStrength;
                half _HitFlash;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = (half3)TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = (half3)normalize(_WorldSpaceCameraPos - posWS);
                OUT.uv = (half2)IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half ndotv = saturate(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                half fresnel = pow(1.0h - ndotv, _FresnelPower);

                half scan = 0.5h + 0.5h * sin((IN.uv.y * _ScanlineDensity) - ((half)_Time.y * _ScanlineSpeed));
                half scanMask = 1.0h - (_ScanlineStrength * scan);

                half3 col = lerp(_BaseColor.rgb, _RimColor.rgb, fresnel) * scanMask;
                col = lerp(col, half3(1.0h, 0.25h, 0.30h), _HitFlash);

                half alpha = saturate((_BaseColor.a + fresnel * 0.45h + _HitFlash * 0.35h) * scanMask);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
