using System.Collections.Generic;
using HardArtcore.ShoreLine;
using UnityEngine;

// Matches planar ShoreLine water. Contact is evaluated against each surface's actual pose,
// never against a fixed world-height death limit. No Rigidbody or solid water collider is needed.
[DefaultExecutionOrder(11000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class WaterHazardSurface : MonoBehaviour
{
    public enum HazardShape { OceanVolume, WaveWall }
    public static readonly List<WaterHazardSurface> Active = new List<WaterHazardSurface>();
    public HazardShape shape = HazardShape.OceanVolume;
    [Min(0.01f)] public float wallThickness = 0.8f;
    [Min(1f)] public float oceanDepth = 1000f;
    [Tooltip("Small allowance for capsule sampling and the visual wave approximation.")]
    [Min(0f)] public float contactPadding = 0.1f;
    [Header("Wave wall: hiding behind cover")]
    [Tooltip("Share of your body's outline that must be exposed to the wave to be hit (0.35 = 35%). " +
             "A shoulder or the top of your head poking out of cover no longer counts. 0 = any exposed point kills (old behaviour).")]
    [Range(0f, 1f)] public float exposureToKill = 0.35f;
    [Tooltip("Also hit if the centre of a body part is exposed, even when less than the share above is.")]
    public bool centreExposureKills = true;
    [Tooltip("Extra safety margin around the player for the wave's cover check, in metres. 0 = cover wins when close.")]
    [Min(0f)] public float coverContactPadding = 0f;
    [Tooltip("Moving cover (ships/boats with ShipSailing or FollowOceanHeight) is checked live when the wave reaches you, " +
             "since it has moved since the wave spawned. You are sheltered if it is between you and the wave within this many metres.")]
    [Min(0f)] public float movingCoverReach = 9f;
    [Tooltip("Match the asset's Gerstner waves. GPU-only wakes and scene-depth damping cannot be sampled here.")]
    public bool sampleAnimatedWaves = true;

    public struct Pose
    {
        public Vector3 position, scale;
        public Quaternion rotation;
        public Matrix4x4 worldToLocal;
        public Vector3 Up => rotation * Vector3.up;
        public Vector3 Right => rotation * Vector3.right;
        public Vector3 Forward => rotation * Vector3.forward;
        public bool Tilted => Vector3.Dot(Up, Vector3.up) < 0.99999f;
    }
    public Pose PreviousPose { get; private set; }
    private MeshFilter filter;
    private MeshRenderer meshRenderer;
    private Bounds localBounds;
    private static readonly string[] WaveNames = { "_WaveA", "_WaveB", "_WaveC", "_WaveD" };
    private readonly Vector4[] waves = new Vector4[4];
    private float waveSpeed, waveFadeStart, waveFadeEnd, maximumAmplitude;
    private int cacheFrame = -1;
    private Camera waterCamera;
    private WaveCoverMask coverMask;
    public float MaximumWaveDisplacement { get { RefreshMaterial(); return maximumAmplitude; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { Active.Clear(); movingCache.Clear(); }

    private void OnEnable()
    {
        filter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        cacheFrame = -1;
        ResetPoseHistory();
        if (!Active.Contains(this)) Active.Add(this);
    }
    private void OnDisable() { Active.Remove(this); }
    private void LateUpdate() { PreviousPose = CapturePose(); }
    public void ResetPoseHistory() { PreviousPose = CapturePose(); }

    public Pose CapturePose()
    {
        Vector3 scale = transform.lossyScale;
        // These water meshes must have positive scales and no sheared parents.
        scale = new Vector3(Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                            Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                            Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        Pose p = new Pose { position = transform.position, rotation = transform.rotation, scale = scale };
        p.worldToLocal = Matrix4x4.TRS(p.position, p.rotation, p.scale).inverse;
        return p;
    }
    public static Pose Interpolate(Pose a, Pose b, float t)
    {
        Pose p = new Pose {
            position = Vector3.Lerp(a.position, b.position, t),
            rotation = Quaternion.Slerp(a.rotation, b.rotation, t),
            scale = Vector3.Lerp(a.scale, b.scale, t)
        };
        p.worldToLocal = Matrix4x4.TRS(p.position, p.rotation, p.scale).inverse;
        return p;
    }

    private void RefreshMaterial()
    {
        if (cacheFrame == Time.frameCount) return;
        cacheFrame = Time.frameCount;
        localBounds = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : new Bounds();
        Material m = meshRenderer != null ? meshRenderer.sharedMaterial : null;
        int count = sampleAnimatedWaves && m != null && m.IsKeywordEnabled("_HAW_WAVES")
            && m.HasProperty("_WaveCount") ? Mathf.Clamp(Mathf.RoundToInt(m.GetFloat("_WaveCount")), 0, 4) : 0;
        for (int i = 0; i < 4; i++) waves[i] = i < count && m.HasProperty(WaveNames[i]) ? m.GetVector(WaveNames[i]) : Vector4.zero;
        waveSpeed = m != null && m.HasProperty("_WaveSpeed") ? m.GetFloat("_WaveSpeed") : 0f;
        waveFadeStart = m != null && m.HasProperty("_WaveFadeStart") ? m.GetFloat("_WaveFadeStart") : 150f;
        waveFadeEnd = m != null && m.HasProperty("_WaveFadeEnd") ? m.GetFloat("_WaveFadeEnd") : 400f;
        maximumAmplitude = GerstnerWaves.MaxAmplitude(waves);
        WaterSurface surface = GetComponent<WaterSurface>();
        waterCamera = surface != null && surface.FollowCamera != null ? surface.FollowCamera : Camera.main;
    }

    private static Vector3 Coordinates(Vector3 world, Pose p)
    {
        if (!p.Tilted) return world;
        Vector3 relative = world - p.position;
        return new Vector3(Vector3.Dot(relative, p.Right), Vector3.Dot(relative, p.Up), Vector3.Dot(relative, p.Forward));
    }

    private float SurfaceHeight(Vector3 coordinates, Pose p, float time)
    {
        float baseHeight = p.Tilted ? localBounds.center.y * p.scale.y
                                  : p.position.y + localBounds.center.y * p.scale.y;
        if (maximumAmplitude <= 0f) return baseHeight;
        float height = GerstnerWaves.SampleHeight(coordinates, waves, waveSpeed, time, baseHeight);
        if (waterCamera != null)
        {
            Vector3 cameraCoordinates = Coordinates(waterCamera.transform.position, p);
            float distance = Vector2.Distance(new Vector2(coordinates.x, coordinates.z),
                                             new Vector2(cameraCoordinates.x, cameraCoordinates.z));
            float fade = 1f - Mathf.Clamp01((distance - waveFadeStart) / Mathf.Max(0.001f, waveFadeEnd - waveFadeStart));
            height = Mathf.Lerp(baseHeight, height, fade);
        }
        return height;
    }

    public bool TouchesCapsule(Vector3 bottom, Vector3 top, float radius, Pose pose, float time)
    {
        RefreshMaterial();
        if (filter == null || filter.sharedMesh == null) return false;
        float reach = Mathf.Max(0.01f, radius) + Mathf.Max(0f, contactPadding);
        // Sample sphere centers along the full capsule, including a sliding player's shorter body.
        int segments = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(bottom, top) / Mathf.Max(0.1f, radius)), 1, 32);
        for (int i = 0; i <= segments; i++)
        {
            Vector3 center = Vector3.Lerp(bottom, top, i / (float)segments);
            Vector3 local = pose.worldToLocal.MultiplyPoint3x4(center);
            float footprintReach = reach + maximumAmplitude;
            if (local.x < localBounds.min.x - footprintReach / pose.scale.x || local.x > localBounds.max.x + footprintReach / pose.scale.x ||
                local.z < localBounds.min.z - footprintReach / pose.scale.z || local.z > localBounds.max.z + footprintReach / pose.scale.z) continue;
            float restDistance = Vector3.Dot(center - pose.position, pose.Up) - localBounds.center.y * pose.scale.y;
            float envelope = reach + maximumAmplitude;
            if (shape == HazardShape.WaveWall && Mathf.Abs(restDistance) > envelope + wallThickness * 0.5f) continue;
            if (shape == HazardShape.OceanVolume && (restDistance > envelope || restDistance < -oceanDepth - envelope)) continue;
            Vector3 coordinates = Coordinates(center, pose);
            float signedDistance = coordinates.y - SurfaceHeight(coordinates, pose, time);
            if (shape == HazardShape.WaveWall)
            {
                if (Mathf.Abs(signedDistance) <= reach + wallThickness * 0.5f &&
                    ExposedWaveTouchesSphere(center, radius, pose, time)) return true;
            }
            else if (signedDistance <= reach && signedDistance >= -oceanDepth - reach) return true;
        }
        return false;
    }
    private bool ExposedWaveTouchesSphere(Vector3 center, float radius, Pose pose, float time)
    {
        if (coverMask == null) coverMask = GetComponent<WaveCoverMask>();
        if (coverMask == null || !coverMask.Ready) return true;
        float reach = Mathf.Max(0.01f, radius) + Mathf.Max(0f, coverContactPadding);
        // Sample a disk across the sphere silhouette, not only its center.
        // This catches shoulders/head exposed over partial cover. Smaller cover
        // cells improve the accuracy of the sampled silhouette and visual cutout.
        float spacing = Mathf.Max(0.03f, Mathf.Min(coverMask.CellSize.x, coverMask.CellSize.y) * 0.5f);
        int rings = Mathf.Clamp(Mathf.CeilToInt(reach / spacing), 2, 12);
        // Count how much of the body's outline is exposed (each sample weighted by the area it represents),
        // instead of dying the moment any single point is exposed.
        bool centreExposed = ExposedWavePoint(center, reach, pose, time);
        if (centreExposed && centreExposureKills) return true;
        if (exposureToKill <= 0f && centreExposed) return true;
        float exposedArea = 0f, totalArea = 0f;
        float ringWidth = reach / rings;
        float centreArea = Mathf.PI * ringWidth * ringWidth * 0.25f;
        totalArea += centreArea;
        if (centreExposed) exposedArea += centreArea;
        for (int ring = 1; ring <= rings; ring++)
        {
            float planeRadius = reach * ring / rings;
            float normalReach = Mathf.Sqrt(Mathf.Max(0f, reach * reach - planeRadius * planeRadius));
            int spokes = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * planeRadius / spacing), 8, 64);
            float sampleArea = 2f * Mathf.PI * planeRadius * ringWidth / spokes;
            for (int spoke = 0; spoke < spokes; spoke++)
            {
                float angle = spoke * (2f * Mathf.PI / spokes);
                Vector3 point = center + pose.Right * (Mathf.Cos(angle) * planeRadius)
                                       + pose.Forward * (Mathf.Sin(angle) * planeRadius);
                totalArea += sampleArea;
                if (ExposedWavePoint(point, normalReach, pose, time))
                {
                    if (exposureToKill <= 0f) return true;
                    exposedArea += sampleArea;
                }
            }
        }
        return totalArea > 0f && exposedArea / totalArea >= exposureToKill;
    }
    private bool ExposedWavePoint(Vector3 point, float normalReach, Pose pose, float time)
    {
        Vector3 local = pose.worldToLocal.MultiplyPoint3x4(point);
        float amplitudeReach = maximumAmplitude;
        if (local.x < localBounds.min.x - amplitudeReach / pose.scale.x ||
            local.x > localBounds.max.x + amplitudeReach / pose.scale.x ||
            local.z < localBounds.min.z - amplitudeReach / pose.scale.z ||
            local.z > localBounds.max.z + amplitudeReach / pose.scale.z) return false;
        Vector3 coordinates = Coordinates(point, pose);
        float signedDistance = coordinates.y - SurfaceHeight(coordinates, pose, time);
        if (Mathf.Abs(signedDistance) > normalReach + wallThickness * 0.5f) return false;
        Vector3 onWater = point - pose.Up * signedDistance;
        // The collider slab has thickness: a player behind a thin wall must
        // also be sheltered BEFORE the visible wave plane crosses that wall.
        if (!coverMask.IsWaterVisible(onWater) || !coverMask.IsWaterVisible(point)) return false;
        // Live check for moving cover (ships): is a moving object between this point and the incoming wave?
        return !BlockedByMovingCover(point, pose.Up);
    }

    // ---------- Moving cover (ships / floating boats) ----------
    private static readonly RaycastHit[] coverHits = new RaycastHit[8];
    private static readonly Dictionary<Collider, bool> movingCache = new Dictionary<Collider, bool>();

    public static bool IsMovingCover(Collider collider)
    {
        if (collider == null) return false;
        if (movingCache.TryGetValue(collider, out bool moving)) return moving;
        moving = collider.GetComponentInParent<ShipSailing>() != null || collider.GetComponentInParent<FollowOceanHeight>() != null;
        movingCache[collider] = moving;
        return moving;
    }

    private bool BlockedByMovingCover(Vector3 point, Vector3 waveTravel)
    {
        if (movingCoverReach <= 0f) return false;
        // The wave travels along its local up, so it arrives from the opposite direction.
        int count = Physics.RaycastNonAlloc(point, -waveTravel, coverHits, movingCoverReach, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = coverHits[i].collider;
            if (c == null || !c.enabled) continue;
            if (c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (IsMovingCover(c)) return true;
        }
        return false;
    }

}
