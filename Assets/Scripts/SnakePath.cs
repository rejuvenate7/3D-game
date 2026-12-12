using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Mineplex-style "snake" parkour. Nothing exists until the player presses E at the start.
// Then a new platform appears at the head of the snake every Spawn Interval, following
// the path you lay out, while the oldest platform at the tail disappears. Keep moving
// or the ground vanishes under you.
//
// Setup:
//  1. Create an empty GameObject where the snake should start and add this component.
//     The player presses E within Start Radius of this object.
//  2. Add empty child objects (or any objects) along the route and drag them, in order,
//     into Path Points. The snake goes from point to point. The Scene view previews it.
//  3. Optional: drag a prefab into Element Prefab (otherwise a simple block is made),
//     and a sound into Spawn Sound.
[DisallowMultipleComponent]
public class SnakePath : MonoBehaviour
{
    [Header("Start")]
    [Tooltip("How close the player must be to this object to start the snake, in metres.")]
    [Min(0.1f)] public float startRadius = 4f;
    public string promptText = "Press E to create the path";

    [Header("Path")]
    [Tooltip("The route, in order. The first element spawns at the first point.")]
    public Transform[] pathPoints;
    [Tooltip("Distance between platforms along the path, in metres.")]
    [Min(0.1f)] public float spacing = 2.5f;

    [Header("Timing")]
    [Tooltip("Seconds between new platforms appearing.")]
    [Min(0.05f)] public float spawnInterval = 0.5f;
    [Tooltip("How many platforms exist at once. When a new one appears, the oldest disappears. 0 = never remove any.")]
    [Min(0)] public int snakeLength = 6;
    [Tooltip("Platforms placed instantly when E is pressed, so there is somewhere to step on.")]
    [Min(1)] public int startingElements = 2;
    [Tooltip("When the snake reaches the end of the path, the tail keeps disappearing until nothing is left, then it can be started again.")]
    public bool clearWhenFinished = true;

    [Header("Element")]
    [Tooltip("The platform to spawn. Empty creates a simple block using the size and material below.")]
    public GameObject elementPrefab;
    public Vector3 defaultBlockSize = new Vector3(2f, 0.4f, 2f);
    public Material defaultBlockMaterial;
    [Tooltip("Size multiplier for each spawned platform. 1 = the prefab's own size, 2 = twice as big, etc.")]
    [Min(0.01f)] public float elementScale = 1f;
    [Tooltip("Turn each platform to face along the path.")]
    public bool alignToPath = true;

    [Header("Mystical start particles")]
    [Tooltip("Glowing particles that drift up and swirl around this object all the time.")]
    public bool showStartParticles = true;
    [Tooltip("Optional: use your own particle system instead of the generated one.")]
    public ParticleSystem customStartParticles;
    public Color particleColorA = new Color(0.12f, 0.55f, 1f, 1f);   // Wave-popup blue.
    public Color particleColorB = new Color(0.65f, 0.35f, 1f, 1f);   // Mystic purple.
    [Tooltip("Radius of the ring the particles rise from, in metres.")]
    [Min(0.1f)] public float particleRingRadius = 1.6f;
    [Tooltip("Particles per second.")]
    [Min(0f)] public float particleRate = 30f;
    [Tooltip("How high the particles float before fading, roughly, in metres.")]
    [Min(0.1f)] public float particleRiseHeight = 3f;
    [Tooltip("Lower the particle rate while the snake is running.")]
    public bool calmWhileRunning = true;

    [Header("Sound")]
    public AudioClip spawnSound;
    [Range(0f, 1f)] public float spawnVolume = 0.7f;
    [Tooltip("0 = same volume everywhere (2D), 1 = fully positional (3D).")]
    [Range(0f, 1f)] public float spatialBlend = 0.6f;
    public AudioClip startSound;
    [Range(0f, 1f)] public float startVolume = 0.9f;

