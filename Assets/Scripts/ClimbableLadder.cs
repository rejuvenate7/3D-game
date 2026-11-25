using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class ClimbableLadder : MonoBehaviour
{
    public static readonly List<ClimbableLadder> Active = new List<ClimbableLadder>();
    [Min(0.1f)] public float climbSpeed = 5f;
    [Min(0.1f)] public float acceleration = 30f;
    [Min(0f)] public float jumpAwaySpeed = 6f;
    [Min(0f)] public float jumpUpSpeed = 7f;
    [Tooltip("Automatically find a walkable ledge ahead and smoothly climb onto it while holding W.")]
    public bool detectTopLedge = true;
    [Tooltip("Optional override: use the assigned Top Exit Point instead of relying only on ledge detection.")]
    public bool automaticTopExit = false;
    [Tooltip("Optional PLAYER ROOT destination, used only when Automatic Top Exit is enabled.")]
    public Transform topExitPoint;
    [Min(0.01f)] public float topClearance = 0.12f;
    [Min(0.1f)] public float topExitSpeed = 5f;
    private BoxCollider volume;
    public Vector3 Outward
    {
        get
        {
            Vector3 direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { Active.Clear(); }
    private void Awake() { volume = GetComponent<BoxCollider>(); volume.isTrigger = true; }
    private void OnEnable()
    {
        volume = GetComponent<BoxCollider>();
        volume.isTrigger = true;
        if (!Active.Contains(this)) Active.Add(this);
    }
    private void OnDisable() { Active.Remove(this); }
    private void OnValidate()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null) box.isTrigger = true;
    }
    public bool Touches(CharacterController body)
    {
        if (volume == null || !volume.enabled || body == null || !body.enabled) return false;
        Vector3 scale = body.transform.lossyScale;
        float radius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfAxis = Mathf.Max(0f, body.height * Mathf.Abs(scale.y) * 0.5f - radius);
        Vector3 center = body.transform.TransformPoint(body.center);
        for (int i = -1; i <= 1; i++)
        {
            Vector3 point = center + body.transform.up * (i * halfAxis);
            if ((volume.ClosestPoint(point) - point).sqrMagnitude <= (radius + 0.03f) * (radius + 0.03f)) return true;
        }
        return false;
    }
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(transform.position, Outward * 1.5f);
        if (topExitPoint != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(topExitPoint.position, 0.2f);
        }
    }
}
