using System.Collections.Generic;
using UnityEngine;

// An invisible "no water here" volume. The ShoreLine ocean shader draws no water or foam inside it,
// so the ocean never shows inside a boat. Works with any renderer settings (no stencil buffer needed).
//
// Setup: add this to a child object of the boat that covers the hull, e.g. your existing hull-copy mask.
//  - With a mesh on the object, the volume is fitted to that mesh's bounds automatically.
//  - Without a mesh, the object's Transform is the volume (a 1x1x1 box scaled by the Transform).
//  - Shape "Ellipse" gives an oval footprint that fits boat hulls better than a box.
//  - Use several volumes for complicated shapes. The cyan outline shows each volume in the Scene view.
[ExecuteAlways]
public class WaterExclusionVolume : MonoBehaviour
{
    public enum Shape { Box = 0, Ellipse = 1 }

    [Tooltip("Ellipse = oval footprint (fits most hulls). Box = rectangular.")]
    public Shape shape = Shape.Ellipse;
    [Tooltip("Fit the volume to this object's mesh. Off = use the Transform as a 1x1x1 box.")]
    public bool fitToMesh = true;
    [Tooltip("Shrink/grow the footprint (1 = exactly the mesh bounds). Lower it if water vanishes just outside the hull.")]
    [Range(0.5f, 1.5f)] public float footprintScale = 1f;
    [Tooltip("Extra height above the top, in metres, so water can never rise over the volume's top.")]
    [Min(0f)] public float extraHeightAbove = 0.5f;

    public const int MaxVolumes = 32; // Must match HAW_MAX_EXCLUSION_VOLUMES in the water shader.
    private static readonly List<WaterExclusionVolume> volumes = new List<WaterExclusionVolume>();
    private static readonly Matrix4x4[] matrices = new Matrix4x4[MaxVolumes];
    private static readonly Vector4[] parameters = new Vector4[MaxVolumes];
    private static int uploadedFrame = -1;
    private static readonly int MatricesId = Shader.PropertyToID("_WaterExclusionWorldToLocal");
    private static readonly int ParamsId = Shader.PropertyToID("_WaterExclusionParams");
    private static readonly int CountId = Shader.PropertyToID("_WaterExclusionCount");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { volumes.Clear(); uploadedFrame = -1; }

    private void OnEnable() { if (!volumes.Contains(this)) volumes.Add(this); Upload(true); }
    private void OnDisable() { volumes.Remove(this); Upload(true); }
    private void OnValidate() { Upload(true); }
    // After boats have moved this frame, send every volume to the water shader once.
    private void LateUpdate() { Upload(false); }

    // Matrix from the unit volume (-0.5..0.5 on each axis) to world space.
    // The volume is always upright in the world (its height runs along world up), whatever way the
    // model's own axes point: imported boat meshes are often rotated 90 degrees internally.
    public Matrix4x4 VolumeToWorld()
    {
        Bounds local = new Bounds(Vector3.zero, Vector3.one);
        MeshFilter filter = fitToMesh ? GetComponent<MeshFilter>() : null;
        if (filter != null && filter.sharedMesh != null) local = filter.sharedMesh.bounds;

        // Boat length direction = the longest side of the bounds, flattened onto the water plane.
        Vector3 ax = transform.TransformVector(Vector3.right * local.size.x);
        Vector3 ay = transform.TransformVector(Vector3.up * local.size.y);
        Vector3 az = transform.TransformVector(Vector3.forward * local.size.z);
        Vector3 forward = Vector3.zero; float best = 0f;
        foreach (Vector3 axis in new[] { ax, ay, az })
        {
            Vector3 flat = new Vector3(axis.x, 0f, axis.z);
            if (flat.sqrMagnitude > best) { best = flat.sqrMagnitude; forward = flat; }
        }
        if (best < 1e-8f) forward = Vector3.forward;
        Quaternion frame = Quaternion.LookRotation(forward.normalized, Vector3.up);
        Quaternion toFrame = Quaternion.Inverse(frame);

        // Bounds of the mesh box's 8 corners, measured in that upright frame.
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = local.center + Vector3.Scale(local.extents,
                new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            Vector3 p = toFrame * transform.TransformPoint(corner);
            min = Vector3.Min(min, p); max = Vector3.Max(max, p);
        }
        Vector3 size = max - min, center = (min + max) * 0.5f;
        size.x *= footprintScale;
        size.z *= footprintScale;
        size.y += extraHeightAbove;          // Extra room on top, in metres.
        center.y += extraHeightAbove * 0.5f;
        return Matrix4x4.TRS(frame * center, frame, size);
    }

    private static void Upload(bool force)
    {
        if (!force && uploadedFrame == Time.frameCount) return;
        uploadedFrame = Time.frameCount;
        int count = 0;
        foreach (WaterExclusionVolume volume in volumes)
        {
            if (volume == null || !volume.isActiveAndEnabled || count >= MaxVolumes) continue;
            matrices[count] = volume.VolumeToWorld().inverse;
            parameters[count] = new Vector4((float)volume.shape, 0f, 0f, 0f);
            count++;
        }
        // Always send the full-size arrays (Unity fixes a global array's size the first time it is set).
        Shader.SetGlobalMatrixArray(MatricesId, matrices);
        Shader.SetGlobalVectorArray(ParamsId, parameters);
        Shader.SetGlobalFloat(CountId, count);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0f, 1f, 1f, 0.9f);
        Gizmos.matrix = VolumeToWorld();
        if (shape == Shape.Box) Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        else
        {
            const int segments = 40;
            for (int ring = 0; ring < 2; ring++)
            {
                float y = ring == 0 ? -0.5f : 0.5f;
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments, b = (i + 1) * Mathf.PI * 2f / segments;
                    Gizmos.DrawLine(new Vector3(Mathf.Cos(a) * 0.5f, y, Mathf.Sin(a) * 0.5f),
                                    new Vector3(Mathf.Cos(b) * 0.5f, y, Mathf.Sin(b) * 0.5f));
                }
            }
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                Vector3 p = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
                Gizmos.DrawLine(p + Vector3.down * 0.5f, p + Vector3.up * 0.5f);
            }
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
