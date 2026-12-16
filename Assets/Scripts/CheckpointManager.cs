using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(12000)]
[DisallowMultipleComponent]
public class CheckpointManager : MonoBehaviour
{
    public static CheckpointManager Instance { get; private set; }
    [Header("Scene references")]
    public PlayerMovement player;
    [Tooltip("Main PLAYER ROOT spawn. Empty uses PlayerMovement's Respawn Point / initial pose.")]
    public Transform startSpawn;
    public SpawnArea spawnArea;
    [Header("Player components (filled automatically if empty)")]
    public PlayerHealth health;
    public RunTimer timer;
    [Header("Run settings")]
    public bool resetWaterOnFullRestart = true;
    [Min(0f)] public float minimumRespawnGrace = 1f;

    [SerializeField] private Vector3 currentCheckpointPosition;
    [SerializeField] private Quaternion currentCheckpointRotation;
    // The checkpoint you last reached. Respawns use its spawn point's CURRENT position, so a checkpoint
    // on a floating or sailing ship always puts you back on the ship, wherever (and at whatever height) it is now.
    private Checkpoint currentCheckpoint;
    private bool hasCheckpoint;
    private readonly HashSet<Checkpoint> visited = new HashSet<Checkpoint>();
    private CharacterController controller;
    private Vector3 previousCenter;
    private bool hasPreviousCenter, initialized;
    private float suppressVolumesUntil;
    private int lastDeathFrame = -1;
    public string CurrentCheckpointName { get; private set; } = "Start";
    public bool HasCheckpoint => hasCheckpoint;
    // The timer already tracks leaving spawn. Returning to spawn during an
    // ongoing run does not grant a free hazard pause.
    public bool IsRunActive => initialized && isActiveAndEnabled && timer != null && timer.IsRunning;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSingleton() { Instance = null; }
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Use one CheckpointManager per scene.", this);
            enabled = false; return;
        }
        Instance = this;
        if (player == null) player = FindAnyObjectByType<PlayerMovement>();
        if (player == null)
        {
            Debug.LogError("CheckpointManager needs your Player assigned.", this);
            enabled = false; return;
        }
        controller = player.GetComponent<CharacterController>();
        // Always use this player's own components; avoid damaging another player's health by mistake.
        health = player.GetComponent<PlayerHealth>();
        if (health == null) health = player.gameObject.AddComponent<PlayerHealth>();
        timer = player.GetComponent<RunTimer>();
        if (timer == null) timer = player.gameObject.AddComponent<RunTimer>();
    }
    private void OnEnable() { if (Instance == null) Instance = this; }
    private void OnDisable() { if (Instance == this) Instance = null; }
    private void Start()
    {
        if (player == null || controller == null) return;
        initialized = true;
        ClearCheckpoints();
        health.RestoreFullHealth();
        timer.ResetTimer();
        if (spawnArea == null)
            Debug.LogError("Assign Spawn Area on CheckpointManager. The timer cannot start without it.", this);
        else if (!spawnArea.Contains(player))
            Debug.LogWarning("Player starts outside Spawn Area. Enter it and leave to start the timer, or move the box to contain your spawn.", this);
        timer.ObserveSpawn(spawnArea != null && spawnArea.Contains(player));
        NotifyTeleport(player);
    }
    private void LateUpdate()
    {
        if (!initialized || player == null || !player.isActiveAndEnabled || !controller.enabled) return;
        // Once started, returning to spawn or a checkpoint never resets/stops the timer.
        timer.ObserveSpawn(spawnArea != null && spawnArea.Contains(player));
        Vector3 center = player.transform.TransformPoint(controller.center);
        if (!hasPreviousCenter) { previousCenter = center; hasPreviousCenter = true; }
        if (Time.time >= suppressVolumesUntil && timer.HasStarted)
        {
            // Finish wins over checkpoints when their trigger boxes overlap.
            foreach (EndPlate end in EndPlate.Active)
                if (end != null && end.isActiveAndEnabled && end.Touches(controller, previousCenter))
                { end.PlayFinishSound(); FinishRun(); return; }
            foreach (Checkpoint checkpoint in Checkpoint.Active)
            {
                if (checkpoint == null || !checkpoint.isActiveAndEnabled || visited.Contains(checkpoint)) continue;
                if (checkpoint.Touches(controller, previousCenter)) ActivateCheckpoint(checkpoint);
            }
        }
        previousCenter = center;
    }
    public bool ActivateCheckpoint(Checkpoint checkpoint)
    {
        if (!initialized || checkpoint == null || visited.Contains(checkpoint) || !timer.HasStarted) return false;
        if (!checkpoint.TryGetSpawn(out Vector3 position, out Quaternion rotation))
        {
            // Prevent a particle/sound loop and avoid saving the trigger center inside a solid plate.
            visited.Add(checkpoint);
            Debug.LogError("Assign a safe Spawn Point on checkpoint '" + checkpoint.name + "'. It was not saved.", checkpoint);
            return false;
        }
        visited.Add(checkpoint);
        SetCheckpoint(position, rotation);
        currentCheckpoint = checkpoint;
        CurrentCheckpointName = string.IsNullOrWhiteSpace(checkpoint.checkpointName) ? checkpoint.name : checkpoint.checkpointName;
        checkpoint.PlayFeedback();
        WaterAnnouncements.Post(CurrentCheckpointName + " saved", 3f);
        return true;
    }
    // Retained for compatibility with scripts using the old manager API.
    public void SetCheckpoint(Vector3 position, Quaternion rotation)
    {
        currentCheckpointPosition = position;
        currentCheckpointRotation = rotation;
        currentCheckpoint = null;
        hasCheckpoint = true;
        CurrentCheckpointName = "Checkpoint";
    }
    public bool TryGetCheckpoint(out Vector3 position, out Quaternion rotation)
    {
        position = currentCheckpointPosition; rotation = currentCheckpointRotation;
        if (hasCheckpoint && currentCheckpoint != null && currentCheckpoint.TryGetSpawn(out Vector3 live, out Quaternion liveRotation))
        {
            position = live; rotation = liveRotation;
        }
        return hasCheckpoint;
    }
    public void ClearCheckpoints()
    {
        hasCheckpoint = false; visited.Clear(); CurrentCheckpointName = "Start"; currentCheckpoint = null;
    }
    public bool HandleWaterDeath(PlayerMovement source)
    {
        if (!initialized || source != player || !isActiveAndEnabled) return false;
        if (lastDeathFrame == Time.frameCount) return true;
        lastDeathFrame = Time.frameCount;
        // Before saving a checkpoint there is no partial run to resume.
        // Reset BEFORE taking damage so this always restores a fresh full-health run.
        if (!hasCheckpoint)
        {
            RestartRun();
            WaterAnnouncements.Post("You failed to reach the finish", 4f);
            return true;
        }
        float damage = Mathf.Max(0f, health.waterDeathDamage);
        if (health.TakeDamage(damage))
        {
            RestartRun();
            WaterAnnouncements.Post("You failed to reach the finish", 4f);
        }
        else
        {
            // Preserve the existing director's Reset Hazards On Death preference for ordinary deaths.
            WaterEventDirector.Active?.HandlePlayerDeath();
            // The water may have just reset: move floating ships to their new height NOW (not next frame),
            // so a checkpoint on a ship is at the right place before we respawn there.
            FollowOceanHeight.SnapAllNow();
            if (TryGetCheckpoint(out Vector3 position, out Quaternion rotation)) player.RespawnAt(position, rotation);
            else RespawnAtStart();
            GrantGrace();
            WaterAnnouncements.Post("You died", 3f);
        }
        return true;
    }
    [ContextMenu("Restart Run")]
    public void RestartRun()
    {
        if (!Application.isPlaying || !initialized) return;
        ClearCheckpoints();
        health.RestoreFullHealth();
        timer.ResetTimer();
        WaterEventDirector director = WaterEventDirector.Active;
        // Calm-spawn mode always cleans up a finished/restarted run, even if
        // the old optional water-reset preference was unchecked.
        if (director != null && (resetWaterOnFullRestart || director.onlyDuringRun)) director.ResetHazards();
        // Fresh run: ships back where they were placed, at the right height for the water, and gates closed.
        ShipSailing.ResetAllShips();
        FollowOceanHeight.SnapAllNow();
        GateButton.ResetAllGates();
        RespawnAtStart();
        GrantGrace();
        timer.ObserveSpawn(spawnArea != null && spawnArea.Contains(player));
    }
    public void FinishRun()
    {
        if (!initialized || !timer.HasStarted) return;
        timer.RecordFinish();
        string result = RunTimer.Format(timer.LastFinishedSeconds);
        RestartRun();
        WaterAnnouncements.Post("Level complete! Time: " + result, 5f);
    }
    private void RespawnAtStart()
    {
        Vector3 position = startSpawn != null ? startSpawn.position : player.StartSpawnPosition;
        Quaternion rotation = startSpawn != null ? startSpawn.rotation : player.StartSpawnRotation;
        player.RespawnAt(position, rotation);
    }
    private void GrantGrace()
    {
        var waterContact = player.GetComponent<WaterContactRespawn>();
        if (waterContact != null) waterContact.GrantRespawnGrace(minimumRespawnGrace);
    }
    public void NotifyTeleport(PlayerMovement source)
    {
        if (source != player) return;
        hasPreviousCenter = false;
        suppressVolumesUntil = Time.time + 0.15f;
    }
}
