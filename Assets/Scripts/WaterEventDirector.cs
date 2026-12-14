using System.Collections.Generic;
using HardArtcore.ShoreLine;
using UnityEngine;

[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public class WaterEventDirector : MonoBehaviour
{
    public static WaterEventDirector Active { get; private set; }
    [Header("Scene references")]
    [Tooltip("The WaterHazardSurface on your horizontal ocean mesh.")]
    public WaterHazardSurface ocean;
    [Tooltip("A project prefab with the rotated-water wall material and a WaterHazardSurface on its mesh root.")]
    public WaterHazardSurface wavePrefab;
    [Tooltip("Center of the play area. Marker +Z is North; +X is East. Keep it upright with scale 1.")]
    public Transform arenaCenter;

    [Header("Run activation")]
    [Tooltip("Keep spawn calm until CheckpointManager's player timer is running. Restart/finish clears waves and restores the starting ocean height. Normal water ripples remain animated.")]
    public bool onlyDuringRun = true;

    [Header("Random ocean events (world units / seconds)")]
    public bool oceanEvents = true;
    // Each event: calm wait -> rise or drop -> hold -> return to the scene's ocean height -> repeat.
    [Tooltip("Random calm wait at the normal (scene) height before the next event, in seconds.")]
    public Vector2 oceanInterval = new Vector2(8f, 16f);
    [Tooltip("How far a normal event raises or lowers the water, in metres.")]
    public Vector2 heightChange = new Vector2(2f, 6f);
    [Tooltip("How fast the water moves, in metres per second.")]
    public Vector2 oceanSpeed = new Vector2(0.5f, 2f);
    [Tooltip("Seconds the water stays at its peak (or low point) before going back.")]
    public Vector2 holdTime = new Vector2(4f, 8f);
    [Tooltip("Speed multiplier when the water goes back to normal (1 = same speed as it came).")]
    [Min(0.1f)] public float returnSpeedMultiplier = 1f;
    public float minimumOceanHeight = -5f;
    public float maximumOceanHeight = 25f;
    [Tooltip("Chance an event raises the water (the rest lower it).")]
    [Range(0f, 1f)] public float riseChance = 0.65f;

    [Header("Big surge (rare, extra high rise)")]
    [Tooltip("Chance that a rise is a big surge instead of a normal one. 0 = never.")]
    [Range(0f, 1f)] public float bigSurgeChance = 0.15f;
    [Tooltip("How far a big surge raises the water, in metres.")]
    public Vector2 bigSurgeHeight = new Vector2(8f, 12f);
    [Tooltip("Seconds a big surge stays at its peak.")]
    public Vector2 bigSurgeHoldTime = new Vector2(6f, 10f);

    [Header("Ocean messages")]
    public string riseMessage = "The water is rising";
    public string dropMessage = "The water is descending";
    public string bigSurgeMessage = "A huge surge is coming!";
    public string returnMessage = "The water is receding";
    public string returnFromLowMessage = "The water is returning";

    [Header("Random wall waves")]
    public bool wallWaves = true;
    public Vector2 waveInterval = new Vector2(7f, 14f);
    public Vector2 waveSpeed = new Vector2(6f, 15f);
    [Min(1f)] public float spawnDistance = 100f;
    [Tooltip("Use the ocean mesh's world-space X and Z lengths for every new wall's width and height.")]
    public bool matchOceanSize = true;
    [Tooltip("Largest wave wall width, in metres (0 = no limit). Smaller walls get a much sharper cut-out behind " +
             "cover, because the same number of cover samples is spread over a smaller area. Waves spawn centred on the player.")]
    [Min(0f)] public float maximumWaveWidth = 250f;
    [Tooltip("Largest wave wall height, in metres (0 = no limit).")]
    [Min(0f)] public float maximumWaveHeight = 60f;
    [Tooltip("Fallback width when Match Ocean Size is off or Ocean has no valid mesh.")]
    [Min(1f)] public float waveWidth = 160f;
    [Tooltip("Fallback height when Match Ocean Size is off or Ocean has no valid mesh.")]
    [Min(1f)] public float waveHeight = 35f;
    [Tooltip("Amount of the wall extending below the ocean's base surface.")]
    [Min(0f)] public float waveSubmerge = 3f;
    [Min(0f)] public float despawnMargin = 20f;
    [Range(1, 20)] public int maximumActiveWaves = 4;
    public bool fromNorth = true, fromEast = true, fromSouth = true, fromWest = true;
    [Tooltip("Move active walls vertically with the rising/descending ocean.")]
    public bool wavesFollowOceanHeight = true;
    [Tooltip("Don't spawn new wave walls while a snake path is running. Walls already out keep going.")]
    public bool noWavesDuringSnakePath = true;
    [Tooltip("Don't spawn new wave walls while the player is on a ship or floating boat (ShipSailing / FollowOceanHeight). " +
             "Walls already out keep going.")]
    public bool noWavesWhileOnShip = true;
    [Tooltip("Still counts as 'on the ship' while jumping on its deck, up to this height above it (metres).")]
    [Min(0.1f)] public float onShipJumpHeight = 3f;
    [Tooltip("Spawn each wave around the player's current position, so the player is always in the middle of its path " +
             "wherever they are on the map. Arena Center still sets which way is North.")]
    public bool spawnAroundPlayer = true;
    [Tooltip("Optional. Who the waves are aimed at. Empty finds the Player automatically.")]
    public Transform waveTarget;

    [Header("Automatic wave cover (solid colliders, no layers)")]
    public bool automaticWaveCover = true;
    [Tooltip("Target world-space size of one obstacle sample. Smaller = finer silhouettes, more work at spawn.")]
    [Min(0.05f)] public float coverCellSize = 0.25f;
    [Tooltip("Maximum ray samples per wave. Large waves automatically use coarser cells to fit this budget.")]
    [Range(1024, 1048576)] public int maximumCoverCells = 131072;
    [Tooltip("Milliseconds per frame spent preparing a new wave's cover. The work is spread over several frames " +
             "so spawning never freezes the game. Higher = the wave appears sooner but frames can hitch.")]
    [Range(0.5f, 16f)] public float coverBuildMillisecondsPerFrame = 3f;

    [Tooltip("Distance beyond an obstacle's far face over which its hole closes. Smaller = faster refill. World metres, not seconds.")]
    [Min(0f)] public float coverRefillDistance = 4f;
    [Tooltip("Final part of the refill distance used to soften the returning water. Clamped to Refill Distance.")]
    [Min(0f)] public float coverRefillSoftness = 1f;

    [Header("Wave look")]
    [Tooltip("Keep every spawned wave's material settings (colours, foam, normals, reflections, shadows...) identical to the Ocean's material, live.")]
    public bool matchOceanMaterial = true;
    [Tooltip("Also copy the ocean's Gerstner wave shape (Wave A-D, speed, count). Off keeps the wave prefab's own motion, which the drowning check also uses.")]
    public bool alsoMatchWaveShape = false;

    [Header("Respawn and HUD")]
    [Tooltip("Reset the ocean to its starting height, clear waves and restart the random timers on death.")]
    public bool resetHazardsOnDeath = true;
    [Min(0.1f)] public float messageSeconds = 4f;

    private class MovingWave
    {
        public WaterHazardSurface surface;
        public Vector3 direction;
        public float speed, remainingDistance, height;
        // A wave stays hidden and still until its cover mask has finished building.
        public WaveCoverMask cover;
        public Renderer renderer;
        public bool ready;
        public Material material; // This wave's own copy of the wave material (kept in sync with the ocean).
    }
    private readonly List<MovingWave> activeWaves = new List<MovingWave>();
    private readonly List<int> directions = new List<int>();
    private Vector3 startingOceanPosition;
    private float targetHeight, currentOceanSpeed, nextOceanTime, nextWaveTime;
    private enum OceanPhase { Calm, Moving, Holding, Returning }
    private OceanPhase oceanPhase = OceanPhase.Calm;
    private float holdUntil, eventSpeed;
    private bool eventIsRise, eventIsBigSurge;
    // Where the water normally sits (the Ocean's height in the scene).
    private float BaseHeight => startingOceanPosition.y;
    public bool IsOceanEventActive => oceanPhase != OceanPhase.Calm;
    private bool movingOcean, initialized;
    private bool eventsWereAllowed, idlePrepared;
    private bool EventsAllowed => !onlyDuringRun ||
        (CheckpointManager.Instance != null && CheckpointManager.Instance.IsRunActive);

    private void Awake()
    {
        if (Active != null && Active != this)
        {
            Debug.LogError("Use one WaterEventDirector in a scene.", this);
            enabled = false;
            return;
        }
        Active = this;
    }
    private void OnEnable()
    {
        if (Active == null) Active = this;
        if (initialized)
        {
            eventsWereAllowed = idlePrepared = false;
            ScheduleEvents();
        }
    }
    private void Start()
    {
        if (ocean != null)
        {
            ocean.shape = WaterHazardSurface.HazardShape.OceanVolume;
            startingOceanPosition = ocean.transform.position;
            // Include the authored starting water level so resetting does not immediately clamp it away.
            minimumOceanHeight = Mathf.Min(minimumOceanHeight, startingOceanPosition.y);
            maximumOceanHeight = Mathf.Max(maximumOceanHeight, startingOceanPosition.y);
        }
        if (oceanEvents && ocean == null) Debug.LogWarning("Assign Ocean to enable random ocean movement.", this);
        if (wallWaves && wavePrefab == null) Debug.LogWarning("Assign Wave Prefab to enable incoming waves.", this);
        if (arenaCenter == null) Debug.LogWarning("Assign Arena Center. Otherwise waves use this object's position and yaw.", this);
        initialized = true;
        ScheduleEvents();
    }
    private void OnDisable()
    {
        ClearWaves();
        movingOcean = false;
        if (Active == this) Active = null;
    }
    private static float RandomPositive(Vector2 range, float minimum)
    {
        float low = Mathf.Max(minimum, Mathf.Min(range.x, range.y));
        float high = Mathf.Max(low, Mathf.Max(range.x, range.y));
        return Random.Range(low, high);
    }
    private void ScheduleEvents()
    {
        nextOceanTime = Time.time + RandomPositive(oceanInterval, 0.1f);
        nextWaveTime = Time.time + RandomPositive(waveInterval, 0.1f);
    }
    private void Update()
    {
        if (!initialized || Time.deltaTime <= 0f) return;
        if (!EventsAllowed)
        {
            // Do this once on entering the hub, not every frame (which would
            // repeatedly clear HUD messages or reset random interval timers).
            if (!idlePrepared) ResetHazards();
            eventsWereAllowed = false;
            return;
        }
        if (!eventsWereAllowed)
        {
            eventsWereAllowed = true;
            idlePrepared = false;
            // Random waits begin at RUN START, not scene load. Waiting in the
            // hub for minutes cannot cause an immediate wave on departure.
            ScheduleEvents();
        }
        if (oceanEvents && ocean != null) UpdateOceanEvent();
        else if (oceanPhase != OceanPhase.Calm)
        {
            // Events were switched off mid-way: settle back to normal.
            oceanPhase = OceanPhase.Returning;
            targetHeight = BaseHeight;
            if (ocean != null) UpdateOceanEvent();
        }

        if (wallWaves && wavePrefab != null && Time.time >= nextWaveTime)
        {
            // While a snake path is active no wall spawns; the next one comes a normal random
            // wait after this point, so a wave doesn't appear the instant the snake finishes.
            if (activeWaves.Count < Mathf.Max(1, maximumActiveWaves) && !SnakeBlocksWaves) SpawnWave();
            nextWaveTime = Time.time + RandomPositive(waveInterval, 0.1f);
        }

        // Build at most one pending wave's cover per frame, within the time budget.
        for (int i = 0; i < activeWaves.Count; i++)
        {
            MovingWave wave = activeWaves[i];
            if (wave.ready || wave.surface == null) continue;
            if (wave.cover == null) { MakeWaveReady(wave); break; }
            if (wave.cover.Step(coverBuildMillisecondsPerFrame)) MakeWaveReady(wave);
            break;
        }

        for (int i = activeWaves.Count - 1; i >= 0; i--)
        {
            MovingWave wave = activeWaves[i];
            if (wave.surface == null) { ReleaseWave(wave); activeWaves.RemoveAt(i); continue; }
            if (wave.material != null && matchOceanMaterial) SyncWaveMaterial(wave.material);
            if (!wave.ready) continue; // Still preparing: hidden and not moving.
            if (wave.remainingDistance <= 0f)
            {
                ReleaseWave(wave);
                activeWaves.RemoveAt(i);
                continue;
            }
            float travel = Mathf.Min(wave.remainingDistance, wave.speed * Time.deltaTime);
            Vector3 position = wave.surface.transform.position + wave.direction * travel;
            if (wavesFollowOceanHeight) position.y = OceanHeight + wave.height * 0.5f - waveSubmerge;
            wave.surface.transform.position = position;
            wave.remainingDistance -= travel;
            // The final pose stays alive through this frame's contact checks.
        }
    }
    private void MakeWaveReady(MovingWave wave)
    {
        wave.ready = true;
        if (wave.renderer != null) wave.renderer.enabled = true;
        if (wave.surface != null) wave.surface.ResetPoseHistory();
    }
    private bool SnakeBlocksWaves => (noWavesDuringSnakePath && SnakePath.AnyRunning) || (noWavesWhileOnShip && PlayerOnShip());

    private PlayerMovement shipCheckPlayer;
    private CharacterController shipCheckController;
    // True while a ship or floating boat is directly under the player (standing, or jumping on its deck).
    private bool PlayerOnShip()
    {
        if (shipCheckPlayer == null)
        {
            shipCheckPlayer = CheckpointManager.Instance != null && CheckpointManager.Instance.player != null
                ? CheckpointManager.Instance.player : FindFirstObjectByType<PlayerMovement>();
            if (shipCheckPlayer != null) shipCheckController = shipCheckPlayer.GetComponent<CharacterController>();
        }
        if (shipCheckPlayer == null || shipCheckController == null || !shipCheckController.enabled) return false;
        Vector3 feet = shipCheckPlayer.transform.TransformPoint(shipCheckController.center) +
                       Vector3.down * (shipCheckController.height * 0.5f - shipCheckController.radius);
        if (!Physics.SphereCast(feet + Vector3.up * 0.1f, shipCheckController.radius * 0.9f, Vector3.down, out RaycastHit hit,
                                onShipJumpHeight + 0.1f, ~0, QueryTriggerInteraction.Ignore)) return false;
        return WaterHazardSurface.IsMovingCover(hit.collider);
    }
    private float OceanHeight => ocean != null ? ocean.transform.position.y : (arenaCenter != null ? arenaCenter.position.y : transform.position.y);

    // Calm -> Moving (rise or drop) -> Holding -> Returning (to the scene height) -> Calm.
    private void UpdateOceanEvent()
    {
        Vector3 position = ocean.transform.position;
        switch (oceanPhase)
        {
            case OceanPhase.Calm:
                if (Time.time >= nextOceanTime) BeginOceanMove();
                break;
            case OceanPhase.Moving:
                position.y = Mathf.MoveTowards(position.y, targetHeight, currentOceanSpeed * Time.deltaTime);
                ocean.transform.position = position;
                if (Mathf.Abs(position.y - targetHeight) <= 0.001f)
                {
                    oceanPhase = OceanPhase.Holding;
                    holdUntil = Time.time + RandomPositive(eventIsBigSurge ? bigSurgeHoldTime : holdTime, 0f);
                }
                break;
            case OceanPhase.Holding:
                if (Time.time >= holdUntil)
                {
                    oceanPhase = OceanPhase.Returning;
                    targetHeight = BaseHeight;
                    currentOceanSpeed = eventSpeed * returnSpeedMultiplier;
                    WaterAnnouncements.Post(eventIsRise ? returnMessage : returnFromLowMessage, messageSeconds);
                }
                break;
            case OceanPhase.Returning:
                if (currentOceanSpeed <= 0f) currentOceanSpeed = RandomPositive(oceanSpeed, 0.01f);
                position.y = Mathf.MoveTowards(position.y, BaseHeight, currentOceanSpeed * Time.deltaTime);
                ocean.transform.position = position;
                if (Mathf.Abs(position.y - BaseHeight) <= 0.001f)
                {
                    oceanPhase = OceanPhase.Calm;
                    nextOceanTime = Time.time + RandomPositive(oceanInterval, 0.1f);
                }
                break;
        }
        movingOcean = oceanPhase == OceanPhase.Moving || oceanPhase == OceanPhase.Returning;
    }

    [ContextMenu("Start Random Ocean Move")]
    public void BeginOceanMove()
    {
        if (!Application.isPlaying || !initialized || !EventsAllowed || ocean == null) return;
        if (oceanPhase != OceanPhase.Calm) return; // One event at a time.
        float low = Mathf.Min(minimumOceanHeight, maximumOceanHeight);
        float high = Mathf.Max(minimumOceanHeight, maximumOceanHeight);
        float baseY = BaseHeight;
        eventIsRise = Random.value < riseChance;
        if (baseY <= low + 0.01f) eventIsRise = true;   // Can't go lower.
        if (baseY >= high - 0.01f) eventIsRise = false; // Can't go higher.
        eventIsBigSurge = eventIsRise && Random.value < bigSurgeChance;
        float amount = RandomPositive(eventIsBigSurge ? bigSurgeHeight : heightChange, 0.01f);
        targetHeight = Mathf.Clamp(baseY + (eventIsRise ? amount : -amount), low, high);
        if (Mathf.Abs(targetHeight - baseY) <= 0.001f)
        {
            nextOceanTime = Time.time + RandomPositive(oceanInterval, 0.1f);
            return;
        }
        eventSpeed = RandomPositive(oceanSpeed, 0.01f);
        currentOceanSpeed = eventSpeed;
        oceanPhase = OceanPhase.Moving;
        movingOcean = true;
        WaterAnnouncements.Post(eventIsBigSurge ? bigSurgeMessage : eventIsRise ? riseMessage : dropMessage, messageSeconds);
    }

    [ContextMenu("Spawn Random Wave")]
    public void SpawnWave()
    {
        if (!Application.isPlaying || !initialized || !EventsAllowed || wavePrefab == null || activeWaves.Count >= Mathf.Max(1, maximumActiveWaves)) return;
        if (SnakeBlocksWaves) return;
        directions.Clear();
        if (fromNorth) directions.Add(0);
        if (fromEast) directions.Add(1);
        if (fromSouth) directions.Add(2);
        if (fromWest) directions.Add(3);
        if (directions.Count == 0) return;
        int choice = directions[Random.Range(0, directions.Count)];
        string[] labels = { "North", "East", "South", "West" };
        Transform center = arenaCenter != null ? arenaCenter : transform;
        Quaternion yaw = Quaternion.Euler(0f, center.eulerAngles.y, 0f);
        Vector3[] axes = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        Vector3 outward = yaw * axes[choice];
        GetWallDimensions(out float width, out float height);
        Vector3 spawnCenter = center.position;
        Transform target = spawnAroundPlayer ? FindWaveTarget() : null;
        if (target != null) { spawnCenter.x = target.position.x; spawnCenter.z = target.position.z; }
        Vector3 position = spawnCenter + outward * Mathf.Max(1f, spawnDistance);
        position.y = OceanHeight + height * 0.5f - waveSubmerge;
        // Source mesh local XZ is its plane: local Z becomes world up; local Y faces inward.
        Quaternion rotation = Quaternion.LookRotation(Vector3.up, -outward);
        WaterHazardSurface surface = Instantiate(wavePrefab, position, rotation);
        surface.gameObject.SetActive(true);
        surface.name = "Incoming Water Wave - " + labels[choice];
        surface.shape = WaterHazardSurface.HazardShape.WaveWall;
        WaterSurface water = surface.GetComponent<WaterSurface>();
        if (water != null) water.OceanMode = false;
        Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
        if (mesh == null || mesh.bounds.size.x <= 0f || mesh.bounds.size.z <= 0f)
        {
            Debug.LogError("Wave prefab needs a flat XZ water mesh on the same object as WaterHazardSurface.", wavePrefab);
            surface.gameObject.SetActive(false);
            Destroy(surface.gameObject);
            return;
        }
        surface.transform.localScale = new Vector3(width / mesh.bounds.size.x, 1f, height / mesh.bounds.size.z);
        // Give this wave its own material copy so it can follow the ocean's settings without
        // changing the prefab's material asset.
        Material waveMaterial = null;
        Renderer spawnedRenderer = surface.GetComponent<Renderer>();
        if (spawnedRenderer != null && spawnedRenderer.sharedMaterial != null)
        {
            waveMaterial = new Material(spawnedRenderer.sharedMaterial) { name = spawnedRenderer.sharedMaterial.name + " (wave copy)" };
            if (matchOceanMaterial) SyncWaveMaterial(waveMaterial);
            // Wave walls ignore boat water masks, so they still pass through boats (8 = Always).
            if (waveMaterial.HasProperty("_BoatMaskComp")) waveMaterial.SetFloat("_BoatMaskComp", 8f);
            spawnedRenderer.sharedMaterial = waveMaterial;
        }
        WaveCoverMask cover = null;
        if (automaticWaveCover)
        {
            cover = surface.GetComponent<WaveCoverMask>();
            if (cover == null) cover = surface.gameObject.AddComponent<WaveCoverMask>();
            float lowerOffset = 0f, upperOffset = 0f;
            if (wavesFollowOceanHeight && ocean != null)
            {
                lowerOffset = Mathf.Min(minimumOceanHeight, maximumOceanHeight) - OceanHeight;
                upperOffset = Mathf.Max(minimumOceanHeight, maximumOceanHeight) - OceanHeight;
            }
            // Only validates here; the raycasts are spread over the next frames in Update.
            if (!cover.BeginInitialize(surface, Mathf.Max(1f, spawnDistance) * 2f + Mathf.Max(0f, despawnMargin),
                coverCellSize, maximumCoverCells, lowerOffset, upperOffset, coverRefillDistance, coverRefillSoftness))
            {
                Debug.LogError("Wave was cancelled because its cover mask could not initialize. See the preceding error.", this);
                surface.gameObject.SetActive(false);
                Destroy(surface.gameObject);
                if (waveMaterial != null) Destroy(waveMaterial);
                return;
            }
        }
        Renderer waveRenderer = surface.GetComponent<Renderer>();
        bool ready = cover == null;
        if (!ready && waveRenderer != null) waveRenderer.enabled = false; // Hidden until its cover is ready.
        surface.ResetPoseHistory();
        activeWaves.Add(new MovingWave {
            surface = surface, direction = -outward, speed = RandomPositive(waveSpeed, 0.01f), height = height,
            remainingDistance = Mathf.Max(1f, spawnDistance) * 2f + Mathf.Max(0f, despawnMargin),
            cover = cover, renderer = waveRenderer, ready = ready, material = waveMaterial
        });
        WaterAnnouncements.Post("A wave has spawned to the " + labels[choice], messageSeconds);
    }

    private Transform FindWaveTarget()
    {
        if (waveTarget != null) return waveTarget;
        if (CheckpointManager.Instance != null && CheckpointManager.Instance.player != null)
            waveTarget = CheckpointManager.Instance.player.transform;
        if (waveTarget == null)
        {
            PlayerMovement player = FindFirstObjectByType<PlayerMovement>();
            if (player != null) waveTarget = player.transform;
        }
        return waveTarget;
    }

    // Read actual plane-axis lengths, not Renderer.bounds: renderer bounds include wave
    // padding, and their world-aligned box changes size when the ocean rotates.
    private void GetWallDimensions(out float width, out float height)
    {
        width = Mathf.Max(1f, waveWidth);
        height = Mathf.Max(1f, waveHeight);
        if (matchOceanSize && ocean != null)
        {
            MeshFilter oceanFilter = ocean.GetComponent<MeshFilter>();
            if (oceanFilter != null && oceanFilter.sharedMesh != null)
            {
                Vector3 size = oceanFilter.sharedMesh.bounds.size;
                float oceanWidth = ocean.transform.TransformVector(Vector3.right * size.x).magnitude;
                float oceanLength = ocean.transform.TransformVector(Vector3.forward * size.z).magnitude;
                if (oceanWidth > 0f && oceanLength > 0f) { width = oceanWidth; height = oceanLength; }
            }
        }
        if (maximumWaveWidth > 0f) width = Mathf.Min(width, maximumWaveWidth);
        if (maximumWaveHeight > 0f) height = Mathf.Min(height, maximumWaveHeight);
    }

    public void HandlePlayerDeath()
    {
        if (resetHazardsOnDeath) ResetHazards();
    }
    [ContextMenu("Reset Water Hazards")]
    public void ResetHazards()
    {
        if (!Application.isPlaying || !initialized) return;
        ClearWaves();
        if (ocean != null)
        {
            // Preserve X/Z because an infinite ocean may have followed the camera since startup.
            Vector3 position = ocean.transform.position;
            position.y = startingOceanPosition.y;
            oceanPhase = OceanPhase.Calm;
            ocean.transform.position = position;
            ocean.ResetPoseHistory();
        }
        movingOcean = false;
        eventsWereAllowed = EventsAllowed;
        idlePrepared = !eventsWereAllowed;
        ScheduleEvents();
        WaterAnnouncements.Clear();
    }
    private void ClearWaves()
    {
        foreach (MovingWave wave in activeWaves) ReleaseWave(wave);
        activeWaves.Clear();
    }
    private void ReleaseWave(MovingWave wave)
    {
        if (wave.surface != null)
        {
            wave.surface.gameObject.SetActive(false);
            Destroy(wave.surface.gameObject);
        }
        if (wave.material != null) Destroy(wave.material);
        wave.material = null;
    }

    // Copies the ocean material's settings onto a wave's material copy. Wave-wall-only
    // settings (the cover holes) are never touched; the wave shape is optional.
    private void SyncWaveMaterial(Material target)
    {
        if (target == null || ocean == null) return;
        Renderer oceanRenderer = ocean.GetComponent<Renderer>();
        Material source = oceanRenderer != null ? oceanRenderer.sharedMaterial : null;
        if (source == null || source == target) return;
        Shader shader = source.shader;
        int count = shader.GetPropertyCount();
        for (int i = 0; i < count; i++)
        {
            string property = shader.GetPropertyName(i);
            if (!alsoMatchWaveShape && IsWaveShapeProperty(property)) continue;
            if (property.StartsWith("_WaveCover") || property == "_BoatMaskComp" || !target.HasProperty(property)) continue;
            switch (shader.GetPropertyType(i))
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color: target.SetColor(property, source.GetColor(property)); break;
                case UnityEngine.Rendering.ShaderPropertyType.Vector: target.SetVector(property, source.GetVector(property)); break;
                case UnityEngine.Rendering.ShaderPropertyType.Float:
                case UnityEngine.Rendering.ShaderPropertyType.Range: target.SetFloat(property, source.GetFloat(property)); break;
                case UnityEngine.Rendering.ShaderPropertyType.Int: target.SetInteger(property, source.GetInteger(property)); break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    target.SetTexture(property, source.GetTexture(property));
                    target.SetTextureScale(property, source.GetTextureScale(property));
                    target.SetTextureOffset(property, source.GetTextureOffset(property));
                    break;
            }
        }
        // Feature toggles (foam, refraction, caustics, reflections, shadows...) are shader keywords.
        foreach (var (keyword, _) in WaterQuality.KeywordToggles)
        {
            if (!alsoMatchWaveShape && (keyword == "_HAW_WAVES" || keyword == "_HAW_WAVE_DAMPING")) continue;
            if (source.IsKeywordEnabled(keyword)) target.EnableKeyword(keyword); else target.DisableKeyword(keyword);
        }
    }
    private static bool IsWaveShapeProperty(string property) =>
        property == "_WavesEnabled" || property.StartsWith("_WaveA") || property.StartsWith("_WaveB") ||
        property.StartsWith("_WaveC") && !property.StartsWith("_WaveCover") || property.StartsWith("_WaveD") ||
        property == "_WaveCount" || property == "_WaveSpeed" || property == "_WaveFadeStart" || property == "_WaveFadeEnd" ||
        property == "_WaveDampingEnabled" || property == "_WaveDampingDepth";
    private void OnValidate()
    {
        if (minimumOceanHeight > maximumOceanHeight)
        {
            float swap = minimumOceanHeight; minimumOceanHeight = maximumOceanHeight; maximumOceanHeight = swap;
        }
        spawnDistance = Mathf.Max(1f, spawnDistance);
        waveWidth = Mathf.Max(1f, waveWidth);
        waveHeight = Mathf.Max(1f, waveHeight);
    }
    private void OnDrawGizmosSelected()
    {
        Transform center = arenaCenter != null ? arenaCenter : transform;
        Quaternion yaw = Quaternion.Euler(0f, center.eulerAngles.y, 0f);
        Vector3[] axes = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        Vector3 gizmoCenter = center.position;
        if (Application.isPlaying && spawnAroundPlayer && waveTarget != null)
        { gizmoCenter.x = waveTarget.position.x; gizmoCenter.z = waveTarget.position.z; }
        bool[] enabledDirections = { fromNorth, fromEast, fromSouth, fromWest };
        Gizmos.color = Color.cyan;
        for (int i = 0; i < axes.Length; i++)
        {
            if (!enabledDirections[i]) continue;
            Vector3 offset = yaw * axes[i] * spawnDistance;
            Gizmos.DrawLine(gizmoCenter + offset, gizmoCenter - offset);
            Gizmos.DrawWireSphere(gizmoCenter + offset, 2f);
        }
    }
}
