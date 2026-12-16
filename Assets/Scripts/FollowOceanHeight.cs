using UnityEngine;

// Makes an object (boat, buoy, floating platform...) rise and fall with the ocean.
// When the game starts it remembers how high the object is relative to the ocean, and keeps that
// same offset as the water level changes. Only the height changes; X/Z and rotation stay as placed.
//
// Setup: add this to each floating object, OR to one parent object to move all of its children together.
[DefaultExecutionOrder(-100)] // After WaterEventDirector (-200) moves the ocean, before the player (0) moves.
[DisallowMultipleComponent]
public class FollowOceanHeight : MonoBehaviour
{
    [Tooltip("The ocean to follow. Empty uses the ocean assigned on WaterEventDirector.")]
    public Transform ocean;

    [Header("Floating motion (optional)")]
    [Tooltip("Gentle up/down bob in metres. 0 = no bobbing (stays exactly at its offset).")]
    [Min(0f)] public float bobHeight = 0f;
    [Tooltip("Seconds for one bob up and down.")]
    [Min(0.1f)] public float bobPeriod = 3f;
    [Tooltip("Gentle side-to-side rocking in degrees. 0 = no rocking.")]
    [Range(0f, 15f)] public float rockAngle = 0f;

    [Header("Player")]
    [Tooltip("Lift the player with this object when they stand on it, so they rise smoothly with a boat instead of being pushed.")]
    public bool carryPlayer = true;

    private float oceanStartY, objectStartY, phase;
    private Quaternion startRotation, placedRotation;
    private Vector3 placedPosition;
    // The direction the object faces before rocking is added. ShipSailing updates this as it steers.
    public Quaternion BaseRotation { get => startRotation; set => startRotation = value; }
    private bool ready;
    private PlayerMovement player;
    private CharacterController playerController;

    private void Start()
    {
        if (ocean == null && WaterEventDirector.Active != null && WaterEventDirector.Active.ocean != null)
            ocean = WaterEventDirector.Active.ocean.transform;
        if (ocean == null) { Debug.LogWarning("FollowOceanHeight: no ocean found. Assign the Ocean.", this); enabled = false; return; }
        // The starting relationship: object height vs. the ocean's default height at scene start.
        oceanStartY = ocean.position.y;
        objectStartY = transform.position.y;
        startRotation = transform.rotation;
        placedPosition = transform.position; placedRotation = transform.rotation;
        phase = Random.value * Mathf.PI * 2f; // So several boats don't bob in sync.
        player = FindFirstObjectByType<PlayerMovement>();
        if (player != null) playerController = player.GetComponent<CharacterController>();
        ready = true;
    }

    // Every floating object, so a respawn can update them all instantly after the water resets.
    private static readonly System.Collections.Generic.List<FollowOceanHeight> all = new System.Collections.Generic.List<FollowOceanHeight>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { all.Clear(); }
    private void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    private void OnDisable() { all.Remove(this); }

    // Moves every floating object to its correct height for the ocean right now (used on respawn).
    public static void SnapAllNow()
    {
        foreach (FollowOceanHeight f in all) if (f != null && f.isActiveAndEnabled) f.Apply(false);
        Physics.SyncTransforms();
    }

    private void Update() { Apply(true); }

    private void Apply(bool allowCarry)
    {
        if (!ready || ocean == null) return;
        float bob = bobHeight > 0f ? Mathf.Sin(Time.time * Mathf.PI * 2f / bobPeriod + phase) * bobHeight : 0f;
        float targetY = objectStartY + (ocean.position.y - oceanStartY) + bob;
        float delta = targetY - transform.position.y;

        // Carry the player first if they are standing on this object.
        if (allowCarry && carryPlayer && Mathf.Abs(delta) > 0.00001f && PlayerStandingOnThis())
            playerController.Move(Vector3.up * delta);

        Vector3 position = transform.position;
        position.y = targetY;
        transform.position = position;

        if (rockAngle > 0f)
        {
            float t = Time.time * Mathf.PI * 2f / (bobPeriod * 1.7f) + phase;
            transform.rotation = startRotation * Quaternion.Euler(Mathf.Sin(t) * rockAngle, 0f, Mathf.Cos(t * 0.8f) * rockAngle * 0.6f);
        }
    }

    // True when the ground right under the player's feet is one of this object's colliders (or its children's).
    private bool PlayerStandingOnThis()
    {
        if (player == null || playerController == null || !player.isActiveAndEnabled || !playerController.enabled) return false;
        Vector3 feet = player.transform.TransformPoint(playerController.center) +
                       Vector3.down * (playerController.height * 0.5f - playerController.radius);
        if (!Physics.SphereCast(feet + Vector3.up * 0.1f, playerController.radius * 0.9f, Vector3.down, out RaycastHit hit,
                                playerController.skinWidth + 0.35f, ~0, QueryTriggerInteraction.Ignore)) return false;
        return hit.collider != null && hit.collider.transform.IsChildOf(transform);
    }

    // Back to exactly where it was placed in the scene (used when the run fully restarts).
    public void ResetToStart()
    {
        if (!ready) return;
        startRotation = placedRotation;
        transform.SetPositionAndRotation(placedPosition, placedRotation);
        Apply(false); // Then to the right height for the current water level.
    }

    // Re-measure the offset (e.g. after moving the object while playing).
    [ContextMenu("Re-capture Offset Now")]
    public void Recapture()
    {
        if (ocean == null) return;
        oceanStartY = ocean.position.y;
        objectStartY = transform.position.y;
        startRotation = transform.rotation;
    }
}