    private readonly List<GameObject> alive = new List<GameObject>();
    private readonly List<Vector3> positions = new List<Vector3>();
    private readonly List<Quaternion> rotations = new List<Quaternion>();
    private PlayerMovement player;
    private CharacterController playerController;
    private AudioSource audioSource;
    private int nextIndex;
    private float nextSpawnTime;
    private bool running, wasInRange;
    private ParticleSystem startParticles;
    private Material particleMaterial;
    private Texture2D particleTexture;

    public bool IsRunning => running || alive.Count > 0;

    // Every snake path in the scene, so other systems (the wave spawner) can ask if one is active.
    private static readonly List<SnakePath> all = new List<SnakePath>();
    public static bool AnyRunning
    {
        get
        {
            foreach (SnakePath snake in all) if (snake != null && snake.isActiveAndEnabled && snake.IsRunning) return true;
            return false;
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { all.Clear(); }
    private void OnEnable() { if (!all.Contains(this)) all.Add(this); }

    private void Start()
    {
        FindPlayer();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = spatialBlend;
        audioSource.maxDistance = 60f;
        if (spawnSound != null) spawnSound.LoadAudioData();
        if (startSound != null) startSound.LoadAudioData();
        if (pathPoints == null || pathPoints.Length < 2)
            Debug.LogWarning("SnakePath: add at least 2 Path Points.", this);
        if (showStartParticles)
        {
            startParticles = customStartParticles != null ? customStartParticles : CreateStartParticles();
            if (startParticles != null) startParticles.Play(true);
        }
    }

    private void FindPlayer()
    {
        if (player != null) return;
        if (CheckpointManager.Instance != null) player = CheckpointManager.Instance.player;
        if (player == null) player = FindFirstObjectByType<PlayerMovement>();
        if (player != null) playerController = player.GetComponent<CharacterController>();
    }

    private bool PlayerInStartRange()
    {
        FindPlayer();
        if (player == null || !player.isActiveAndEnabled) return false;
        Vector3 body = player.transform.position;
        float radius = 0f;
        if (playerController != null)
        {
            Vector3 center = player.transform.TransformPoint(playerController.center);
            float half = Mathf.Max(0f, playerController.height * 0.5f - playerController.radius);
            body = new Vector3(center.x, Mathf.Clamp(transform.position.y, center.y - half, center.y + half), center.z);
            radius = playerController.radius;
        }
        return Vector3.Distance(transform.position, body) - radius <= startRadius;
    }

    private void Update()
    {
        // Start prompt and E press (only while idle and while the game has the mouse).
        bool canStart = !IsRunning && PlayerInStartRange();
        if (canStart && !wasInRange && !string.IsNullOrEmpty(promptText)) WaterAnnouncements.Post(KeyBindings.Prompt(promptText), 2.5f);
        wasInRange = canStart;
        if (canStart && Cursor.lockState == CursorLockMode.Locked &&
            KeyBindings.WasPressed(GameAction.Interact))
            StartSnake();

        if (running && Time.time >= nextSpawnTime)
        {
            nextSpawnTime += spawnInterval;
            if (nextIndex < positions.Count) SpawnNext(true);
            else
            {
                // Reached the end of the path.
                if (clearWhenFinished && alive.Count > 0) RemoveOldest();
                if (!clearWhenFinished || alive.Count == 0) running = false;
            }
        }
        alive.RemoveAll(element => element == null);
        if (startParticles != null && customStartParticles == null)
        {
            var emission = startParticles.emission;
            emission.rateOverTime = calmWhileRunning && IsRunning ? particleRate * 0.25f : particleRate;
        }
    }

    [ContextMenu("Start Snake (Play mode)")]
    public void StartSnake()
    {
        if (IsRunning) return;
        BuildPositions();
        if (positions.Count == 0) return;
        nextIndex = 0;
        running = true;
        wasInRange = false;
        if (startSound != null) audioSource.PlayOneShot(startSound, startVolume);
        int first = Mathf.Min(startingElements, positions.Count);
        for (int i = 0; i < first; i++) SpawnNext(i == first - 1);
        nextSpawnTime = Time.time + spawnInterval;
    }

    [ContextMenu("Reset Snake")]
    public void ResetSnake()
    {
        running = false;
        foreach (GameObject element in alive) if (element != null) Destroy(element);
        alive.Clear();
    }

    private void SpawnNext(bool playSound)
    {
        Vector3 position = positions[nextIndex];
        Quaternion rotation = rotations[nextIndex];
        nextIndex++;
        GameObject created;
        if (elementPrefab != null) created = Instantiate(elementPrefab, position, rotation);
        else
        {
            created = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.transform.SetPositionAndRotation(position, rotation);
            created.transform.localScale = defaultBlockSize;
            if (defaultBlockMaterial != null) created.GetComponent<Renderer>().sharedMaterial = defaultBlockMaterial;
        }
        created.name = name + " element " + nextIndex;
        created.transform.localScale *= elementScale;
        alive.Add(created);

        if (snakeLength > 0)
            while (alive.Count > snakeLength) RemoveOldest();

        // Play from the new platform's position so the sound leads the player along.
        if (playSound && spawnSound != null) PlayAt(position);
    }

    private void PlayAt(Vector3 position)
    {
        if (spatialBlend <= 0f) { audioSource.PlayOneShot(spawnSound, spawnVolume); return; }
        // Positional one-shot at the new element.
        GameObject temp = new GameObject("Snake Spawn Sound");
        temp.transform.position = position;
        AudioSource source = temp.AddComponent<AudioSource>();
        source.clip = spawnSound;
        source.volume = spawnVolume;
        source.spatialBlend = spatialBlend;
        source.maxDistance = 60f;
        source.dopplerLevel = 0f;
        source.Play();
        Destroy(temp, spawnSound.length + 0.1f);
    }

    private void RemoveOldest()
    {
        if (alive.Count == 0) return;
        if (alive[0] != null) Destroy(alive[0]);
        alive.RemoveAt(0);
    }

    // Evenly spaced positions along the path points.
    private void BuildPositions() => BuildPositions(positions, rotations);

    private void BuildPositions(List<Vector3> positions, List<Quaternion> rotations)
    {
        positions.Clear();
        rotations.Clear();
        List<Vector3> route = new List<Vector3>();
        if (pathPoints != null) foreach (Transform point in pathPoints) if (point != null) route.Add(point.position);
        if (route.Count == 0) return;
        if (route.Count == 1) { positions.Add(route[0]); rotations.Add(transform.rotation); return; }
        float carried = 0f;
        positions.Add(route[0]);
        for (int i = 1; i < route.Count; i++)
        {
            Vector3 a = route[i - 1], b = route[i];
            float length = Vector3.Distance(a, b);
            if (length < 0.001f) continue;
            float d = spacing - carried;
            while (d <= length + 0.0001f)
            {
                positions.Add(Vector3.Lerp(a, b, d / length));
                d += spacing;
            }
            carried = length - (d - spacing);
        }
        for (int i = 0; i < positions.Count; i++)
        {
            Vector3 ahead = i + 1 < positions.Count ? positions[i + 1] - positions[i] : positions[i] - positions[Mathf.Max(0, i - 1)];
            Vector3 flat = Vector3.ProjectOnPlane(ahead, Vector3.up);
            rotations.Add(alignToPath && flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : transform.rotation);
        }
    }

    private void OnDisable() { all.Remove(this); ResetSnake(); }

    // Approximate size of the prefab, for the Scene view preview only.
    private Vector3 PrefabSize()
    {
        Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool any = false;
        Matrix4x4 toRoot = elementPrefab.transform.worldToLocalMatrix;
        foreach (MeshFilter filter in elementPrefab.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null) continue;
            Bounds mesh = filter.sharedMesh.bounds;
            Matrix4x4 m = toRoot * filter.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
            }
        }
        return any ? Vector3.Scale(bounds.size, elementPrefab.transform.localScale) : elementPrefab.transform.localScale;
    }

