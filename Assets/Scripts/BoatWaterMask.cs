using UnityEngine;

// Turns this object's mesh into an invisible "no water here" volume. The ShoreLine ocean is not
// drawn where this volume is visible, so water never shows inside a boat or across its deck.
//
// Setup:
//  1. Right-click the boat > 3D Object > Cube (so the cube is a child of the boat).
//  2. Add this component to the cube. It turns invisible and its collider is removed.
//  3. Move/scale the cube to fill the inside of the hull, with its top just above the deck.
//     The cyan outline shows it in the Scene view. Duplicate it for extra shapes (e.g. a pointed bow).
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class BoatWaterMask : MonoBehaviour
{
    [Tooltip("Filled in automatically. Keeps the mask shader included in builds.")]
    public Shader maskShader;

    public enum MaskMode { InsideOnly, WholeMesh }
    [Tooltip("Inside Only: water is hidden only inside the boat, so the ocean and its foam still meet the outside " +
             "of the hull. Whole Mesh: water is hidden wherever the mesh is, including the hull's outside.")]
    public MaskMode mode = MaskMode.InsideOnly;
    [Tooltip("Inside Only: how far above the ocean surface the invisible lid sits (metres). Keep it a little above " +
             "your wave height, but below the boat's rim. Raise it if wave tips show inside; lower it if the water " +
             "looks cut off along the outside of the hull.")]
    public float lidAboveWater = 0.25f;
    [Tooltip("The ocean to follow. Empty finds it from WaterEventDirector.")]
    public Transform ocean;
    [Tooltip("How far (metres) the mask is drawn toward the camera, so it always wins against the boat surface it " +
             "copies (fixes flicker and water showing on the floor). Raise slightly if water still shows; 0.03-0.1 is typical.")]
    [Range(0f, 0.5f)] public float pushTowardCamera = 0.05f;
    [Tooltip("DEBUG: draw the mask in magenta (in Play mode too) to see exactly where it works. Turn off when done.")]
    public bool showMask = false;

    private Material material;

    private void Reset()
    {
        FindShader();
#if UNITY_EDITOR
        // Remove the cube's collider: the mask must not block the player, ships or depth checks.
        Collider collider = GetComponent<Collider>();
        if (collider != null)
            UnityEditor.EditorApplication.delayCall += () => { if (collider != null) DestroyImmediate(collider); };
#endif
        Apply();
    }

    private void OnValidate() { FindShader(); if (material != null) ApplySettings(); }
    private void ApplySettings()
    {
        material.SetFloat("_ColorMask", showMask ? 15f : 0f);
        material.SetFloat("_PushToCamera", pushTowardCamera);
        material.SetFloat("_Flatten", mode == MaskMode.InsideOnly ? 1f : 0f);
        UpdateLid();
        material.SetColor("_DebugColor", new Color(1f, 0f, 1f, 0.5f));
    }
    private void OnEnable() { FindShader(); Apply(); }

    private void Awake()
    {
        // Safety in case a collider was left on: a mask never collides.
        if (Application.isPlaying)
            foreach (Collider c in GetComponents<Collider>()) c.enabled = false;
    }

    private void FindShader()
    {
        if (maskShader == null) maskShader = Shader.Find("Hidden/ParkourIslands/BoatWaterMask");
    }

    private void Apply()
    {
        if (maskShader == null)
        {
            Debug.LogWarning("BoatWaterMask: add BoatWaterMask.shader to the project.", this);
            return;
        }
        if (material == null || material.shader != maskShader)
            material = new Material(maskShader) { name = "Boat Water Mask (generated)", hideFlags = HideFlags.DontSave };
        ApplySettings();
        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
        // Every material slot becomes the mask (duplicated models often have several, one per mesh part).
        MeshFilter filter = GetComponent<MeshFilter>();
        int slots = Mathf.Max(1, meshRenderer.sharedMaterials.Length, filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : 1);
        var materials = new Material[slots];
        for (int i = 0; i < slots; i++) materials[i] = material;
        meshRenderer.sharedMaterials = materials;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    // The lid starts just above the ocean surface, then stays fixed to the BOAT: it bobs, rises and falls
    // exactly with the hull, so the mask and the boat can never drift apart.
    private bool lidCaptured;
    private float lidOffsetFromBoat, capturedLidAboveWater;

    private float WaterY()
    {
        if (ocean == null)
        {
            WaterEventDirector director = WaterEventDirector.Active != null ? WaterEventDirector.Active : FindFirstObjectByType<WaterEventDirector>();
            if (director != null && director.ocean != null) ocean = director.ocean.transform;
        }
        return ocean != null ? ocean.position.y : GetComponent<MeshRenderer>().bounds.min.y;
    }

    private void Start()
    {
        // Runs before the boat starts bobbing, so this is the boat's resting height on the water.
        if (Application.isPlaying) CaptureLid();
    }

    private void CaptureLid()
    {
        lidOffsetFromBoat = WaterY() + lidAboveWater - transform.position.y;
        capturedLidAboveWater = lidAboveWater;
        lidCaptured = true;
    }

    private void UpdateLid()
    {
        if (material == null) return;
        if (!Application.isPlaying) { material.SetFloat("_LidY", WaterY() + lidAboveWater); return; }
        if (!lidCaptured) CaptureLid();
        // Changing the slider while playing moves the lid by the same amount.
        if (!Mathf.Approximately(capturedLidAboveWater, lidAboveWater))
        {
            lidOffsetFromBoat += lidAboveWater - capturedLidAboveWater;
            capturedLidAboveWater = lidAboveWater;
        }
        material.SetFloat("_LidY", transform.position.y + lidOffsetFromBoat);
    }
    private void LateUpdate() { if (mode == MaskMode.InsideOnly) UpdateLid(); }

    private void OnDestroy()
    {
        if (material == null) return;
        if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
    }

    // The mask is invisible, so always outline it in the Scene view.
    private void OnDrawGizmos()
    {
        MeshFilter filter = GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return;
        Gizmos.color = new Color(0f, 1f, 1f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireMesh(filter.sharedMesh);
        Gizmos.color = new Color(0f, 1f, 1f, 0.08f);
        Gizmos.DrawMesh(filter.sharedMesh);
        Gizmos.matrix = Matrix4x4.identity;
    }
}
