Shader "RollAndStain/Course Surface"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Specular ("Specular strength", Range(0, 1)) = 0.4
        _Shininess ("Phong exponent", Range(1, 128)) = 48
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "RollAndStainPhong.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float _Specular;
            float _Shininess;
            float4x4 _LightClipFromWorld;
            float3 _LightOrigin;
            float3 _ToLight;
            float _InverseLightRange;
            float _ShadowTexelSize;
            float _UseShadows;
            float _Gouraud;
            float _Wireframe;
            float _UVGrid;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_CourseShadow);
        SAMPLER(sampler_CourseShadow);

        float LightDepth(float3 positionWS)
        {
            return dot(_LightOrigin - positionWS, _ToLight) * _InverseLightRange;
        }
        ENDHLSL

        Pass
        {
            Name "CourseSurface"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float3 barycentric : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 vertexLight : TEXCOORD3;
                float3 barycentric : TEXCOORD4;
            };

            float2 PhongTerms(float3 normalWS, float3 positionWS)
            {
                return RollAndStainPhong(normalWS, GetWorldSpaceNormalizeViewDir(positionWS), _ToLight, _Shininess);
            }

            float ShadowVisibility(float3 positionWS, float3 normalWS)
            {
                if (_UseShadows < 0.5)
                    return 1.0;

                return RollAndStainDepthPCF(TEXTURE2D_ARGS(_CourseShadow, sampler_CourseShadow),
                    _LightClipFromWorld, float4(_LightOrigin, _InverseLightRange), positionWS, normalWS,
                    _ToLight, _ShadowTexelSize, 0.022, 0.095);
            }

            Varyings SurfaceVertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.barycentric = input.barycentric;
                output.vertexLight = _Gouraud > 0.5 ? PhongTerms(output.normalWS, output.positionWS) : 0.0;
                return output;
            }

            half4 SurfaceFragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float2 uv = TRANSFORM_TEX(input.uv, _BaseMap);
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb;
                if (_UVGrid > 0.5)
                {
                    float2 tile = floor(input.uv * 10.0);
                    albedo = lerp(float3(0.25, 0.12, 0.48), float3(0.67, 0.95, 0.81),
                        frac((tile.x + tile.y) * 0.5) * 2.0);
                }

                float2 light = _Gouraud > 0.5 ? input.vertexLight : PhongTerms(normal, input.positionWS);
                float visibility = ShadowVisibility(input.positionWS, normal);
                const float3 key = float3(1.0, 0.88, 0.73);
                const float3 ambient = float3(0.32, 0.30, 0.40);
                float3 color = albedo * ambient +
                    (albedo * light.x + _Specular * light.y) * key * visibility;

                if (_Wireframe > 0.5)
                {
                    float3 edge = smoothstep(float3(0.0, 0.0, 0.0),
                        max(fwidth(input.barycentric) * 1.45, 0.0001), input.barycentric);
                    color = lerp(float3(0.085, 0.046, 0.17), color, min(edge.x, min(edge.y, edge.z)));
                }
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CourseDepth"
            Tags { "LightMode" = "RollAndStainCourseDepth" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float depth : TEXCOORD0;
            };

            DepthVaryings DepthVertex(float3 positionOS : POSITION)
            {
                DepthVaryings output;
                float3 positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = mul(_LightClipFromWorld, float4(positionWS, 1.0));
                output.depth = LightDepth(positionWS);
                return output;
            }

            float DepthFragment(DepthVaryings input) : SV_Target
            {
                return saturate(input.depth);
            }
            ENDHLSL
        }
    }
}
