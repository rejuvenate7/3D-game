using UnityEngine;

// Makes the ocean look endless: draws a huge flat "sea" ring around your real ocean
// that reaches out to the horizon. It is visual only (no collision, never kills you)
// and follows the real ocean's position and height, so it rises and falls with it.
//
// Setup: add this to any object (e.g. a new empty "Ocean Horizon"), drag your Ocean
// into Ocean, and optionally a material into Horizon Material.
[DisallowMultipleComponent]
public class OceanHorizon : MonoBehaviour
{
    [Tooltip("Your real ocean object (the one with WaterHazardSurface). Empty uses WaterEventDirector's Ocean.")]
    public Transform ocean;
    [Tooltip("Material for the distant sea. Tip: a URP Lit material, deep blue, Smoothness ~0.9, so it reflects the sky. Empty creates one.")]
    public Material horizonMaterial;
    public Color fallbackColor = new Color(0.04f, 0.2f, 0.32f, 1f);

    [Header("Size")]
    [Tooltip("How far the distant sea reaches, in metres.")]
    [Min(100f)] public float outerRadius = 15000f;
    [Tooltip("Where the ring starts, as a fraction of the real ocean's half-size. Below 1 so it tucks under the ocean's edge with no gap.")]
    [Range(0.5f, 1f)] public float innerOverlap = 0.85f;
    [Tooltip("How far below the real ocean surface the ring sits, so the real water always draws on top near its edge.")]
    [Min(0f)] public float heightOffset = 0.15f;
    [Range(16, 256)] public int segments = 96;

    [Header("Reach the horizon from any height")]
    [Tooltip("Grow the ring as the camera goes higher, so it always reaches the sky's horizon (no grey gap).")]
    public bool growWithHeight = true;
    [Tooltip("Planet radius used by the sky, in km. Match Visual Environment > Planet Radius (default Earth = 6378).")]
    [Min(1f)] public float planetRadiusKm = 6378f;
    [Tooltip("How far past the horizon the ring reaches. Higher = no ground peeking out at the horizon from any height.")]
    [Range(1f, 4f)] public float horizonMargin = 2.5f;
    [Tooltip("Also raise the camera's Far clipping plane so the whole ring is drawn.")]
    public bool adjustCameraFarClip = true;

    private Transform ring;
    private Material createdMaterial;
    private Mesh mesh;
    private float builtInner = -1f, builtOuter = -1f;
    private float currentOuter;

    private void Start()
    {
        if (ocean == null && WaterEventDirector.Active != null && WaterEventDirector.Active.ocean != null)
            ocean = WaterEventDirector.Active.ocean.transform;
        if (ocean == null) { Debug.LogWarning("OceanHorizon: assign your Ocean.", this); enabled = false; return; }

        GameObject go = new GameObject("Ocean Horizon Ring");
        go.transform.SetParent(transform, false);
        ring = go.transform;
        go.AddComponent<MeshFilter>();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = horizonMaterial != null ? horizonMaterial : CreateFallbackMaterial();
        Rebuild();
        LateUpdate();
    }

    private Material CreateFallbackMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;
        createdMaterial = new Material(shader) { name = "Ocean Horizon (generated)" };
        if (createdMaterial.HasProperty("_BaseColor")) createdMaterial.SetColor("_BaseColor", fallbackColor);
        if (createdMaterial.HasProperty("_Smoothness")) createdMaterial.SetFloat("_Smoothness", 0.9f);
        if (createdMaterial.HasProperty("_Metallic")) createdMaterial.SetFloat("_Metallic", 0f);
        return createdMaterial;
    }

    // Half-size of the real ocean on the ground plane, from its mesh and scale.
    private float OceanHalfSize()
    {
        MeshFilter filter = ocean.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return 50f;
        Vector3 size = filter.sharedMesh.bounds.size;
        float x = ocean.TransformVector(Vector3.right * size.x).magnitude;
        float z = ocean.TransformVector(Vector3.forward * size.z).magnitude;
        return Mathf.Max(1f, Mathf.Min(x, z) * 0.5f);
    }

    private void Rebuild()
    {
        float inner = OceanHalfSize() * innerOverlap;
        float outer = Mathf.Max(inner + 10f, currentOuter > 0f ? currentOuter : outerRadius);
        if (Mathf.Approximately(inner, builtInner) && Mathf.Approximately(outer, builtOuter) && mesh != null) return;
        builtInner = inner; builtOuter = outer;
        if (mesh == null) { mesh = new Mesh { name = "Ocean Horizon Ring" }; mesh.hideFlags = HideFlags.DontSave; }
        mesh.Clear();
        int n = Mathf.Max(16, segments);
        var vertices = new Vector3[n * 2];
        var normals = new Vector3[n * 2];
        var uvs = new Vector2[n * 2];
        var triangles = new int[n * 6];
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            vertices[i * 2] = dir * inner;
            vertices[i * 2 + 1] = dir * outer;
            normals[i * 2] = normals[i * 2 + 1] = Vector3.up;
            uvs[i * 2] = new Vector2(dir.x * inner, dir.z * inner) * 0.01f;
            uvs[i * 2 + 1] = new Vector2(dir.x * outer, dir.z * outer) * 0.01f;
            int next = (i + 1) % n;
            int t = i * 6;
            // Wound so the top face is visible from above.
            triangles[t] = i * 2; triangles[t + 1] = next * 2; triangles[t + 2] = i * 2 + 1;
            triangles[t + 3] = next * 2; triangles[t + 4] = next * 2 + 1; triangles[t + 5] = i * 2 + 1;
        }
        mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uvs; mesh.triangles = triangles;
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(outer * 2f, 1f, outer * 2f));
        ring.GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private void LateUpdate()
    {
        if (ring == null || ocean == null) return;
        // Follow the real ocean, including its rising/falling height and any camera-follow movement.
        ring.position = new Vector3(ocean.position.x, ocean.position.y - heightOffset, ocean.position.z);
        ring.rotation = Quaternion.Euler(0f, ocean.eulerAngles.y, 0f);

        Camera cam = Camera.main;
        float wanted = outerRadius;
        if (growWithHeight && cam != null)
        {
            // On a round planet the horizon is about sqrt(2 * height * radius) away. A flat ring
            // must reach roughly sqrt(height * radius / 2) to cover everything below that horizon.
            float height = Mathf.Max(1f, cam.transform.position.y - ring.position.y);
            // Reach all the way to the true horizon distance, plus a margin.
            float needed = Mathf.Sqrt(2f * height * planetRadiusKm * 1000f) * horizonMargin;
            wanted = Mathf.Max(outerRadius, needed);
        }
        // Only rebuild when the size changes noticeably (cheap, avoids rebuilding every frame).
        if (currentOuter <= 0f || wanted > currentOuter * 1.1f || wanted < currentOuter * 0.8f) currentOuter = wanted;
        Rebuild();
        if (adjustCameraFarClip && cam != null && cam.farClipPlane < currentOuter * 1.1f)
            cam.farClipPlane = currentOuter * 1.1f;
    }

    private void OnDestroy()
    {
        if (createdMaterial != null) Destroy(createdMaterial);
        if (mesh != null) Destroy(mesh);
    }
}
