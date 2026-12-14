using UnityEngine;

// CharacterController-friendly box checks; no tag, Rigidbody or physics callback setup is needed.
public static class RunTriggerUtility
{
    public static bool ContainsRoot(BoxCollider box, Transform player)
    {
        if (box == null || !box.enabled || !box.gameObject.activeInHierarchy) return false;
        Vector3 point = box.transform.InverseTransformPoint(player.position) - box.center;
        Vector3 half = box.size * 0.5f;
        return Mathf.Abs(point.x) <= half.x && Mathf.Abs(point.y) <= half.y && Mathf.Abs(point.z) <= half.z;
    }
    public static bool Touches(BoxCollider box, CharacterController body, Vector3 previousCenter)
    {
        if (box == null || !box.enabled || !box.gameObject.activeInHierarchy || body == null || !body.enabled) return false;
        Vector3 scale = body.transform.lossyScale;
        float radius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float axis = Mathf.Max(0f, body.height * Mathf.Abs(scale.y) * 0.5f - radius);
        Vector3 center = body.transform.TransformPoint(body.center);
        int samples = Mathf.Max(1, Mathf.CeilToInt(axis * 2f / Mathf.Max(radius, 0.1f)));
        for (int i = 0; i <= samples; i++)
        {
            Vector3 point = center + body.transform.up * Mathf.Lerp(-axis, axis, i / (float)samples);
            if ((box.ClosestPoint(point) - point).sqrMagnitude <= radius * radius) return true;
        }
        if ((center - previousCenter).sqrMagnitude < 0.000001f) return false;
        // Swept expanded box prevents missing thin checkpoint plates at parkour speed.
        Matrix4x4 inverse = box.transform.worldToLocalMatrix;
        Vector3 a = inverse.MultiplyPoint3x4(previousCenter) - box.center;
        Vector3 b = inverse.MultiplyPoint3x4(center) - box.center;
        Vector3 capsuleExtents = Vector3.one * radius + new Vector3(Mathf.Abs(body.transform.up.x),
            Mathf.Abs(body.transform.up.y), Mathf.Abs(body.transform.up.z)) * axis;
        Vector3 expansion = new Vector3(
            Mathf.Abs(inverse.m00) * capsuleExtents.x + Mathf.Abs(inverse.m01) * capsuleExtents.y + Mathf.Abs(inverse.m02) * capsuleExtents.z,
            Mathf.Abs(inverse.m10) * capsuleExtents.x + Mathf.Abs(inverse.m11) * capsuleExtents.y + Mathf.Abs(inverse.m12) * capsuleExtents.z,
            Mathf.Abs(inverse.m20) * capsuleExtents.x + Mathf.Abs(inverse.m21) * capsuleExtents.y + Mathf.Abs(inverse.m22) * capsuleExtents.z);
        Vector3 half = box.size * 0.5f + expansion;
        float enter = 0f, exit = 1f;
        Vector3 delta = b - a;
        for (int axisIndex = 0; axisIndex < 3; axisIndex++)
        {
            float start = a[axisIndex], direction = delta[axisIndex], extent = half[axisIndex];
            if (Mathf.Abs(direction) < 0.000001f) { if (Mathf.Abs(start) > extent) return false; continue; }
            float first = (-extent - start) / direction, last = (extent - start) / direction;
            if (first > last) { float swap = first; first = last; last = swap; }
            enter = Mathf.Max(enter, first); exit = Mathf.Min(exit, last);
            if (enter > exit) return false;
        }
        return true;
    }
}
