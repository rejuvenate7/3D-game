using System.Collections.Generic;
using UnityEngine;

// Makes a background ship sail along a route you lay out, turning smoothly and easing around corners.
// Works together with FollowOceanHeight: this moves the ship across the water (X/Z) and turns it;
// FollowOceanHeight keeps it at the right height on the rising/falling ocean.
//
// Setup:
//  1. Create an empty object (e.g. "Ship Route 1") and add empty children where the ship should sail.
//     Their order in the Hierarchy is the route order. Only their X/Z matter.
//  2. Add this component to the ship and drag the route object into Route (or the points into Waypoints).
//  3. Select the ship to see the route as a cyan line in the Scene view.
[DefaultExecutionOrder(-50)] // Move the ship before the player moves, so the player rides it smoothly.
[DisallowMultipleComponent]
public class ShipSailing : MonoBehaviour
{
    public enum RouteMode { Loop, PingPong, Once }

    [Header("Route")]
    [Tooltip("An object whose children are the waypoints, in order. Used if Waypoints is empty.")]
    public Transform route;
    [Tooltip("Optional: the waypoints directly, in order.")]
    public Transform[] waypoints;
    [Tooltip("Loop: back to the first point and around again. PingPong: sail back the way it came. Once: stop at the end.")]
    public RouteMode mode = RouteMode.Loop;
    [Tooltip("Start at the waypoint nearest to where the ship is placed (otherwise the first one).")]
    public bool startAtNearestWaypoint = true;

    [Header("Movement")]
    [Tooltip("Cruising speed in metres per second.")]
    [Min(0f)] public float speed = 4f;
    [Tooltip("How fast the ship can turn, in degrees per second. Lower = wider, more ship-like turns.")]
    [Min(1f)] public float turnSpeed = 12f;
    [Tooltip("Head to the next waypoint once within this distance, in metres.")]
    [Min(0.5f)] public float arriveDistance = 8f;
    [Tooltip("Slow down while turning sharply (0 = never slow down, 1 = can nearly stop).")]
    [Range(0f, 1f)] public float slowInTurns = 0.5f;
    [Tooltip("Seconds to build up to full speed when the game starts.")]
    [Min(0f)] public float accelerationTime = 3f;

    [Header("Stay in the water")]
    [Tooltip("Check the sea floor and avoid shallow water / dry land when the ocean is low.")]
    public bool avoidShallowWater = true;
    [Tooltip("Minimum water depth the ship needs under it, in metres.")]
    [Min(0f)] public float minimumDepth = 2f;
    [Tooltip("How far ahead the ship checks for shallow water, in metres.")]
    [Min(2f)] public float lookAhead = 18f;
    [Tooltip("Which layers count as sea floor / land. Default: everything.")]
    public LayerMask groundLayers = ~0;

    [Header("Keep away from other ships")]
    [Tooltip("Slow down, steer aside and never overlap other sailing ships.")]
    public bool avoidOtherShips = true;
    [Tooltip("This ship's size for spacing, in metres (radius). 0 = worked out from the model automatically.")]
    [Min(0f)] public float shipRadius = 0f;
    [Tooltip("Extra empty water kept between ships, in metres.")]
    [Min(0f)] public float safetyGap = 2f;
    [Tooltip("Start slowing and steering aside when another ship is this many metres ahead (beyond touching).")]
    [Min(1f)] public float avoidDistance = 12f;

    [Header("Player")]
    [Tooltip("Carry the player along when they stand on this ship (they move and turn with it).")]
    public bool carryPlayer = true;
    [Tooltip("Also turn the player's view as the ship turns.")]
    public bool rotatePlayerWithShip = true;
    [Tooltip("Keep the ship's speed when you jump or step off it (like jumping on a moving train).")]
    public bool preserveMomentum = true;
    [Tooltip("While standing on this ship the player can't drown in the ocean (wave walls still kill).")]
    public bool protectFromOcean = true;

