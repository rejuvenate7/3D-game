using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Captures obstacle entry/exit intervals at spawn. Holes recover a finite
// distance beyond each obstacle. CPU contact and HLSL share the same recovery math.
// Scene geometry is sampled at spawn, not every frame. No layer setup required.
// The sampling can be spread over several frames (BeginInitialize + Step) so a
// wave spawn never freezes the game.
[DisallowMultipleComponent]
public sealed class WaveCoverMask : MonoBehaviour
{
    private static readonly int EnabledId = Shader.PropertyToID("_WaveCoverEnabled");
    private static readonly int TextureId = Shader.PropertyToID("_WaveCoverDepth");
    private static readonly int OriginId = Shader.PropertyToID("_WaveCoverOrigin");
    private static readonly int UId = Shader.PropertyToID("_WaveCoverU");
    private static readonly int VId = Shader.PropertyToID("_WaveCoverV");
    private static readonly int DirectionId = Shader.PropertyToID("_WaveCoverDirection");
    private static readonly int RecoveryId = Shader.PropertyToID("_WaveCoverRecovery");
    private const int IntervalSlots = 8;
    private readonly List<Vector2> intervals = new List<Vector2>(32);
    private bool warnedIntervalLimit;
    private float recoveryDistance, recoverySoftness;
    private const float EmptyDepth = 1e20f;
    private const float HitBias = 0.02f;
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly Dictionary<Collider, bool> blockerCache = new Dictionary<Collider, bool>();
    private Texture2D depthTexture;
    private Vector2[] depths;
    private Vector3 origin, u, v, direction;
    private int columns, rows;
    private Renderer targetRenderer;
    private MaterialPropertyBlock properties;
    // Progressive build state.
    private Vector3 buildRight, buildVertical;
    private float buildBackstep, buildRayLength;
    private int nextRow;
    private bool building;
    private readonly Stopwatch stopwatch = new Stopwatch();
    public bool Ready { get; private set; }
    public bool Building => building;
    public Vector2 CellSize { get; private set; }

    // Old all-at-once API, kept for compatibility. This does the whole build in one frame.
    public bool Initialize(WaterHazardSurface surface, float travelDistance, float cellSize,
        int maximumCells, float minimumVerticalOffset, float maximumVerticalOffset,
        float refillDistance = 4f, float refillSoftness = 1f)
    {
        if (!BeginInitialize(surface, travelDistance, cellSize, maximumCells, minimumVerticalOffset,
                maximumVerticalOffset, refillDistance, refillSoftness)) return false;
        return Step(float.PositiveInfinity);
    }

