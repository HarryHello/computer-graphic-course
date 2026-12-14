#ifndef ROLL_AND_STAIN_PHONG_INCLUDED
#define ROLL_AND_STAIN_PHONG_INCLUDED

float2 RollAndStainPhong(float3 normal, float3 view, float3 toLight, float exponent)
{
    float diffuse = saturate(dot(normal, toLight));
    float specular = pow(saturate(dot(reflect(-toLight, normal), view)), exponent);
    return float2(diffuse, diffuse > 0.0 ? specular : 0.0);
}

float RollAndStainDepthPCF(TEXTURE2D_PARAM(map, mapSampler), float4x4 clipFromWorld, float4 originAndRange,
    float3 positionWS, float3 normal, float3 toLight, float texelSize, float nearBias, float slopeBias)
{
    float4 clip = mul(clipFromWorld, float4(positionWS, 1.0));
    float2 uv = clip.xy / clip.w * 0.5 + 0.5;
    #if UNITY_UV_STARTS_AT_TOP
    uv.y = 1.0 - uv.y;
    #endif

    float depth = dot(originAndRange.xyz - positionWS, toLight) * originAndRange.w;
    if (any(uv <= 0.0) || any(uv >= 1.0) || depth <= 0.0 || depth >= 1.0)
        return 1.0;

    float slope = 1.0 - saturate(dot(normal, toLight));
    float compareDepth = depth - lerp(nearBias, slopeBias, slope) * originAndRange.w;
    float visible = 0.0;
    [unroll] for (int y = -1; y <= 1; y++)
    {
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 tap = uv + float2(x, y) * texelSize * 1.4;
            float closest = SAMPLE_TEXTURE2D(map, mapSampler, tap).r;
            visible += step(compareDepth, closest);
        }
    }
    return visible / 9.0;
}

#endif
