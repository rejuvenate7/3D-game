#ifndef HAW_WATER_FORWARD_INCLUDED
#define HAW_WATER_FORWARD_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "HAW_Version.hlsl"
#include "HAW_Input.hlsl"
#include "HAW_Depth.hlsl"
#include "HAW_Waves.hlsl"
#include "HAW_Lighting.hlsl"
#include "HAW_Foam.hlsl"
#include "HAW_Refraction.hlsl"
#include "HAW_Caustics.hlsl"
#include "HAW_SurfaceEffects.hlsl"
#if defined(HAW_WAVE_COVER)
#include "HAW_WaveCover.hlsl"
float _WaveCoverEdgeFoam;
#endif

// Rotation support for planar water meshes whose local surface is XZ.
// Keep the original world-space mapping for unrotated oceans.
float3 HAW_SurfaceRight() { return normalize(TransformObjectToWorldDir(float3(1,0,0))); }
float3 HAW_SurfaceUp() { return normalize(TransformObjectToWorldNormal(float3(0,1,0))); }
float3 HAW_SurfaceForward() { return normalize(TransformObjectToWorldDir(float3(0,0,1))); }
bool HAW_IsRotatedSurface() { return dot(HAW_SurfaceUp(), float3(0,1,0)) < 0.99999; }
float3 HAW_SurfaceCoordinates(float3 worldPosition)
{
    if (!HAW_IsRotatedSurface()) return worldPosition;
    float3 relative = worldPosition - TransformObjectToWorld(float3(0,0,0));
    return float3(dot(relative, HAW_SurfaceRight()), dot(relative, HAW_SurfaceUp()),
                  dot(relative, HAW_SurfaceForward()));
}
float3 HAW_SurfaceVectorToWorld(float3 surfaceVector)
{
    if (!HAW_IsRotatedSurface()) return surfaceVector;
    return HAW_SurfaceRight() * surfaceVector.x + HAW_SurfaceUp() * surfaceVector.y
         + HAW_SurfaceForward() * surfaceVector.z;
}
float HAW_OrientedDepth(float3 surfaceWS, float3 sceneWS)
{
    if (!HAW_IsRotatedSurface()) return HAW_WaterDepth(surfaceWS, sceneWS);
    // Absolute separation also permits viewing the rotated plane from its reverse side
    // when the parent shader is configured to render both faces.
    return abs(dot(surfaceWS - sceneWS, HAW_SurfaceUp()));
}
float HAW_OrientedVertexDepth(float3 positionWS)
{
    if (!HAW_IsRotatedSurface()) return HAW_VertexWaterDepth(positionWS);
    float4 clip = TransformWorldToHClip(positionWS);
    if (clip.w <= 1e-5) return 1e4;
    float2 screenUV = saturate(ComputeScreenPos(clip).xy / clip.w);
    float2 uv = ClampAndScaleUVForBilinear(UnityStereoTransformScreenSpaceTex(screenUV), _CameraDepthTexture_TexelSize.xy);
    float rawDepth = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r;
    if (HAW_IsFarPlane(rawDepth)) return 1e4;
    float eyeDepth = -TransformWorldToView(positionWS).z;
    if (HAW_LinearEyeDepth(rawDepth) < eyeDepth - HAW_VERTEX_OCCLUDER_RANGE) return 1e4;
    return HAW_OrientedDepth(positionWS, HAW_ReconstructWorldPos(screenUV, rawDepth));
}

