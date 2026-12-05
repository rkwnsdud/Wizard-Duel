// 맵 배경 바깥을 두르는 안개(ArenaBackgroundBuilderNew.BuildEdgeFog).
// 진하기는 정점 알파로 받고, 월드 좌표 노이즈를 천천히 흘려 가장자리를 흐트러뜨린다. 빛은 받지 않는다.
// Resources에 두어 빌드에 늘 들어가게 한다.
Shader "WizardDuel/MapEdgeFog"
{
    Properties
    {
        _Color ("Color", Color) = (0.4, 0.39, 0.36, 1)
        _NoiseScale ("Noise Scale", Float) = 0.12
        _NoiseStrength ("Noise Strength", Range(0, 1)) = 0.45
        _Speed ("Drift Speed", Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "EdgeFog"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _NoiseScale;
                half _NoiseStrength;
                float _Speed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 color : COLOR;
                float layer : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.layer = input.uv.x;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // 0~1. 크기가 다른 노이즈 세 겹을 서로 다른 방향으로 흘린다.
            float Fbm(float2 p, float t)
            {
                float n = ValueNoise(p + float2(t, t * 0.6)) * 0.55;
                n += ValueNoise(p * 2.1 + float2(-t * 1.3, t * 0.4) + 7.1) * 0.3;
                n += ValueNoise(p * 4.3 + float2(t * 0.7, -t * 1.6) + 3.7) * 0.15;
                return n;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y * _Speed;
                // 층마다 노이즈를 어긋나게 해서 겹친 층이 같은 무늬로 보이지 않게 한다.
                float2 p = input.positionWS.xz * _NoiseScale + input.layer * 17.3;
                float n = Fbm(p, t);
                half alpha = input.color.a * saturate(1.0 + (n - 0.5) * 2.0 * _NoiseStrength);
                half3 color = _Color.rgb * lerp(0.92, 1.08, n);
                return half4(color, saturate(alpha) * _Color.a);
            }
            ENDHLSL
        }
    }
}
