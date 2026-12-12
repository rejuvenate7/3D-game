// Invisible mask used by BoatWaterMask. It draws nothing on screen; it only marks the pixels where it
// is visible (stencil bit 128) so the ShoreLine ocean skips them. Drawn just before the water.
Shader "Hidden/ParkourIslands/BoatWaterMask"
{
    Properties
    {
        [HideInInspector] _ColorMask ("Color Mask", Float) = 0
        [HideInInspector] _PushToCamera ("Push Toward Camera (m)", Float) = 0.05
        [HideInInspector] _Flatten ("Flatten To Lid", Float) = 1
        [HideInInspector] _LidY ("Lid Height (world Y)", Float) = 0
        [HideInInspector] _DebugColor ("Debug Color", Color) = (1, 0, 1, 0.5)
    }
    SubShader
    {
        // Drawn right after all solid objects (so the hull's depth exists) and always before any water,
        // even if the water material uses a custom render queue.
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+499" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BoatWaterMask"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask [_ColorMask]   // 0 = invisible. The debug view sets it to draw magenta.
            ZWrite Off       // Never hides anything behind it.
            ZTest LEqual     // Hidden by the boat's own hull, so water outside the hull is unaffected.
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil
            {
                Ref 128
                WriteMask 128
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            float _PushToCamera;
            float _Flatten;
            float _LidY;

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // Move each vertex a few cm toward the camera. A mask that copies the boat's surface then
                // always wins the depth test against that surface (no z-fighting / flicker), at any angle.
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                // "Inside only": every part of the mesh below the water line is lifted up to just above the
                // water. The underwater hull collapses into a flat lid that fills the hull at water level,
                // exactly where water would show inside the boat. The hull's outside below that level is no
                // longer part of the mask, so the ocean and its foam still meet the outside of the boat.
                positionWS.y = lerp(positionWS.y, max(positionWS.y, _LidY), _Flatten);
                float3 toCamera = GetCameraPositionWS() - positionWS;
                float distance = length(toCamera);
                positionWS += toCamera / max(distance, 1e-4) * min(_PushToCamera, distance * 0.5);
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 _DebugColor;
            half4 frag(Varyings input) : SV_Target { return _DebugColor; }
            ENDHLSL
        }
    }
    Fallback Off
}