    [Tooltip("Still protected while jumping on the deck, as long as the ship is directly below within this height (m). " +
             "Jump off the side and the protection ends at once.")]
    [Min(0.1f)] public float protectedJumpHeight = 3f;

    // True only while the player is on (or jumping straight above) a ship with Protect From Ocean on.
    // Checked every frame; no timer, so leaving the ship makes the ocean deadly immediately.
    private static int aboardFrame = -10;
    public static bool PlayerAboard => Time.frameCount - aboardFrame <= 0;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetAboard() { aboardFrame = -10; }

    [Header("Look")]
    [Tooltip("Degrees the ship leans into turns. 0 = no lean.")]
    [Range(0f, 15f)] public float leanIntoTurns = 3f;
    [Tooltip("Rotation offset if your ship model's front isn't its blue (forward) axis. E.g. 90 or -90.")]
    public float modelYawOffset = 0f;

    private Transform[] points;
    private int target, direction = 1;
    private float heading, currentSpeed, lean;
    private FollowOceanHeight follow;
    private bool finished;
    private PlayerMovement player;
    private CharacterController playerController;
    private bool wasRiding;
    private Vector3 shipVelocity; // Horizontal speed of the ship, measured each frame.
    private readonly RaycastHit[] depthHits = new RaycastHit[16];
    private static readonly float[] AvoidAngles = { 20f, -20f, 40f, -40f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f, 180f };
    private bool blocked;

    // Every sailing ship, so they can keep clear of each other.
    private static readonly List<ShipSailing> ships = new List<ShipSailing>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearShips() { ships.Clear(); }
    private void OnEnable() { if (!ships.Contains(this)) ships.Add(this); }
    private void OnDisable() { ships.Remove(this); }
    private float radius = 3f;

    private void Start()
    {
        radius = shipRadius > 0f ? shipRadius : AutoRadius();
        points = CollectPoints();
        follow = GetComponent<FollowOceanHeight>();
        player = FindFirstObjectByType<PlayerMovement>();
        if (player != null) playerController = player.GetComponent<CharacterController>();
        heading = transform.eulerAngles.y - modelYawOffset;
        if (points.Length == 0) { Debug.LogWarning("ShipSailing: assign a Route (with child points) or Waypoints.", this); enabled = false; return; }
        target = startAtNearestWaypoint ? NearestPoint() : 0;
    }

    private Transform[] CollectPoints()
    {
        if (waypoints != null && waypoints.Length > 0) return waypoints;
        if (route == null) return new Transform[0];
        var list = new Transform[route.childCount];
        for (int i = 0; i < route.childCount; i++) list[i] = route.GetChild(i);
        return list;
    }

