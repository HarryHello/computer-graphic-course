#ifndef ROLL_AND_STAIN_PLAYROOM_LIGHTING_INCLUDED
#define ROLL_AND_STAIN_PLAYROOM_LIGHTING_INCLUDED

#include "RollAndStainPhong.hlsl"

TEXTURE2D(_PlayroomLightTable);
float4 _PlayroomLightGrid;
float3 _PlayroomKey, _PlayroomKeyColour, _PlayroomFill, _PlayroomFillColour;
float _PlayroomGouraud, _PlayroomShadows;
float2 _PlayroomShadowTexels;
float4x4 _PlayroomRoomClip, _PlayroomMovingClip;
float4 _PlayroomRoomOrigin, _PlayroomMovingOrigin;
TEXTURE2D(_PlayroomRoomDepth);
SAMPLER(sampler_PlayroomRoomDepth);
TEXTURE2D(_PlayroomMovingDepth);
SAMPLER(sampler_PlayroomMovingDepth);

float PlayroomVisibility(float3 position, float3 normal, bool moving)
{
    if (_PlayroomShadows < 0.5)
        return 1.0;
    float room = RollAndStainDepthPCF(TEXTURE2D_ARGS(_PlayroomRoomDepth, sampler_PlayroomRoomDepth),
        _PlayroomRoomClip, _PlayroomRoomOrigin, position, normal, _PlayroomKey,
        _PlayroomShadowTexels.x, .043, .15);
    if (moving && room > .01)
    {
        float actors = RollAndStainDepthPCF(TEXTURE2D_ARGS(_PlayroomMovingDepth, sampler_PlayroomMovingDepth),
            _PlayroomMovingClip, _PlayroomMovingOrigin, position, normal, _PlayroomKey,
            _PlayroomShadowTexels.y, .016, .072);
        room = min(room, actors);
    }
    return lerp(.20, 1.0, room);
}

float4 PlayroomDirectional(float3 normal, float3 view, float2 exponents)
{
    return float4(RollAndStainPhong(normal, view, _PlayroomKey, exponents.x),
        RollAndStainPhong(normal, view, _PlayroomFill, exponents.y));
}

// Nearby lamps can change sharply within one large wall triangle.
// Sample them at the surface in both shading modes.
void PlayroomLamps(float3 position, float3 normal, float3 view, float exponent,
    out float3 diffuse, out float3 specular)
{
    diffuse = 0;
    specular = 0;
    if (_PlayroomLightGrid.z < 1.0)
        return;

    int cell = clamp((int)floor((position.z - _PlayroomLightGrid.x) * _PlayroomLightGrid.y),
        0, (int)_PlayroomLightGrid.z - 1);
    int row = cell + 3;
    int count = (int)LOAD_TEXTURE2D(_PlayroomLightTable, int2(0, row)).r;
    [loop] for (int j = 1; j <= count; j++)
    {
        int index = (int)LOAD_TEXTURE2D(_PlayroomLightTable, int2(j, row)).r;
        float4 lamp = LOAD_TEXTURE2D(_PlayroomLightTable, int2(index, 0));
        float3 offset = lamp.xyz - position;
        float squareDistance = dot(offset, offset);
        float range = squareDistance * lamp.w;
        if (range >= 1.0)
            continue;
        float3 toLight = offset * rsqrt(max(squareDistance, 0.0001));
        float4 source = LOAD_TEXTURE2D(_PlayroomLightTable, int2(index, 1));
        float4 cone = LOAD_TEXTURE2D(_PlayroomLightTable, int2(index, 2));
        float angle = saturate(dot(-toLight, cone.xyz) * source.w + cone.w);
        if (angle <= 0.0)
            continue;

        float attenuation = (1.0 - range * range) * angle;
        float3 radiance = source.xyz * (attenuation * attenuation / max(squareDistance, .16));
        float2 light = RollAndStainPhong(normal, view, toLight, exponent);
        diffuse += radiance * light.x;
        specular += radiance * light.y;
    }
}

#endif