    // Validates and prepares the build. Cheap: no raycasts happen here.
    public bool BeginInitialize(WaterHazardSurface surface, float travelDistance, float cellSize,
        int maximumCells, float minimumVerticalOffset, float maximumVerticalOffset,
        float refillDistance = 4f, float refillSoftness = 1f)
    {
        Release();
        recoveryDistance = Mathf.Max(0f, refillDistance);
        recoverySoftness = Mathf.Clamp(refillSoftness, 0f, recoveryDistance);
        warnedIntervalLimit = false;
        targetRenderer = GetComponent<Renderer>();
        MeshFilter filter = GetComponent<MeshFilter>();
        if (surface == null || targetRenderer == null || filter == null || filter.sharedMesh == null)
            return Fail("Wave cover needs a water mesh, renderer and WaterHazardSurface on the same object.");
        if (!SystemInfo.SupportsTextureFormat(TextureFormat.RGFloat))
            return Fail("This device does not support the RGFloat texture required by wave cover.");
        Material material = targetRenderer.sharedMaterial;
        if (material == null || !material.HasProperty(EnabledId) || !material.HasProperty(RecoveryId))
            return Fail("Wave cover needs the updated refill-capable HardArtcore/ShoreLine Water Wall shader on the wave material.");

        Bounds bounds = filter.sharedMesh.bounds;
        Vector3 right = transform.right.normalized;
        Vector3 vertical = transform.forward.normalized;
        direction = transform.up.normalized;
        // SpawnWave authors upright waves. Include the entire configured ocean-height
        // range so a vertically following wave still samples fixed world geometry.
        float amplitude = surface.MaximumWaveDisplacement;
        float low = Mathf.Min(0f, minimumVerticalOffset);
        float high = Mathf.Max(0f, maximumVerticalOffset);
        float width = transform.TransformVector(Vector3.right * bounds.size.x).magnitude + 2f * amplitude;
        float height = transform.TransformVector(Vector3.forward * bounds.size.z).magnitude + high - low + 2f * amplitude;
        if (width <= 0.01f || height <= 0.01f) return Fail("Wave mesh dimensions must be positive.");
        origin = transform.TransformPoint(new Vector3(bounds.min.x, bounds.center.y, bounds.min.z))
                 - right * amplitude + vertical * (low - amplitude);
        u = right / width;
        v = vertical / height;
        cellSize = Mathf.Max(0.05f, cellSize);
        int cap = Mathf.Clamp(maximumCells, 1024, 1048576);
        float spacing = Mathf.Max(cellSize, Mathf.Sqrt(width * height / cap));
        int maxDimension = Mathf.Min(4096, SystemInfo.maxTextureSize);
        int maxRows = maxDimension / IntervalSlots;
        // Increase spacing until both texture and sample-budget limits are satisfied.
        do
        {
            columns = Mathf.Clamp(Mathf.CeilToInt(width / spacing), 2, maxDimension);
            rows = Mathf.Clamp(Mathf.CeilToInt(height / spacing), 2, maxRows);
            if ((long)columns * rows <= cap) break;
            spacing *= 1.05f;
        } while (true);
        CellSize = new Vector2(width / columns, height / rows);
        if (CellSize.x > cellSize * 1.5f || CellSize.y > cellSize * 1.5f)
            Debug.LogWarning("Wave cover uses cells of " + CellSize + " metres to respect Maximum Cover Cells. " +
                "Smaller cover may be missed; reduce wave size or increase the budget.", this);
        depths = new Vector2[columns * rows * IntervalSlots]; // Rows are filled with "empty" as they are sampled.
        buildBackstep = amplitude + surface.wallThickness + 1f;
        buildRayLength = Mathf.Max(0f, travelDistance) + buildBackstep + amplitude + 1f;
        buildRight = right;
        buildVertical = vertical;
        nextRow = 0;
        building = true;
        Physics.SyncTransforms();
        return true;
    }

    // Samples rows until the time budget (milliseconds) is used up.
    // Returns true once the mask is finished and applied to the wave.
    public bool Step(float budgetMilliseconds)
    {
        if (Ready) return true;
        if (!building) return false;
        stopwatch.Restart();
        // Closed meshes normally work from either approach. Also detect single-sided
        // scenery consistently, regardless of which way a wave approaches its faces.
        bool oldBackfaces = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        try
        {
            while (nextRow < rows)
            {
                int y = nextRow++;
                for (int slot = 0; slot < IntervalSlots; slot++)
                {
                    int start = (slot * rows + y) * columns;
                    for (int x = 0; x < columns; x++) depths[start + x] = new Vector2(EmptyDepth, EmptyDepth);
                }
                for (int x = 0; x < columns; x++)
                {
                    Vector3 point = origin + buildRight * ((x + 0.5f) * CellSize.x)
                                          + buildVertical * ((y + 0.5f) * CellSize.y);
                    Vector3 rayOrigin = point - direction * buildBackstep;
                    int count = Physics.RaycastNonAlloc(rayOrigin, direction, hits, buildRayLength, ~0, QueryTriggerInteraction.Ignore);
                    intervals.Clear();
                    if (count == hits.Length)
                    {
                        RaycastHit[] all = Physics.RaycastAll(rayOrigin, direction, buildRayLength, ~0, QueryTriggerInteraction.Ignore);
                        foreach (RaycastHit hit in all) AddInterval(hit, rayOrigin, buildBackstep);
                    }
                    else
                    {
                        for (int i = 0; i < count; i++) AddInterval(hits[i], rayOrigin, buildBackstep);
                    }
                    StoreIntervals(x, y);
                }
                if (stopwatch.Elapsed.TotalMilliseconds >= budgetMilliseconds) break;
            }
        }
        finally
        {
            Physics.queriesHitBackfaces = oldBackfaces;
        }
        if (nextRow < rows) return false;
        FinishBuild();
        return true;
    }

