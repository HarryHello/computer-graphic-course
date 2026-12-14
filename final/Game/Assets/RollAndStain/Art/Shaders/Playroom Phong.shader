Shader "RollAndStain/Playroom Phong"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [Toggle(_WALL_ART)] _UseWallArt ("Painted panel", Float) = 0
        [HideInInspector] _WallArtRect ("Doodle texel centres", Vector) = (0,0,1,1)
        _WallArt ("Doodles", 2D) = "black" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0, 1)) = 0
        _MetallicGlossMap ("Surface mask", 2D) = "white" {}
        _OcclusionStrength ("Occlusion", Range(0, 1)) = 0
        _Specular ("Phong highlight", Range(0, 1)) = 0.14
        _Shininess ("Phong exponent", Range(1, 128)) = 34
        _RoomReflection ("Room reflection", Range(0, 1)) = 0
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _WallArt_ST;
            float4 _WallArtRect;
            float4 _BaseColor;
            float4 _EmissionColor;
            float _BumpScale;
            float _OcclusionStrength;
            float _Specular;
            float _Shininess;
            float _RoomReflection;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Playroom forward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma shader_feature_local _WALL_ART
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "RollAndStainPlayroomLighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap);
            SAMPLER(sampler_MetallicGlossMap);
            #if defined(_WALL_ART)
                TEXTURE2D(_WallArt);
                SAMPLER(sampler_WallArt);
            #endif

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 directional : TEXCOORD4;
                #if defined(_WALL_ART)
                    float3 print : TEXCOORD5;
                #endif
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz),
                    input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                #if defined(_WALL_ART)
                    // The foam UVs tile. Project one illustration on the local +Z face only.
                    output.print = float3(TRANSFORM_TEX(input.positionOS.xy, _WallArt), input.normalOS.z);
                #endif
                output.directional = 0;
                if (_PlayroomGouraud > 0.5)
                {
                    float3 view = GetWorldSpaceNormalizeViewDir(output.positionWS);
                    output.directional = PlayroomDirectional(output.normalWS, view, float2(_Shininess, _Shininess));
                }
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 geometricNormal = normal;
                if (_BumpScale > 0.0 && abs(input.tangentWS.w) > 0.1)
                {
                    float3 tangent = normalize(input.tangentWS.xyz);
                    float3 bitangent = cross(normal, tangent) * input.tangentWS.w;
                    float3 bump = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                    normal = normalize(tangent * bump.x + bitangent * bump.y + normal * bump.z);
                }
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float4 directional = _PlayroomGouraud > 0.5 ? input.directional :
                    PlayroomDirectional(normal, view, float2(_Shininess, _Shininess));
                float3 diffuse, specular;
                PlayroomLamps(input.positionWS, normal, view, _Shininess, diffuse, specular);

                float visibility = PlayroomVisibility(input.positionWS, geometricNormal, true);
                diffuse += directional.x * _PlayroomKeyColour * visibility + directional.z * _PlayroomFillColour;
                specular += directional.y * _PlayroomKeyColour * visibility + directional.w * _PlayroomFillColour;

                float4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv);
                float occlusion = lerp(1.0, mask.g, _OcclusionStrength);
                float3 tint = _BaseColor.rgb;
                #if defined(_WALL_ART)
                    float2 uv = clamp(input.print.xy, _WallArtRect.xy, _WallArtRect.zw);
                    float4 ink = SAMPLE_TEXTURE2D(_WallArt, sampler_WallArt, uv);
                    tint = lerp(tint, ink.rgb, ink.a * saturate(input.print.z));
                #endif
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * tint;
                float3 ambient = lerp(float3(.23, .21, .31), float3(.38, .38, .44),
                    saturate(geometricNormal.y * .5 + .5));
                float3 color = albedo * (ambient * occlusion + min(diffuse, 2.7)) +
                    specular * (_Specular * lerp(.40, 1.0, mask.a));

                if (_RoomReflection > 0.0)
                {
                    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    float roughness = lerp(.65, .16, mask.a);
                    float3 environment = GlossyEnvironmentReflection(reflect(-view, normal), input.positionWS, roughness, 1.0, screenUV);
                    float facing = pow(1.0 - saturate(dot(normal, view)), 3.0);
                    color += environment * _RoomReflection * lerp(.11, .73, facing) * (.25 + .75 * mask.a);
                }
                return half4(color + _EmissionColor.rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Playroom depth normals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthNormals
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            DepthVaryings DepthVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 DepthNormals(DepthVaryings input) : SV_Target
            {
                float3 normal = NormalizeNormalPerPixel(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = saturate(PackNormalOctQuadEncode(normal) * 0.5 + 0.5);
                return half4(PackFloat2To888(oct), 0.0);
                #else
                return half4(normal, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
}