struct Attributes
{
    float4 positionOS : POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS    : TEXCOORD1;
    float4 screenPos  : TEXCOORD2;
    half crest        : TEXCOORD3; // 0..1 normalized wave height, for crest foam
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings WaterVert(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 normalWS = HAW_SurfaceVectorToWorld(float3(0.0, 1.0, 0.0));

#if defined(_HAW_WAVES)
    float4 waves[4] = { _WaveA, _WaveB, _WaveC, _WaveD };
    float3 waveNormal;
    float3 waveOffset = HAW_GerstnerOffset(HAW_SurfaceCoordinates(positionWS), waves, (int)_WaveCount, _WaveSpeed, _Time.y, waveNormal);
    // Fade waves out with horizontal camera distance (ocean mode: must end inside the fine inner grid).
    float distanceXZ = distance(HAW_SurfaceCoordinates(positionWS).xz, HAW_SurfaceCoordinates(_WorldSpaceCameraPos).xz);
    float fade = 1.0 - saturate((distanceXZ - _WaveFadeStart) / max(_WaveFadeEnd - _WaveFadeStart, 1e-3));
#if defined(_HAW_WAVE_DAMPING)
    // Waves calm down in shallow water, so a shoreline on flat ground doesn't follow the straight wave crests.
    fade *= HAW_ShallowWaterDamping(HAW_OrientedVertexDepth(positionWS), _WaveDampingDepth);
#endif
    positionWS += HAW_SurfaceVectorToWorld(waveOffset) * fade;
    normalWS = normalize(lerp(normalWS, HAW_SurfaceVectorToWorld(waveNormal), fade));
    output.crest = saturate(waveOffset.y * fade / max(HAW_GerstnerMaxAmplitude(waves, (int)_WaveCount), 1e-3));
#endif

    // Add-on Surface Effects (ripples, wakes): uniform branch, no variants, skipped when no source is active.
    UNITY_BRANCH
    if (_HAW_SurfaceEffectsEnabled > 0.5 && !HAW_IsRotatedSurface())
        positionWS.y += HAW_SampleSurfaceEffectsLOD(positionWS).r;

    output.positionWS = positionWS;
    output.normalWS = normalWS;
    output.positionCS = TransformWorldToHClip(positionWS);
    output.screenPos = ComputeScreenPos(output.positionCS);
    return output;
}

// Two scrolling world-space normal map samples, applied on top of the geometric (wave) normal.
// (A one-sample option was measured on the OnePlus 3T: ~1 fps, within noise, so it isn't offered.)
half3 HAW_DetailNormal(float3 positionWS, half3 geometricNormalWS)
{
    float2 uv = HAW_SurfaceCoordinates(positionWS).xz * _NormalTiling;
    float t = _Time.y * _NormalSpeed;
    half3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv + t * float2(1.0, 0.3)), _NormalStrength);
    half3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv * 0.77 - t * float2(0.4, 1.0)), _NormalStrength);
    half3 normalTS = normalize(half3(n1.xy + n2.xy, n1.z * n2.z));

    // World-space TBN around the geometric normal (the mesh has no tangents).
    half3 tangentWS = normalize(cross(geometricNormalWS, (half3)HAW_SurfaceVectorToWorld(float3(0.0, 0.0, 1.0))));
    half3 bitangentWS = cross(tangentWS, geometricNormalWS);
    return normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + geometricNormalWS * normalTS.z);
}

// ---- Water exclusion volumes (WaterExclusionVolume.cs) ----
// Boats register invisible boxes/ellipses. The ocean draws no water or foam inside them, so water never
// shows inside a boat. Set every frame by script as global arrays (no stencil buffer needed).
#define HAW_MAX_EXCLUSION_VOLUMES 32
float4x4 _WaterExclusionWorldToLocal[HAW_MAX_EXCLUSION_VOLUMES]; // World -> unit-volume space (-0.5..0.5)
float4 _WaterExclusionParams[HAW_MAX_EXCLUSION_VOLUMES];         // x = shape (0 box, 1 ellipse)
float _WaterExclusionCount;

bool HAW_InsideExclusionVolume(float3 positionWS)
{
    int count = min((int)_WaterExclusionCount, HAW_MAX_EXCLUSION_VOLUMES);
    for (int i = 0; i < count; i++)
    {
        float3 p = mul(_WaterExclusionWorldToLocal[i], float4(positionWS, 1.0)).xyz;
        if (abs(p.y) > 0.5) continue;
        bool inside = _WaterExclusionParams[i].x < 0.5
            ? (abs(p.x) <= 0.5 && abs(p.z) <= 0.5)        // Box
            : ((p.x * p.x + p.z * p.z) * 4.0 <= 1.0);      // Ellipse (oval footprint, like a hull)
        if (inside) return true;
    }
    return false;
}