    private void FinishBuild()
    {
        building = false;
        blockerCache.Clear();
        depthTexture = new Texture2D(columns, rows * IntervalSlots, TextureFormat.RGFloat, false, true);
        depthTexture.name = "Wave obstacle entry-exit atlas (runtime)";
        depthTexture.wrapMode = TextureWrapMode.Clamp;
        depthTexture.filterMode = FilterMode.Point;
        depthTexture.SetPixelData(depths, 0);
        depthTexture.Apply(false, true);
        properties = new MaterialPropertyBlock();
        Ready = true;
        ApplyProperties();
    }

    private void AddInterval(RaycastHit hit, Vector3 rayOrigin, float backstep)
    {
        Collider collider = hit.collider;
        if (!IsBlocker(collider)) return;
        float entry = hit.distance - backstep;
        // Cast back from beyond THIS collider's bounding box. The measured far
        // face, rather than the first impact, starts the recovery distance.
        Bounds bounds = collider.bounds;
        float extentAlongRay = Vector3.Dot(new Vector3(Mathf.Abs(direction.x),
            Mathf.Abs(direction.y), Mathf.Abs(direction.z)), bounds.extents);
        float far = Mathf.Max(hit.distance + 1f,
            Vector3.Dot(bounds.center - rayOrigin, direction) + extentAlongRay + 1f);
        float exit;
        if (collider.Raycast(new Ray(rayOrigin + direction * far, -direction), out RaycastHit reverse, far + 1f))
            exit = Mathf.Max(entry, far - reverse.distance - backstep);
        else
            // Conservative fallback: never refill inside a blocker if its far
            // face cannot be queried. This may keep its gap open a little longer.
            exit = Mathf.Max(entry, far - 1f - backstep);
        intervals.Add(new Vector2(entry, exit));
    }
    private static int CompareEntry(Vector2 a, Vector2 b) => a.x.CompareTo(b.x);
    private void StoreIntervals(int x, int y)
    {
        if (intervals.Count == 0) return;
        intervals.Sort(CompareEntry);
        // Merge touching/overlapping solid ranges, retaining open spaces between
        // separate objects so the wave can reform and hit another obstacle later.
        int merged = 0;
        for (int i = 0; i < intervals.Count; i++)
        {
            Vector2 range = intervals[i];
            if (merged > 0 && range.x <= intervals[merged - 1].y + 0.001f)
            {
                Vector2 previous = intervals[merged - 1];
                previous.y = Mathf.Max(previous.y, range.y);
                intervals[merged - 1] = previous;
            }
            else intervals[merged++] = range;
        }
        if (merged > IntervalSlots && !warnedIntervalLimit)
        {
            warnedIntervalLimit = true;
            Debug.LogWarning("More than eight separated blockers along some wave rays. " +
                "The last ranges are merged conservatively; those gaps may stay open longer.", this);
        }
        int used = Mathf.Min(merged, IntervalSlots);
        for (int slot = 0; slot < used; slot++)
        {
            Vector2 range = intervals[slot];
            if (slot == IntervalSlots - 1)
                for (int i = IntervalSlots; i < merged; i++) range.y = Mathf.Max(range.y, intervals[i].y);
            depths[(slot * rows + y) * columns + x] = range;
        }
    }

