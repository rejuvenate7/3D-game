#ifndef HAW_WAVE_COVER_INCLUDED
#define HAW_WAVE_COVER_INCLUDED

TEXTURE2D(_WaveCoverDepth);
SAMPLER(sampler_WaveCoverDepth);
float _WaveCoverEnabled;
float4 _WaveCoverOrigin;    // xyz = fixed world origin, w = hit bias
float4 _WaveCoverU;         // xyz = right / width, w = columns
float4 _WaveCoverV;         // xyz = vertical / height, w = rows
float4 _WaveCoverDirection; // xyz = direction of travel, w = atlas layers
float4 _WaveCoverRecovery;  // x = refill distance, y = softness distance

float HAW_CoverOpen(float2 pixel, float2 size, float travelDepth)
{
    pixel = clamp(pixel, 0.0, size - 1.0);
    float open = 1.0;
    [loop]
    for (int slot = 0; slot < 8; slot++)
    {
        float2 atlasPixel = float2(pixel.x, pixel.y + slot * size.y);
        float2 atlasSize = float2(size.x, size.y * _WaveCoverDirection.w);
        float2 range = SAMPLE_TEXTURE2D_LOD(_WaveCoverDepth, sampler_WaveCoverDepth,
            (atlasPixel + 0.5) / atlasSize, 0).rg;
        if (range.x > 5e19 || travelDepth < range.x) break;
        if (travelDepth <= range.y) return 0.0;
        float end = range.y + _WaveCoverRecovery.x;
        float start = end - _WaveCoverRecovery.y;
        float recovered = _WaveCoverRecovery.y > 0.0001
            ? smoothstep(start, end, travelDepth)
            : (travelDepth >= end ? 1.0 : 0.0);
        open = min(open, recovered);
        if (open <= 0.0) return 0.0;
    }
    return open;
}
float HAW_WaveCoverage(float3 worldPosition)
{
    if (_WaveCoverEnabled < 0.5) return 1.0;
    float3 relative = worldPosition - _WaveCoverOrigin.xyz;
    float2 uv = float2(dot(relative, _WaveCoverU.xyz), dot(relative, _WaveCoverV.xyz));
    if (any(uv < 0.0) || any(uv > 1.0)) return 1.0;
    float2 size = float2(_WaveCoverU.w, _WaveCoverV.w);
    float2 pixel = uv * size - 0.5;
    float2 basePixel = floor(pixel);
    float2 weight = frac(pixel);
    float travelDepth = dot(relative, _WaveCoverDirection.xyz) + _WaveCoverOrigin.w;
    // Compare BEFORE interpolating. Interpolating depths would invent water
    // behind walls where an empty cell has a very distant obstacle depth.
    float a = HAW_CoverOpen(basePixel, size, travelDepth);
    float b = HAW_CoverOpen(basePixel + float2(1,0), size, travelDepth);
    float c = HAW_CoverOpen(basePixel + float2(0,1), size, travelDepth);
    float d = HAW_CoverOpen(basePixel + float2(1,1), size, travelDepth);
    return lerp(lerp(a, b, weight.x), lerp(c, d, weight.x), weight.y);
}
#endif