half4 WaterFrag(Varyings input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    // No water or foam inside boats (WaterExclusionVolume). This applies to the ocean in BOTH shaders:
    // the scene's ocean material uses the Water Wall shader, so it must not be skipped there.
    // Spawned wave walls have their cover mask enabled and keep passing through boats.
#if defined(HAW_WAVE_COVER)
    if (_WaveCoverEnabled < 0.5 && HAW_InsideExclusionVolume(input.positionWS)) discard;
#else
    if (HAW_InsideExclusionVolume(input.positionWS)) discard;
#endif

#if defined(HAW_WAVE_COVER)
    float cover = HAW_WaveCoverage(input.positionWS);
    // Discard BEFORE depth writes, refraction, and lighting. Merely making alpha
    // zero would still let this ZWrite-On wall hide the ocean through dry gaps.
    clip(cover - 0.5);
#endif
    float2 screenUV = input.screenPos.xy / input.screenPos.w;
    float rawDepth = SampleSceneDepth(screenUV);
    float3 sceneWS = HAW_ReconstructWorldPos(screenUV, rawDepth);
    float waterDepth = HAW_IsFarPlane(rawDepth) ? 1e4 : HAW_OrientedDepth(input.positionWS, sceneWS);

    // Per-fragment view direction: ring triangles can be a kilometer long.
    half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
    half3 normalWS = HAW_DetailNormal(input.positionWS, normalize(input.normalWS));

    float4 effects = 0.0;
    UNITY_BRANCH
    if (_HAW_SurfaceEffectsEnabled > 0.5 && !HAW_IsRotatedSurface())
    {
        effects = HAW_SampleSurfaceEffects(input.positionWS);
        normalWS = normalize(normalWS + half3(effects.g, 0.0, effects.b));
    }

    half depthT = saturate(waterDepth / max(_DepthDistance, 1e-3));
    half4 baseColor = lerp(_ShallowColor, _DeepColor, depthT);
    half fresnel = HAW_Fresnel(normalWS, viewDirWS, _HorizonPower);
    baseColor.rgb = lerp(baseColor.rgb, _HorizonColor.rgb, fresnel * _HorizonColor.a);

#if defined(_HAW_RECEIVE_SHADOWS)
    // Use URP's full overload (shadow coord + world position + shadow mask). Unlike the short
    // GetMainLight(shadowCoord), it fades shadows out at the URP asset's Max Distance and ignores
    // points beyond it, instead of reading leftover shadow-map data there (which showed up as
    // stray dark lines on distant water that popped in and out as the camera moved).
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
#else
    Light mainLight = GetMainLight();
#endif
    half3 color = HAW_StylizedDiffuse(baseColor.rgb, normalWS, mainLight);
    color += HAW_StylizedSpecular(normalWS, viewDirWS, mainLight, _Smoothness, _SpecularColor.rgb);

#if defined(_HAW_REFLECTIONS)
    // Environment reflection (reflection probes / skybox), stronger at grazing angles.
    half3 reflectDir = reflect(-viewDirWS, normalWS);
    half3 reflection = GlossyEnvironmentReflection(reflectDir, input.positionWS, 1.0 - _Smoothness, 1.0, screenUV);
    color += reflection * (fresnel * _ReflectionStrength);
#endif

    half alpha = baseColor.a;
    alpha *= _EdgeFade > 0.0 ? saturate(waterDepth / _EdgeFade) : 1.0;

    // Foam: intersection, surface and shore bands combine with max and are lit like the water.
    half foam = 0.0;
#if defined(_HAW_INTERSECTION_FOAM) || defined(_HAW_SURFACE_FOAM) || defined(_HAW_SHORE_WAVES)
    float2 uvWS = HAW_SurfaceCoordinates(input.positionWS).xz;
    float2 foamScroll = _Time.y * _FoamSpeed * float2(1.0, 0.6);
#endif
#if defined(_HAW_INTERSECTION_FOAM)
    foam = max(foam, HAW_IntersectionFoam(waterDepth, uvWS, TEXTURE2D_ARGS(_FoamTexture, sampler_FoamTexture),
        _IntersectionFoamWidth, _IntersectionFoamSoftness, _FoamTiling, foamScroll));
#endif
#if defined(_HAW_SURFACE_FOAM)
    foam = max(foam, HAW_SurfaceFoam(uvWS, input.crest, TEXTURE2D_ARGS(_FoamTexture, sampler_FoamTexture),
        _SurfaceFoamAmount, _SurfaceFoamCrest, _FoamTiling, foamScroll));
#endif
#if defined(_HAW_SHORE_WAVES)
    half shoreNoise = SAMPLE_TEXTURE2D(_FoamTexture, sampler_FoamTexture, uvWS * (_FoamTiling * 0.3)).r;
    foam = max(foam, HAW_ShoreWaves(waterDepth, uvWS, shoreNoise, _ShoreWaveCount, _ShoreWaveSpeed,
        _ShoreWaveWidth, _ShoreWaveRange, _Time.y));
#endif
    foam = max(foam, (half)saturate(effects.a));
#if defined(HAW_WAVE_COVER)
    // Bilinear cutout boundaries give a continuous contour; foam softens its
    // appearance without reintroducing water/depth writes in the protected area.
    foam = max(foam, (half)((1.0 - smoothstep(0.5, 0.95, cover)) * _WaveCoverEdgeFoam));
#endif
    foam *= _FoamColor.a;
    color = lerp(color, HAW_StylizedDiffuse(_FoamColor.rgb, normalWS, mainLight) * 1.6, foam);
    alpha = lerp(alpha, 1.0, foam);

    // What is seen through the water: caustic light on the scene below, optionally refracted.
    half3 caustics = 0.0;
#if defined(_HAW_CAUSTICS)
    caustics = HAW_Caustics(HAW_SurfaceCoordinates(sceneWS), waterDepth, TEXTURE2D_ARGS(_CausticsTexture, sampler_CausticsTexture),
        _CausticsTiling, _CausticsSpeed, _CausticsStrength, _CausticsDepth, _Time.y) * mainLight.color;
#endif
    // Fog per fragment: linear fog saturates per vertex, which is wrong across kilometer-long ring triangles.
    float viewZ = -TransformWorldToView(input.positionWS).z;
    half fogFactor = ComputeFogFactorZ0ToFar(max(viewZ - _ProjectionParams.y, 0.0));

    bool refract = false;
#if defined(_HAW_REFRACTION)
    // Falls back to alpha blending when this camera has no opaque texture (never samples an unset texture).
    refract = _HAW_OpaqueTextureAvailable > 0.5;
#endif
    UNITY_BRANCH
    if (refract)
    {
        // The opaque texture is already fogged: fog only the water's own color, then blend over it.
        half3 refractedColor;
        if (HAW_IsRotatedSurface())
        {
            // Project the normal perturbation into screen space instead of using world XZ.
            float3 baseNormal = HAW_SurfaceUp();
            float3 perturbationVS = mul((float3x3)UNITY_MATRIX_V, (float3)normalWS - baseNormal);
            float2 displacedUV = saturate(screenUV + perturbationVS.xy * _RefractionStrength);
            float sampleEyeDepth = HAW_LinearEyeDepth(SampleSceneDepth(displacedUV));
            refractedColor = SampleSceneColor(sampleEyeDepth < viewZ ? screenUV : displacedUV);
        }
        else
        {
            refractedColor = HAW_Refraction(screenUV, normalWS, _RefractionStrength, viewZ);
        }
        half3 behind = refractedColor + caustics * ComputeFogIntensity(fogFactor);
        color = lerp(behind, MixFog(color, fogFactor), alpha);
        alpha = 1.0;
    }
    else
    {
        // Alpha blending shows the framebuffer through (1 - alpha). Adding k*(1-a)/a here yields exactly
        // a*c + (1-a)*(dst + k) after blending (clamped on LDR targets, so caustics only get weaker).
        color += caustics * ((1.0 - alpha) / max(alpha, 0.05));
        color = MixFog(color, fogFactor);
    }
    return half4(color, alpha);
}

#endif
