using UnityEngine;
using UnityEngine.InputSystem;

// Press E near the button to raise the gate.
// Uses a simple distance check from the player, so the size or scale of the
// button's colliders does not matter. Standing inside its trigger also still works.
public class GateButton : MonoBehaviour
{
    public Animator gateAnimator;
    public AudioSource gateSound;

    [Tooltip("How close the player must be to press the button, in metres (measured from the button to the player's body).")]
    [Min(0.1f)] public float interactDistance = 2.5f;
    [Tooltip("Animator trigger parameter that raises the gate.")]
    public string raiseTrigger = "Raise";
    [Tooltip("Off: the button works once. On: it can be pressed again.")]
    public bool allowRepeatPresses = false;
    [Tooltip("Show 'Press E to open the gate' when the player comes in range.")]
    public bool showPrompt = true;

    private Transform player;
    private CharacterController playerController;
    private bool playerInTrigger, wasInRange, opened, warnedMissingTrigger;

    // Every gate button, so a full restart can close all gates again.
    private static readonly System.Collections.Generic.List<GateButton> all = new System.Collections.Generic.List<GateButton>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { all.Clear(); }
    private void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    private void OnDisable() { all.Remove(this); }

    public static void ResetAllGates()
    {
        foreach (GateButton button in all) if (button != null) button.ResetGate();
    }

    // Gate back down (the Animator's starting state) and the button usable again.
    public void ResetGate()
    {
        opened = false; wasInRange = false;
        if (gateSound != null) gateSound.Stop();
        if (gateAnimator == null) return;
        if (!warnedMissingTrigger) gateAnimator.ResetTrigger(raiseTrigger);
        gateAnimator.Rebind();
        gateAnimator.Update(0f);
    }

    private void Start()
    {
        FindPlayer();
        if (gateAnimator == null)
            Debug.LogError("GateButton: assign the gate's Animator in the Gate Animator slot.", this);
        else if (gateAnimator.isActiveAndEnabled && !HasTrigger(gateAnimator, raiseTrigger))
        {
            warnedMissingTrigger = true;
            Debug.LogError("GateButton: the gate's Animator Controller has no Trigger parameter named '" + raiseTrigger +
                           "'. Add it in the Animator window (Parameters → + → Trigger).", this);
        }
    }

    private void FindPlayer()
    {
        if (player != null) return;
        if (CheckpointManager.Instance != null && CheckpointManager.Instance.player != null)
            player = CheckpointManager.Instance.player.transform;
        if (player == null)
        {
            PlayerMovement movement = FindFirstObjectByType<PlayerMovement>();
            if (movement != null) player = movement.transform;
        }
        if (player != null) playerController = player.GetComponent<CharacterController>();
    }

    private bool PlayerInRange()
    {
        if (playerInTrigger) return true;
        FindPlayer();
        if (player == null) return false;
        // Distance from the button to the closest point on the player's body, not just their feet.
        Vector3 closest = player.position;
        if (playerController != null)
        {
            Vector3 center = player.TransformPoint(playerController.center);
            float half = Mathf.Max(0f, playerController.height * 0.5f - playerController.radius);
            Vector3 bottom = center - Vector3.up * half, top = center + Vector3.up * half;
            float y = Mathf.Clamp(transform.position.y, bottom.y, top.y);
            closest = new Vector3(center.x, y, center.z);
            float distance = Vector3.Distance(transform.position, closest) - playerController.radius;
            return distance <= interactDistance;
        }
        return Vector3.Distance(transform.position, closest) <= interactDistance;
    }

    private void Update()
    {
        bool inRange = PlayerInRange() && (allowRepeatPresses || !opened);
        if (inRange && !wasInRange && showPrompt) WaterAnnouncements.Post(KeyBindings.Prompt("Press E to open the gate"), 2.5f);
        wasInRange = inRange;

        if (!inRange || !KeyBindings.WasPressed(GameAction.Interact)) return;
        if (gateAnimator == null) return;
        if (!warnedMissingTrigger) gateAnimator.SetTrigger(raiseTrigger);
        if (gateSound != null) gateSound.Play();
        opened = true;
    }

    private static bool HasTrigger(Animator animator, string name)
    {
        if (animator.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
            if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == name) return true;
        return false;
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("Player")) playerInTrigger = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player")) playerInTrigger = false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, interactDistance);
    }
}
