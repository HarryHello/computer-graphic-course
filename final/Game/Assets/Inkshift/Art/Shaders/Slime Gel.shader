Shader "Inkshift/Slime Gel"
{
    Properties
    {
        _Tint("Gel tint", Color) = (1, 0.46, 0.19, 1)
        _Pattern("Interior ribbon", 2D) = "white" {}
        _PatternWeight("Ribbon visibility", Range(0, 1)) = 0
        _Refraction("Refraction strength", Range(0, 0.045)) = 0.024
        _PigmentDensity("Pigment density", Range(0, 1)) = 0
        _RoomReflection("Room reflection", Range(0, 1)) = 0
        _ClearShell("Glossy jelly coating", Range(0, 1)) = 0
        _Dissolve("Dissolve", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }

        Pass
        {
            Name "Translucent gel"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "InkshiftPlayroomLighting.hlsl"

            TEXTURE2D(_Pattern);
            SAMPLER(sampler_Pattern);
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float _PatternWeight;
            float _Refraction;
            float _PigmentDensity;
            float _RoomReflection;
            float _ClearShell;
            float _Dissolve;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                float4 directional : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.positionOS = input.positionOS;
                output.directional = 0;
                if (_PlayroomGouraud > .5)
                {
                    float3 view = GetWorldSpaceNormalizeViewDir(output.positionWS);
                    output.directional = PlayroomDirectional(output.normalWS, view, float2(37.0, 28.0));
                }
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float facing = saturate(dot(n, view));
                float fresnel = pow(1.0 - facing, 2.6);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 bend = TransformWorldToViewDir(n).xy * _Refraction * (0.53 + 0.47 * facing);
                // Add only the refracted difference; replacing the framebuffer with the
                // opaque texture would erase wet paint already drawn behind the character.
                float3 bent = SampleSceneColor(saturate(screenUV - bend));
                float3 straight = SampleSceneColor(screenUV);
                float pattern = lerp(1.0, 0.83 + 0.17 * SAMPLE_TEXTURE2D(_Pattern, sampler_Pattern, input.uv).r,
                    _PatternWeight);

                float4 directional = _PlayroomGouraud > .5 ? input.directional :
                    PlayroomDirectional(n, view, float2(37.0, 28.0));
                float3 diffuse, specular;
                PlayroomLamps(input.positionWS, n, view, 28.0, diffuse, specular);
                diffuse += directional.z * _PlayroomFillColour;
                specular += directional.w * _PlayroomFillColour;
                float visibility = PlayroomVisibility(input.positionWS, n, false);
                float light = 0.70 + 0.30 * (0.5 + 0.5 * directional.x) * visibility;
                float3 body = _Tint.rgb * light * pattern + (bent - straight) * 0.24;
                float sheen = pow(saturate(dot(n, SafeNormalize(float3(-0.44, 0.8, 0.40) + view))), 21.0);
                float3 rim = lerp(_Tint.rgb, float3(0.90, 1.0, 1.0), 0.42);
                float3 color = body + rim * fresnel * 0.28 + _PlayroomKeyColour * directional.y * visibility * 0.83 + sheen * 0.12;
                if (_RoomReflection > 0.0)
                {
                    float3 environment = GlossyEnvironmentReflection(reflect(-view, n), input.positionWS, 0.17, 1.0, screenUV);
                    color += environment * _RoomReflection * (0.12 + 0.46 * fresnel);
                }
                color += _Tint.rgb * diffuse * 0.17 + specular * 0.54;
                float glint = pow(saturate(dot(n, SafeNormalize(float3(-0.44, 0.8, 0.40) + view))), 185.0);
                color += _ClearShell * (float3(1.0, 0.94, 0.78) * glint * 0.84 + rim * fresnel * 0.14);
                float opacity = saturate(lerp(0.50, 0.68, _PigmentDensity) + 0.13 * fresnel + 0.235 * _ClearShell);
                float grain = 0.5 + 0.34 * sin(input.positionOS.x * 18.0 + input.positionOS.y * 7.0) *
                    sin(input.positionOS.z * 21.0 - input.positionOS.y * 12.0);
                opacity *= (1.0 - _Dissolve) * smoothstep(-0.1, 0.1, grain + 0.64 - _Dissolve);
                return half4(max(color, 0.0), opacity);
            }
            ENDHLSL
        }

    }
}