    private void OnDestroy()
    {
        if (particleMaterial != null) Destroy(particleMaterial);
        if (particleTexture != null) Destroy(particleTexture);
    }

    // Builds a soft, glowing, swirling particle effect in code (no assets needed).
    private ParticleSystem CreateStartParticles()
    {
        GameObject effect = new GameObject("Snake Start Mystic Particles");
        effect.transform.SetParent(transform, false);
        effect.transform.localPosition = Vector3.zero;
        effect.transform.localRotation = Quaternion.identity;
        ParticleSystem particles = effect.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float lifetime = 3f;
        var main = particles.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 5f;
        main.prewarm = true; // Already full when the scene starts.
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime * 1.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
        main.startColor = new ParticleSystem.MinMaxGradient(particleColorA, particleColorB);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;

        var emission = particles.emission;
        emission.rateOverTime = particleRate;

        // A flat ring around the start; particles leave it gently outward.
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = particleRingRadius;
        shape.radiusThickness = 0.35f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        // Rise up and swirl around the center.
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        float rise = particleRiseHeight / lifetime;
        velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.y = new ParticleSystem.MinMaxCurve(rise * 0.6f, rise * 1.4f);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        // Unity requires all three orbital curves to use the same mode (two constants here).
        velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.orbitalY = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.radial = new ParticleSystem.MinMaxCurve(-0.05f, 0.1f);

        // Wander a little, like drifting magic dust.
        var noise = particles.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.3f;

        // Fade in, glow, fade out.
        var color = particles.colorOverLifetime;
        color.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(fade);

        // Twinkle: grow then shrink.
        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.3f), new Keyframe(0.3f, 1f), new Keyframe(0.75f, 0.8f), new Keyframe(1f, 0f)));

        // Soft round glowing dots, drawn additively so they glow.
        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader != null)
        {
            particleMaterial = new Material(shader);
            particleTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 15.5f;
                    float a = Mathf.Clamp01(1f - d);
                    particleTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * a));
                }
            particleTexture.Apply();
            if (particleMaterial.HasProperty("_BaseMap")) particleMaterial.SetTexture("_BaseMap", particleTexture);
            if (particleMaterial.HasProperty("_MainTex")) particleMaterial.SetTexture("_MainTex", particleTexture);
            if (particleMaterial.HasProperty("_BaseColor")) particleMaterial.SetColor("_BaseColor", Color.white);
            if (particleMaterial.HasProperty("_Surface")) particleMaterial.SetFloat("_Surface", 1f);
            if (particleMaterial.HasProperty("_Blend")) particleMaterial.SetFloat("_Blend", 2f); // Additive.
            if (particleMaterial.HasProperty("_SrcBlend")) particleMaterial.SetFloat("_SrcBlend", 5f); // SrcAlpha
            if (particleMaterial.HasProperty("_DstBlend")) particleMaterial.SetFloat("_DstBlend", 1f); // One = glow
            if (particleMaterial.HasProperty("_ZWrite")) particleMaterial.SetFloat("_ZWrite", 0f);
            particleMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            particleMaterial.renderQueue = 3000;
            renderer.sharedMaterial = particleMaterial;
        }
        return particles;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, startRadius);
        if (pathPoints == null) return;
        Gizmos.color = Color.cyan;
        for (int i = 1; i < pathPoints.Length; i++)
            if (pathPoints[i - 1] != null && pathPoints[i] != null)
                Gizmos.DrawLine(pathPoints[i - 1].position, pathPoints[i].position);
        // Preview where each platform will appear (separate lists, so a running snake is not affected).
        var previewPositions = new List<Vector3>();
        var previewRotations = new List<Quaternion>();
        BuildPositions(previewPositions, previewRotations);
        Vector3 size = (elementPrefab != null ? PrefabSize() : defaultBlockSize) * elementScale;
        Gizmos.color = new Color(0.12f, 0.55f, 1f, 0.8f);
        for (int i = 0; i < previewPositions.Count; i++)
        {
            Gizmos.matrix = Matrix4x4.TRS(previewPositions[i], previewRotations[i], Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
