Shader "ProjectPhoton/URP/PhotonLaserBeam"
{
    Properties
    {
        [HDR] _BaseColor ("Beam Color", Color) = (0.05, 0.88, 1.0, 1.0)
        _CoreColor ("Core Color", Color) = (0.92, 0.99, 1.0, 1.0)
        _CoreSharpness ("Core Sharpness", Range(1.0, 12.0)) = 5.0
        _Intensity ("Intensity", Range(0.2, 4.0)) = 1.6
        _PulseSpeed ("Pulse Speed", Float) = 16.0
        _Alpha ("Alpha", Range(0.0, 1.0)) = 1.0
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
            Name "PhotonLaserUnlit"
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
                half4 _BaseColor;
                half4 _CoreColor;
                half _CoreSharpness;
                half _Intensity;
                half _PulseSpeed;
                half _Alpha;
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
                // Distance from beam centerline (uv.y == 0.5)
                half centerDist = abs(IN.uv.y - 0.5h) * 2.0h;
                half edgeFade = saturate(1.0h - centerDist);
                half core = pow(edgeFade, _CoreSharpness);

                half wave = 0.85h + 0.15h * sin((IN.uv.x * 24.0h) - ((half)_Time.y * _PulseSpeed));
                half3 col = lerp(_BaseColor.rgb, _CoreColor.rgb, core) * IN.color.rgb * (_Intensity * wave);
                half alpha = saturate(edgeFade * edgeFade * _Alpha * IN.color.a * _BaseColor.a);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
