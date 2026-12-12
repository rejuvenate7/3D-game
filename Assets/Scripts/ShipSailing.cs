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

    private void Start()
    {
        points = CollectPoints();
        follow = GetComponent<FollowOceanHeight>();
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
        float dt = Time.deltaTime;
        if (dt <= 0f || points == null || points.Length == 0) return;
        Transform goal = points[target];
        if (goal == null) { Advance(); return; }

        // Steer toward the current waypoint at a limited turn rate.
        Vector3 toGoal = Flat(goal.position - transform.position);
        float wantedHeading = toGoal.sqrMagnitude > 0.01f ? Mathf.Atan2(toGoal.x, toGoal.z) * Mathf.Rad2Deg : heading;
        float turn = Mathf.DeltaAngle(heading, wantedHeading);
        float step = Mathf.Clamp(turn, -turnSpeed * dt, turnSpeed * dt);
        heading += step;

        // Ease off speed in sharp turns, and build up speed gently at the start.
        float sharpness = Mathf.Clamp01(Mathf.Abs(turn) / 90f);
        float wantedSpeed = finished ? 0f : speed * (1f - slowInTurns * sharpness);
        float accel = speed / Mathf.Max(0.01f, accelerationTime);
        currentSpeed = Mathf.MoveTowards(currentSpeed, wantedSpeed, accel * dt);

        Vector3 forward = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
        Vector3 position = transform.position + forward * currentSpeed * dt; // Y is left to FollowOceanHeight.
        transform.position = new Vector3(position.x, transform.position.y, position.z);

        // Lean a little into the turn (roll), like a real ship.
        float wantedLean = leanIntoTurns * Mathf.Clamp(-step / Mathf.Max(0.0001f, turnSpeed * dt), -1f, 1f) * (currentSpeed / Mathf.Max(0.01f, speed));
        lean = Mathf.Lerp(lean, wantedLean, 1f - Mathf.Exp(-2f * dt));
        Quaternion facing = Quaternion.Euler(0f, heading + modelYawOffset, 0f) * Quaternion.Euler(0f, 0f, lean);
        if (follow != null && follow.enabled && follow.rockAngle > 0f) follow.BaseRotation = facing; // Rocking adds on top.
        else transform.rotation = facing;

        if (!finished && toGoal.magnitude <= arriveDistance) Advance();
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
