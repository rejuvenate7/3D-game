using UnityEngine;
using UnityEngine.InputSystem;

// Sea of Thieves style cannon: walk up, press E, and you are fired out of the barrel.
//
// Setup:
//  1. Add this to your cannon object.
//  2. Create an empty child at the barrel's mouth and drag it into Launch Point.
//     The player's feet appear there, and they fly along its BLUE arrow (forward).
//     Rotate that child to aim; the Scene view shows the flight path in orange.
//  3. Set Launch Speed, and drag in a Fire Sound (and optionally a smoke Particle System).
[DefaultExecutionOrder(100)] // After PlayerMovement, so the launch wins over a grapple on the same E press.
[DisallowMultipleComponent]
public class Cannon : MonoBehaviour
{
    [Header("Launch")]
    [Tooltip("Where the player is fired from (their feet). They fly along this object's blue (forward) arrow.")]
    public Transform launchPoint;
    [Tooltip("Launch speed in metres per second. The normal run speed is 10, the usual top speed is 45.")]
    [Min(1f)] public float launchSpeed = 50f;
    [Tooltip("Seconds before the cannon can be used again.")]
    [Min(0f)] public float cooldown = 1f;

    [Header("Interaction")]
    [Tooltip("How close the player must be to use the cannon, in metres.")]
    [Min(0.1f)] public float interactDistance = 3f;
    [Tooltip("Optional. Measure the distance from here instead of the cannon's pivot (for example the cannon's back end).")]
    public Transform interactPoint;
    public string promptText = "Press E to enter cannon";

    [Header("Effects")]
    public AudioClip fireSound;
    [Range(0f, 1f)] public float fireVolume = 1f;
    [Tooltip("Optional smoke/flash effect to play when firing.")]
    public ParticleSystem fireEffect;

    private PlayerMovement player;
    private CharacterController playerController;
    private AudioSource audioSource;
    private bool wasInRange;
    private float readyTime;

    private void Start()
    {
        FindPlayer();
        if (launchPoint == null)
            Debug.LogWarning("Cannon: assign a Launch Point (an empty child at the barrel's mouth). Using the cannon itself for now.", this);
        if (fireSound != null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0.5f; // Partly 3D: still loud for the player, quieter for distant ones.
            audioSource.maxDistance = 80f;
            fireSound.LoadAudioData();
        }
    }

    private void FindPlayer()
    {
        if (player != null) return;
        if (CheckpointManager.Instance != null) player = CheckpointManager.Instance.player;
        if (player == null) player = FindFirstObjectByType<PlayerMovement>();
        if (player != null) playerController = player.GetComponent<CharacterController>();
    }

    private bool PlayerInRange()
    {
        FindPlayer();
        if (player == null || !player.isActiveAndEnabled) return false;
        Vector3 from = interactPoint != null ? interactPoint.position : transform.position;
        Vector3 body = player.transform.position;
        float radius = 0f;
        if (playerController != null)
        {
            // Closest point on the player's body, so tall or low cannons both work.
            Vector3 center = player.transform.TransformPoint(playerController.center);
            float half = Mathf.Max(0f, playerController.height * 0.5f - playerController.radius);
            body = new Vector3(center.x, Mathf.Clamp(from.y, center.y - half, center.y + half), center.z);
            radius = playerController.radius;
        }
        return Vector3.Distance(from, body) - radius <= interactDistance;
    }

    private void Update()
    {
        bool inRange = PlayerInRange();
        if (inRange && !wasInRange && !string.IsNullOrEmpty(promptText)) WaterAnnouncements.Post(promptText, 2.5f);
        wasInRange = inRange;
        if (!inRange || Time.time < readyTime) return;
        // Only while the game has the mouse (same rule as the player's controls).
        if (Cursor.lockState != CursorLockMode.Locked) return;
        if (Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame) return;
        Fire();
    }

    [ContextMenu("Fire (Play mode)")]
    public void Fire()
    {
        FindPlayer();
        if (player == null) return;
        Transform from = launchPoint != null ? launchPoint : transform;
        player.Launch(from.position, from.forward * launchSpeed);
        readyTime = Time.time + cooldown;
        wasInRange = false; // Show the prompt again when they come back.
        if (audioSource != null && fireSound != null) audioSource.PlayOneShot(fireSound, fireVolume);
        if (fireEffect != null) { fireEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); fireEffect.Play(true); }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 from = interactPoint != null ? interactPoint.position : transform.position;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(from, interactDistance);

        // Predicted flight path (ignores air steering and obstacles).
        Transform launch = launchPoint != null ? launchPoint : transform;
        PlayerMovement p = player != null ? player : FindFirstObjectByType<PlayerMovement>();
        float g = p != null ? p.Gravity : -25f;
        Vector3 position = launch.position, velocity = launch.forward * launchSpeed;
        Gizmos.color = new Color(1f, 0.55f, 0f);
        const float step = 0.05f;
        for (int i = 0; i < 200; i++)
        {
            Vector3 next = position + velocity * step;
            velocity += Vector3.up * g * step;
            Gizmos.DrawLine(position, next);
            position = next;
        }
        Gizmos.DrawWireSphere(launch.position, 0.25f);
    }
}
