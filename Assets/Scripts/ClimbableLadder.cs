using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class ClimbableLadder : MonoBehaviour
{
    public static readonly List<ClimbableLadder> Active = new List<ClimbableLadder>();
    [Header("Place these two markers yourself")]
    public Transform startPoint;
    public Transform endPoint;
    [Tooltip("Parent containing only the ladder meshes/colliders. Used for collision filtering, not path direction.")]
    public Transform ladderModel;
    public bool fitTriggerToModel = true;
    [Min(0.05f)] public float triggerPadding = 0.65f;
    [Tooltip("Extra reach on this trigger object's local -X (left) side, in world metres. Does not change the right edge or climb path.")]
    [Min(0f)] public float extraLeftPadding = 0.25f;
    // Retain old serialized data for compatibility; surfaceGrabPadding defines grab reach.
    [HideInInspector] public float grabDistance = 1.4f;
    [Header("Grab near actual ladder geometry")]
    [Tooltip("Maximum gap from the player's capsule surface to a solid ladder collider, in world metres. Independent of the big trigger box.")]
    [Min(0f)] public float surfaceGrabPadding = 0.15f;
    [Tooltip("Optional explicit ladder colliders. Assign the actual MeshCollider here to exclude oversized helper boxes. If empty, solid colliders under Ladder Model are used.")]
    public Collider[] grabColliders;
    private readonly Collider[] grabHits = new Collider[64];
    [Header("Climbing")]
    [Min(0.1f)] public float climbSpeed = 4f;
    [Min(0.1f)] public float acceleration = 25f;
    [Min(0f)] public float jumpAwaySpeed = 5f;
    [Min(0f)] public float jumpUpSpeed = 7f;
    [Header("Safe exit")]
    [Tooltip("Optional player-root marker on the top platform. It is still checked for a floor and clear space.")]
    public Transform topExitPoint;
    [Min(0.05f)] public float topClearance = 0.15f;
    [Min(0.1f)] public float topExitSpeed = 4f;
    [Min(0.5f)] public float exitReach = 2.2f;
    [Min(0.1f)] public float maximumExitRise = 0.8f;
    [Tooltip("Optional additional rung/ladder colliders outside Ladder Model. Never add the floor, ceiling or platform.")]
    public Collider[] additionalLadderColliders;

    public struct Path
    {
        public Vector3 bottom, top, direction;
        public float length;
        public Vector3 Point(float distance) => bottom + direction * Mathf.Clamp(distance, 0f, length);
        public float Distance(Vector3 point) => Mathf.Clamp(Vector3.Dot(point - bottom, direction), 0f, length);
    }
    private BoxCollider volume;
    public Transform Model => ladderModel != null ? ladderModel : (transform.parent != null ? transform.parent : transform);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { Active.Clear(); }
    private void OnEnable()
    {
        volume = GetComponent<BoxCollider>();
        if (volume != null) volume.isTrigger = true;
        if (!Active.Contains(this)) Active.Add(this);
    }
    private void OnDisable() { Active.Remove(this); }
    private void OnValidate()
    {
        volume = GetComponent<BoxCollider>();
        if (volume != null) volume.isTrigger = true;
    }
    public bool TryGetPath(out Path path)
    {
        path = default;
        if (startPoint == null || endPoint == null) return false;
        Vector3 delta = endPoint.position - startPoint.position;
        float length = delta.magnitude;
        if (length < 0.1f || delta.y <= 0.01f) return false;
        path = new Path { bottom = startPoint.position, top = endPoint.position,
            direction = delta / length, length = length };
        if (fitTriggerToModel)
        {
            Bounds bounds = new Bounds(startPoint.position, Vector3.zero);
            bounds.Encapsulate(endPoint.position);
            FitTrigger(bounds);
        }
        return true;
    }
    private void FitTrigger(Bounds world)
    {
        if (volume == null) volume = GetComponent<BoxCollider>();
        if (volume == null) return;
        world.Expand(new Vector3(triggerPadding * 2f, 2f + triggerPadding * 2f, triggerPadding * 2f));
        Bounds local = new Bounds(transform.InverseTransformPoint(world.center), Vector3.zero);
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    local.Encapsulate(transform.InverseTransformPoint(world.center + Vector3.Scale(world.extents, new Vector3(x, y, z))));
        // Move only the left boundary. Existing right boundary stays exactly where it was.
        float xScale = transform.TransformVector(Vector3.right).magnitude;
        if (xScale > 0.0001f)
        {
            Vector3 minimum = local.min;
            minimum.x -= Mathf.Max(0f, extraLeftPadding) / xScale;
            local.SetMinMax(minimum, local.max);
        }
        volume.center = local.center; volume.size = local.size; volume.isTrigger = true;
    }
    public bool CanGrab(CharacterController body, Vector3 forward, float input, out Path path, out float distance)
    {
        distance = 0f;
        if (!TryGetPath(out path) || body == null || !body.enabled || volume == null || !volume.enabled) return false;
        Vector3 feet = body.transform.TransformPoint(body.center) - Vector3.up * (body.height * 0.5f);
        float raw = Vector3.Dot(feet - path.bottom, path.direction);
        if (raw < -0.4f || raw > path.length + 0.3f) return false;
        // Walking over or landing on a ladder's top while holding W cannot start another upward climb.
        if (input > 0f && raw >= path.length - 0.2f) return false;
        distance = Mathf.Clamp(raw, 0f, path.length);
        // Do not use the oversized box or marker-line distance for sideways reach.
        // Test the player's capsule against the actual ladder physics geometry.
        return IsNearLadderSurface(body);
    }
    private bool IsNearLadderSurface(CharacterController body)
    {
        Vector3 scale = body.transform.lossyScale;
        float radius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfSegment = Mathf.Max(0f, body.height * Mathf.Abs(scale.y) * 0.5f - radius);
        Vector3 center = body.transform.TransformPoint(body.center);
        Vector3 axis = body.transform.up * halfSegment;
        float reach = Mathf.Max(0.001f, radius + Mathf.Max(0f, surfaceGrabPadding));
        int count = Physics.OverlapCapsuleNonAlloc(center - axis, center + axis, reach,
            grabHits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (IsGrabSurface(grabHits[i], body)) return true;
        // A crowded scene must not randomly hide the ladder when the buffer fills.
        if (count == grabHits.Length)
        {
            Collider[] all = Physics.OverlapCapsule(center - axis, center + axis, reach,
                ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in all)
                if (IsGrabSurface(hit, body)) return true;
        }
        return false;
    }
    private bool IsGrabSurface(Collider hit, CharacterController body)
    {
        if (hit == null || hit == volume || hit == body || hit.isTrigger ||
            hit.transform.IsChildOf(body.transform)) return false;
        bool hasExplicitSurface = false;
        if (grabColliders != null)
        {
            foreach (Collider surface in grabColliders)
            {
                if (surface == null) continue;
                hasExplicitSurface = true;
                if (surface == hit) return true;
            }
        }
        return !hasExplicitSurface && IsOwnCollider(hit);
    }
    public bool IsOwnCollider(Collider collider)
    {
        if (collider == null) return false;
        Transform model = Model;
        if (collider.transform == model || collider.transform.IsChildOf(model)) return true;
        if (additionalLadderColliders != null)
            foreach (Collider extra in additionalLadderColliders) if (extra == collider) return true;
        return false;
    }
    public Collider[] GetModelColliders() => Model.GetComponentsInChildren<Collider>(true);
    public Vector3 StoreOffset(Vector3 world) => Model.InverseTransformVector(world);
    public Vector3 RestoreOffset(Vector3 local) => Model.TransformVector(local);
    [ContextMenu("Validate Ladder Setup")]
    private void ValidateSetup()
    {
        if (!TryGetPath(out Path path))
        {
            Debug.LogError("Assign Start Point at the ladder bottom and End Point at its top. End must be above Start.", this);
            return;
        }
        bool foundSurface = false;
        if (grabColliders != null)
            foreach (Collider surface in grabColliders)
                if (surface != null && surface.enabled && !surface.isTrigger) foundSurface = true;
        if (!foundSurface)
            foreach (Collider surface in GetModelColliders())
                if (surface != null && surface != volume && surface.enabled && !surface.isTrigger) foundSurface = true;
        if (!foundSurface)
            Debug.LogWarning("No solid ladder collider found. Add a MeshCollider to the ladder mesh and assign it to Grab Colliders.", this);
        Debug.Log("Ladder endpoints set. Length: " + path.length.ToString("F2") + " m. Cyan line joins your two markers.", this);
    }

    private void OnDrawGizmosSelected()
    {
        if (!TryGetPath(out Path path)) return;
        Gizmos.color = Color.cyan; Gizmos.DrawLine(path.bottom, path.top);
        Gizmos.color = Color.green; Gizmos.DrawWireSphere(path.top, 0.15f);
        Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(path.bottom, 0.15f);
    }
}