    private int NearestPoint()
    {
        int best = 0; float bestDistance = float.MaxValue;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i] == null) continue;
            float d = Flat(points[i].position - transform.position).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    private void Update()
    {
        // Ocean protection is checked every frame, even while paused or stopped, before anything else.
        if (protectFromOcean && (PlayerStandingOnThis() || ShipBelowPlayer(protectedJumpHeight))) aboardFrame = Time.frameCount;
        float dt = Time.deltaTime;
        if (dt <= 0f || points == null || points.Length == 0) return;
        Transform goal = points[target];
        if (goal == null) { Advance(); return; }

        // Remember where the player is on the deck before the ship moves.
        bool standing = PlayerStandingOnThis();
        bool riding = carryPlayer && standing;
        // Momentum: leaving the deck adds the ship's speed; landing back on it removes it again.
        if (carryPlayer && preserveMomentum && player != null)
        {
            if (wasRiding && !standing) player.AddExternalVelocity(shipVelocity);
            else if (!wasRiding && standing) player.RemoveExternalVelocity(shipVelocity);
        }
        wasRiding = standing && carryPlayer;
        Vector3 positionBeforeMove = transform.position;
        Vector3 playerLocal = Vector3.zero;
        float headingBefore = heading;
        if (riding) playerLocal = transform.InverseTransformPoint(player.transform.position);

        // Steer toward the current waypoint at a limited turn rate.
        // If the water dropped and this waypoint is now on land/too shallow, skip to a usable one.
        if (avoidShallowWater && !IsDeepEnough(goal.position))
        {
            if (!SkipToUsableWaypoint()) { blocked = true; }
            goal = points[target];
        }
        Vector3 toGoal = Flat(goal.position - transform.position);
        float wantedHeading = toGoal.sqrMagnitude > 0.01f ? Mathf.Atan2(toGoal.x, toGoal.z) * Mathf.Rad2Deg : heading;
        // Steer around shallow water ahead: pick the direction closest to the goal that is deep enough.
        if (avoidShallowWater)
        {
            blocked = !FindDeepHeading(wantedHeading, out float safeHeading) || (blocked && !IsDeepEnough(goal.position));
            if (!blocked) wantedHeading = safeHeading;
        }
        // Other ships ahead: steer to starboard (right, like real boats) and slow down, so ships
        // queue up or pass instead of sailing into each other. Both turning right also clears head-on meetings.
        float shipSlow = 1f;
        if (avoidOtherShips) AvoidShips(ref wantedHeading, out shipSlow);
        float turn = Mathf.DeltaAngle(heading, wantedHeading);
        float step = Mathf.Clamp(turn, -turnSpeed * dt, turnSpeed * dt);
        heading += step;

        // Ease off speed in sharp turns, and build up speed gently at the start.
        float sharpness = Mathf.Clamp01(Mathf.Abs(turn) / 90f);
        float wantedSpeed = finished || blocked ? 0f : speed * (1f - slowInTurns * sharpness) * shipSlow;
        float accel = speed / Mathf.Max(0.01f, accelerationTime);
        currentSpeed = Mathf.MoveTowards(currentSpeed, wantedSpeed, accel * dt);

        Vector3 forward = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
        Vector3 position = transform.position + forward * currentSpeed * dt; // Y is left to FollowOceanHeight.
        if (avoidOtherShips) position += SeparationPush();               // Never overlap another ship.
        transform.position = new Vector3(position.x, transform.position.y, position.z);

        // Lean a little into the turn (roll), like a real ship.
        float wantedLean = leanIntoTurns * Mathf.Clamp(-step / Mathf.Max(0.0001f, turnSpeed * dt), -1f, 1f) * (currentSpeed / Mathf.Max(0.01f, speed));
        lean = Mathf.Lerp(lean, wantedLean, 1f - Mathf.Exp(-2f * dt));
        Quaternion facing = Quaternion.Euler(0f, heading + modelYawOffset, 0f) * Quaternion.Euler(0f, 0f, lean);
        if (follow != null && follow.enabled && follow.rockAngle > 0f) follow.BaseRotation = facing; // Rocking adds on top.
        else transform.rotation = facing;

        // Move the player with the ship: same spot on the deck, turned by the same amount.
        // (Height changes are handled by FollowOceanHeight's own Carry Player.)
        if (riding)
        {
            Vector3 newPosition = transform.TransformPoint(playerLocal);
            Vector3 delta = newPosition - player.transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude > 0f) playerController.Move(delta);
            float turned = Mathf.DeltaAngle(headingBefore, heading);
            if (rotatePlayerWithShip && Mathf.Abs(turned) > 0.0001f) player.transform.Rotate(0f, turned, 0f, Space.World);
        }

        // Measure the ship's horizontal speed this frame (used for momentum when the player leaves the deck).
        Vector3 moved = transform.position - positionBeforeMove; moved.y = 0f;
        shipVelocity = moved / dt;

        if (!finished && toGoal.magnitude <= arriveDistance) Advance();
    }

    // ---------- Other ships ----------
    private float AutoRadius()
    {
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r.GetComponent<BoatWaterMask>() != null) continue;
            if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
        }
        // Half of the longer side: a circle that covers the hull's length.
        return any ? Mathf.Max(1f, Mathf.Max(bounds.extents.x, bounds.extents.z)) : 3f;
    }

    private void AvoidShips(ref float wantedHeading, out float slow)
    {
        slow = 1f;
        Vector3 forward = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
        Vector3 right = new Vector3(forward.z, 0f, -forward.x);
        float steer = 0f;
        foreach (ShipSailing other in ships)
        {
            if (other == null || other == this || !other.isActiveAndEnabled) continue;
            Vector3 offset = Flat(other.transform.position - transform.position);
            float distance = offset.magnitude;
            float touching = radius + other.radius + safetyGap;
            float range = touching + avoidDistance;
            if (distance > range || distance < 0.001f) continue;
            float ahead = Vector3.Dot(offset / distance, forward);
            if (ahead <= 0.1f) continue; // Behind or beside us: the other ship deals with it.
            float closeness = 1f - Mathf.Clamp01((distance - touching) / Mathf.Max(0.01f, avoidDistance));
            // Slow down the closer and more directly ahead it is (stop if nearly touching dead ahead).
            slow = Mathf.Min(slow, 1f - closeness * ahead);
            // Steer away from it: if it is clearly on our right, turn left; otherwise turn right (starboard rule,
            // so two ships meeting head-on both turn right and pass each other).
            float side = Vector3.Dot(offset / distance, right);
            steer += closeness * ahead * (side > 0.25f ? -1f : 1f);
        }
        slow = Mathf.Clamp01(slow);
        // Positive steer = turn right. Up to 70 degrees off the route while avoiding.
        wantedHeading += Mathf.Clamp(steer, -1f, 1f) * 70f;
    }

    // Pushes this ship out of any ship it overlaps (each moves half, or all of it if the other can't move).
    private Vector3 SeparationPush()
    {
        Vector3 push = Vector3.zero;
        foreach (ShipSailing other in ships)
        {
            if (other == null || other == this || !other.isActiveAndEnabled) continue;
            Vector3 offset = Flat(transform.position - other.transform.position);
            float distance = offset.magnitude;
            float minimum = radius + other.radius + safetyGap * 0.5f;
            if (distance >= minimum) continue;
            // Exactly on top of each other: pick a direction from this ship's position, so the two ships go different ways.
            Vector3 away = distance > 0.001f ? offset / distance
                         : Quaternion.Euler(0f, Mathf.Repeat(transform.position.x * 37f + transform.position.z * 11f, 360f), 0f) * Vector3.forward;
            float share = other.blocked && !blocked ? 1f : 0.5f;
            push += away * (minimum - distance) * share;
        }
        // Don't push onto land or into shallows.
        if (push.sqrMagnitude > 0f && avoidShallowWater && !IsDeepEnough(transform.position + push)) return Vector3.zero;
        return push;
    }

    // ---------- Water depth ----------
    private float WaterLevel()
    {
        if (follow != null && follow.ocean != null) return follow.ocean.position.y;
        if (WaterEventDirector.Active != null && WaterEventDirector.Active.ocean != null)
            return WaterEventDirector.Active.ocean.transform.position.y;
        return transform.position.y;
    }

    // Depth of water at a point (water surface minus the sea floor). Open ocean with no floor = very deep.
    private float DepthAt(Vector3 point)
    {
        float water = WaterLevel();
        Vector3 origin = new Vector3(point.x, water + 60f, point.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, depthHits, 600f, groundLayers, QueryTriggerInteraction.Ignore);
        float highest = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            Collider c = depthHits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;                 // Ignore this ship.
            if (player != null && c.transform.IsChildOf(player.transform)) continue;      // Ignore the player.
            if (c.GetComponentInParent<WaterHazardSurface>() != null) continue;           // Ignore the water itself.
            highest = Mathf.Max(highest, depthHits[i].point.y);
        }
        return float.IsNegativeInfinity(highest) ? float.PositiveInfinity : water - highest;
    }

    private bool IsDeepEnough(Vector3 point) => DepthAt(point) >= minimumDepth;

    // Checks the path a little ahead (half and full look-ahead) in a given direction.
    private bool PathIsDeep(float headingDegrees)
    {
        Vector3 dir = Quaternion.Euler(0f, headingDegrees, 0f) * Vector3.forward;
        return IsDeepEnough(transform.position + dir * (lookAhead * 0.5f)) && IsDeepEnough(transform.position + dir * lookAhead);
    }

    private bool FindDeepHeading(float wanted, out float result)
    {
        result = wanted;
        if (PathIsDeep(wanted)) return true;
        foreach (float offset in AvoidAngles)
            if (PathIsDeep(wanted + offset)) { result = wanted + offset; return true; }
        return false; // Shallow in every direction: wait for the water to come back.
    }

    // Moves the target to the next waypoint (in route order) that is still deep enough.
    private bool SkipToUsableWaypoint()
    {
        int start = target;
        for (int i = 0; i < points.Length; i++)
        {
            Advance();
            if (finished) return false;
            if (points[target] != null && IsDeepEnough(points[target].position)) return true;
            if (target == start) break;
        }
        return false;
    }

    // True when this ship is directly below the player within the given distance (e.g. mid-jump on the deck).
    private bool ShipBelowPlayer(float maxDistance)
    {
        if (player == null || playerController == null || !player.isActiveAndEnabled || !playerController.enabled) return false;
        Vector3 feet = player.transform.TransformPoint(playerController.center) +
                       Vector3.down * (playerController.height * 0.5f - playerController.radius);
        if (!Physics.SphereCast(feet + Vector3.up * 0.1f, playerController.radius * 0.9f, Vector3.down, out RaycastHit hit,
                                maxDistance + 0.1f, ~0, QueryTriggerInteraction.Ignore)) return false;
        return hit.collider != null && hit.collider.transform.IsChildOf(transform);
    }

    // True when the ground right under the player's feet belongs to this ship (or its children).
    private bool PlayerStandingOnThis()
    {
        if (player == null || playerController == null || !player.isActiveAndEnabled || !playerController.enabled) return false;
        Vector3 feet = player.transform.TransformPoint(playerController.center) +
                       Vector3.down * (playerController.height * 0.5f - playerController.radius);
        if (!Physics.SphereCast(feet + Vector3.up * 0.1f, playerController.radius * 0.9f, Vector3.down, out RaycastHit hit,
                                playerController.skinWidth + 0.35f, ~0, QueryTriggerInteraction.Ignore)) return false;
        return hit.collider != null && hit.collider.transform.IsChildOf(transform);
    }

    private void Advance()
    {
        if (points.Length <= 1) { finished = mode == RouteMode.Once; return; }
        switch (mode)
        {
            case RouteMode.Loop:
                target = (target + 1) % points.Length;
                break;
            case RouteMode.PingPong:
                if (target + direction >= points.Length || target + direction < 0) direction = -direction;
                target += direction;
                break;
            case RouteMode.Once:
                if (target + 1 < points.Length) target++;
                else finished = true;
                break;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Transform[] pts = Application.isPlaying && points != null ? points : CollectPoints();
        if (pts == null || pts.Length == 0) return;
        Gizmos.color = Color.cyan;
        for (int i = 0; i < pts.Length; i++)
        {
            if (pts[i] == null) continue;
            Gizmos.DrawWireSphere(pts[i].position, arriveDistance);
            int next = i + 1;
            if (next >= pts.Length) { if (mode != RouteMode.Loop) continue; next = 0; }
            if (pts[next] != null) Gizmos.DrawLine(pts[i].position, pts[next].position);
        }
        if (Application.isPlaying && pts[target] != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(transform.position, pts[target].position);
        }
    }
}