    private bool IsBlocker(Collider collider)
    {
        if (collider == null || !collider.enabled || collider.isTrigger) return false;
        if (blockerCache.TryGetValue(collider, out bool result)) return result;
        result = collider.GetComponentInParent<PlayerMovement>() == null &&
                 collider.GetComponentInParent<CharacterController>() == null &&
                 collider.GetComponentInParent<WaterHazardSurface>() == null &&
                 !WaterHazardSurface.IsMovingCover(collider); // Moving ships/boats are checked live instead.
        blockerCache[collider] = result;
        return result;
    }

    // worldPoint must be on the animated wave, not at the player's center.
    // Using the actual point's travel depth also handles Gerstner displacement
    // and historical sweep poses without relying on the current frame's transform.
    public bool IsWaterVisible(Vector3 worldPoint) => !Ready || Coverage(worldPoint) >= 0.5f;
    public float Coverage(Vector3 worldPoint)
    {
        if (!Ready) return 1f;
        Vector3 delta = worldPoint - origin;
        float uvX = Vector3.Dot(delta, u), uvY = Vector3.Dot(delta, v);
        if (uvX < 0f || uvX > 1f || uvY < 0f || uvY > 1f) return 1f;
        float x = uvX * columns - 0.5f, y = uvY * rows - 0.5f;
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float tx = x - ix, ty = y - iy;
        float depth = Vector3.Dot(delta, direction) + HitBias;
        float a = OpenAt(ix, iy, depth), b = OpenAt(ix + 1, iy, depth);
        float c = OpenAt(ix, iy + 1, depth), d = OpenAt(ix + 1, iy + 1, depth);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }
    private float OpenAt(int x, int y, float depth)
    {
        x = Mathf.Clamp(x, 0, columns - 1); y = Mathf.Clamp(y, 0, rows - 1);
        float open = 1f;
        for (int slot = 0; slot < IntervalSlots; slot++)
        {
            Vector2 range = depths[(slot * rows + y) * columns + x];
            if (range.x > EmptyDepth * 0.5f || depth < range.x) break;
            if (depth <= range.y) return 0f; // Still inside this obstacle.
            float end = range.y + recoveryDistance;
            float start = end - recoverySoftness;
            float recovered = recoverySoftness > 0.0001f
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, depth))
                : (depth >= end ? 1f : 0f);
            open = Mathf.Min(open, recovered);
            if (open <= 0f) return 0f;
        }
        return open;
    }
    private void ApplyProperties()
    {
        if (targetRenderer == null || !Ready) return;
        targetRenderer.GetPropertyBlock(properties);
        properties.SetFloat(EnabledId, 1f);
        properties.SetTexture(TextureId, depthTexture);
        properties.SetVector(OriginId, new Vector4(origin.x, origin.y, origin.z, HitBias));
        properties.SetVector(UId, new Vector4(u.x, u.y, u.z, columns));
        properties.SetVector(VId, new Vector4(v.x, v.y, v.z, rows));
        properties.SetVector(DirectionId, new Vector4(direction.x, direction.y, direction.z, IntervalSlots));
        properties.SetVector(RecoveryId, new Vector4(recoveryDistance, recoverySoftness, 0f, 0f));
        targetRenderer.SetPropertyBlock(properties);
    }
    private bool Fail(string message)
    {
        Debug.LogError(message, this);
        return false;
    }
    private void OnEnable() { if (Ready) ApplyProperties(); }
    private void OnDisable()
    {
        if (targetRenderer == null || properties == null) return;
        targetRenderer.GetPropertyBlock(properties);
        properties.SetFloat(EnabledId, 0f);
        targetRenderer.SetPropertyBlock(properties);
    }
    private void Release()
    {
        Ready = false;
        building = false;
        blockerCache.Clear();
        if (depthTexture != null) Destroy(depthTexture);
        depthTexture = null; depths = null;
    }
    private void OnDestroy() { Release(); }
}
