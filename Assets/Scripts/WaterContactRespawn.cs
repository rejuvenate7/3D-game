using UnityEngine;

[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerMovement), typeof(CharacterController))]
public class WaterContactRespawn : MonoBehaviour
{
    [Min(0f)] public float respawnGraceSeconds = 1f;

    [Header("Boats and ships (ocean only; wave walls still kill)")]
    [Tooltip("The ocean can't drown you while a boat or ship (FollowOceanHeight / ShipSailing) is under you, " +
             "including while jumping on its deck.")]
    public bool protectOnBoats = true;
    [Tooltip("Still protected while this high above the boat (metres), e.g. mid-jump on the deck.")]
    [Min(0.1f)] public float boatProtectHeight = 3f;

    [Tooltip("Smaller = more checks during fast movement. This is a spatial sampling distance in metres.")]
    [Range(0.02f, 0.5f)] public float maximumSweepStep = 0.15f;
    private PlayerMovement player;
    private CharacterController controller;
    private PlayerSoundEffects sounds;
    private Vector3 previousBottom, previousTop;
    private float previousRadius, ignoreUntil;
    private bool hasPrevious;
    private bool warnedMissingManager;

    private void Awake()
    {
        player = GetComponent<PlayerMovement>();
        controller = GetComponent<CharacterController>();
        sounds = GetComponent<PlayerSoundEffects>();
    }
    private void OnEnable() { hasPrevious = false; }

    private void Capsule(out Vector3 bottom, out Vector3 top, out float radius)
    {
        Vector3 scale = transform.lossyScale;
        radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float height = Mathf.Max(radius * 2f, controller.height * Mathf.Abs(scale.y));
        Vector3 center = transform.TransformPoint(controller.center);
        Vector3 halfAxis = transform.up * (height * 0.5f - radius);
        bottom = center - halfAxis;
        top = center + halfAxis;
    }

    private static readonly RaycastHit[] boatHits = new RaycastHit[8];
    // True when a floating boat or ship is directly below the player's feet (within boatProtectHeight).
    private bool BoatUnderPlayer(Vector3 bottom, float radius)
    {
        int count = Physics.SphereCastNonAlloc(bottom + Vector3.up * 0.1f, radius, Vector3.down, boatHits,
                                               boatProtectHeight + 0.1f, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue; Collider nearestCollider = null;
        for (int i = 0; i < count; i++)
        {
            Collider c = boatHits[i].collider;
            if (c == null || c.transform.IsChildOf(transform) || boatHits[i].distance >= nearest) continue;
            if (c.GetComponentInParent<WaterHazardSurface>() != null) continue;
            nearest = boatHits[i].distance; nearestCollider = c;
        }
        return nearestCollider != null && WaterHazardSurface.IsMovingCover(nearestCollider);
    }

    // Call after any external, non-water teleport to avoid sweeping across the teleport path.
    public void ResetContactHistory() { hasPrevious = false; }
    public void GrantRespawnGrace(float seconds)
    {
        hasPrevious = false;
        ignoreUntil = Mathf.Max(ignoreUntil, Time.time + Mathf.Max(0f, seconds));
    }

    private void LateUpdate()
    {
        if (!player.isActiveAndEnabled || !controller.enabled) { hasPrevious = false; return; }
        Capsule(out Vector3 bottom, out Vector3 top, out float radius);
        // No timer: protected only while a boat is actually under you. Leave it and the ocean is deadly at once.
        bool onBoat = protectOnBoats && BoatUnderPlayer(bottom, radius);
        if (!hasPrevious) { previousBottom = bottom; previousTop = top; previousRadius = radius; hasPrevious = true; }
        if (Time.time >= ignoreUntil)
        {
            for (int i = 0; i < WaterHazardSurface.Active.Count; i++)
            {
                WaterHazardSurface surface = WaterHazardSurface.Active[i];
                if (surface == null || !surface.isActiveAndEnabled) continue;
                // On a ship the ocean itself can't drown you, but wave walls still can.
                if (surface.shape == WaterHazardSurface.HazardShape.OceanVolume)
                {
                    if (ShipSailing.PlayerAboard || onBoat) continue;
                }
                WaterHazardSurface.Pose oldPose = surface.PreviousPose, newPose = surface.CapturePose();
                float playerTravel = Mathf.Max(Vector3.Distance(previousBottom, bottom), Vector3.Distance(previousTop, top));
                float surfaceTravel = Vector3.Distance(oldPose.position, newPose.position);
                // Include rotation so externally rotated hazards also receive intermediate contact checks.
                float arm = Mathf.Max(Vector3.Distance(bottom, newPose.position), Vector3.Distance(top, newPose.position));
                float rotationTravel = Quaternion.Angle(oldPose.rotation, newPose.rotation) * Mathf.Deg2Rad * arm;
                float spacing = Mathf.Max(0.02f, Mathf.Min(maximumSweepStep, radius * 0.5f));
                int steps = Mathf.Max(1, Mathf.CeilToInt((playerTravel + surfaceTravel + rotationTravel) / spacing));
                for (int step = 0; step <= steps; step++)
                {
                    float t = step / (float)steps;
                    var pose = WaterHazardSurface.Interpolate(oldPose, newPose, t);
                    float time = Mathf.Lerp(Time.time - Time.deltaTime, Time.time, t);
                    if (!surface.TouchesCapsule(Vector3.Lerp(previousBottom, bottom, t), Vector3.Lerp(previousTop, top, t),
                        Mathf.Lerp(previousRadius, radius, t), pose, time)) continue;
                    ignoreUntil = Time.time + Mathf.Max(0f, respawnGraceSeconds);
                    // Splash plays as a 2D sound on the player, so it is still heard after the respawn teleport.
                    if (sounds == null) sounds = GetComponent<PlayerSoundEffects>();
                    if (sounds != null) sounds.PlaySplash();
                    bool handled = CheckpointManager.Instance != null && CheckpointManager.Instance.HandleWaterDeath(player);
                    if (!handled)
                    {
                        if (!warnedMissingManager)
                        {
                            warnedMissingManager = true;
                            Debug.LogError("Water contact works, but an active configured CheckpointManager is needed for checkpoint/health/timer rules.", this);
                        }
                        WaterEventDirector.Active?.HandlePlayerDeath();
                        player.Respawn();
                    }
                    hasPrevious = false;
                    return;
                }
            }
        }
        previousBottom = bottom; previousTop = top; previousRadius = radius;
    }
}
