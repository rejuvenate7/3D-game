using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController), typeof(RopeTether))]
[DisallowMultipleComponent]
public class PlayerMovement : MonoBehaviour
{
    public enum MovementMode { Ground, Air, Slide, WallRun, Rail, Grapple, Ladder, FreeFly }

    [Header("References")]
    [SerializeField] private Camera playerCamera;
    [Tooltip("Solid level geometry, rails and hook colliders. Trigger volumes are ignored.")]
    [SerializeField] private LayerMask environmentMask = Physics.DefaultRaycastLayers;

    [Header("Movement")]
    [SerializeField, Min(0f)] private float moveSpeed = 10f;
    [SerializeField, Min(0f)] private float jumpHeight = 1.8f;
    [SerializeField] private float gravity = -25f;
    [SerializeField, Min(1f)] private float maximumSpeed = 45f;
    [SerializeField, Min(1f)] private float groundAcceleration = 65f;
    [SerializeField, Min(0f)] private float groundFriction = 8f;
    [SerializeField, Min(0f)] private float airAcceleration = 12f;

    [Header("Free fly cheat")]
    [SerializeField] private bool enableFreeFlyCheat = true;
    [SerializeField, Min(0.1f)] private float freeFlySpeed = 15f;
    [SerializeField, Min(1f)] private float freeFlyBoostMultiplier = 3f;
    public bool IsFreeFlying { get; private set; }
    private Vector3 freeFlyEntryPosition;
    private bool freeFlyEntryCrouched;

    [Header("Look")]
    [SerializeField, Min(0f)] private float mouseSensitivity = 0.1f;
    [SerializeField, Range(1f, 89f)] private float lookLimit = 85f;
    [SerializeField, Range(0f, 20f)] private float wallCameraTilt = 8f;

    [Header("Sliding")]
    [SerializeField, Min(0.8f)] private float slideHeight = 1.05f;
    [SerializeField, Min(1f)] private float slideStartSpeed = 12f;
    [SerializeField, Min(0f)] private float slideGravityMultiplier = 1.65f;
    [SerializeField, Min(0f)] private float slideFriction = 2f;
    [SerializeField, Min(0f)] private float slideSteering = 5f;

    [Header("Wall running")]
    [Tooltip("Only this material allows wall riding. If empty, only a material named Wall is allowed.")]
    [SerializeField] private Material wallRideMaterial;
    [SerializeField] private LayerMask wallMask = Physics.DefaultRaycastLayers;
    [SerializeField, Min(1f)] private float wallRunSpeed = 18f;
    [SerializeField, Min(0.1f)] private float wallCheckDistance = 0.9f;
    [SerializeField, Min(0.1f)] private float wallRunDuration = 2.5f;
    [SerializeField, Min(0f)] private float wallRunGravity = 4f;
    [SerializeField, Min(0f)] private float wallJumpUpSpeed = 9f;
    [Tooltip("Briefly preserve wall travel direction after exit before allowing air steering.")]
    [SerializeField, Min(0f)] private float wallExitControlDelay = 0.3f;

    [Header("Rail sliding")]
    [SerializeField, Min(1f)] private float railStartSpeed = 16f;
    [SerializeField, Min(1f)] private float railMaximumSpeed = 32f;
    [SerializeField, Min(0f)] private float railAcceleration = 6f;
    [SerializeField] private AudioSource railSlidingAudioSource;

    [Header("Grapple")]
    [SerializeField, Min(2f)] private float grappleRange = 70f;
    [SerializeField, Min(0f)] private float grappleAimRadius = 2.5f;
    [SerializeField, HideInInspector] private int grappleSettingsVersion;
    [SerializeField, Min(0.5f)] private float minimumRopeLength = 2f;
    [SerializeField, Min(0f)] private float swingAcceleration = 28f;
    [SerializeField, Min(0f)] private float grappleLaunchBoost = 6f;
    [Tooltip("min speed toward the hook immediately on attachment.")]
    [SerializeField, Min(0f)] private float grappleAttachPullSpeed = 12f;
    [Tooltip("target rope length as a fraction of the starting attachment distance.")]
    [SerializeField, Range(0.2f, 1f)] private float grappleLengthMultiplier = 0.65f;
    [Tooltip("auto pull speed until the shorter target length is reached.")]
    [SerializeField, Min(1f)] private float grappleRetractSpeed = 25f;

    [Header("Ladder top exit")]
    [Tooltip("Start looking for a landing this far before reaching the End Point, in metres along the ladder.")]
    [SerializeField, Min(0.02f)] private float ladderExitEarlyDistance = 0.45f;
    [Tooltip("Also try exiting when a ledge blocks climbing within this distance of the top.")]
    [SerializeField, Min(0.05f)] private float ladderExitBlockedTopDistance = 1.1f;
    [Tooltip("Extra horizontal search distance beyond the ladder's Exit Reach.")]
    [SerializeField, Min(0f)] private float ladderExitExtraReach = 0.75f;
    [Tooltip("Extra allowed floor height above the ladder's Maximum Exit Rise.")]
    [SerializeField, Min(0f)] private float ladderExitExtraRise = 0.4f;
    [Tooltip("Allowed landing drop below the End Point.")]
    [SerializeField, Min(0.1f)] private float ladderExitMaximumDrop = 1.5f;
    [Tooltip("Try lifting this much extra above the landing to clear a lip/parapet. Every segment is collision checked.")]
    [SerializeField, Min(0f)] private float ladderExitObstacleClearance = 1.2f;

    [Header("Respawn")]
    [Tooltip("Water deaths return here. Empty uses the player's initial scene position.")]
    [SerializeField] private Transform respawnPoint;

    [Header("Footsteps")]
    [SerializeField] private AudioSource footstepAudioSource;
    [SerializeField, Min(0.05f)] private float walkingStepInterval = 0.7f;
    [SerializeField, Min(0.05f)] private float runningStepInterval = 0.35f;

    [Header("Sound fading")]
    [Tooltip("Seconds for footstep and rail sounds to fade in when they start.")]
    [SerializeField, Min(0f)] private float soundFadeInTime = 0.08f;
    [Tooltip("Seconds for footstep and rail sounds to fade out when they stop, instead of cutting off.")]
    [SerializeField, Min(0f)] private float soundFadeOutTime = 0.2f;

    [Header("Jumping")]
    [Tooltip("Plays the landing thump.")]
    [SerializeField] private AudioSource jumpingAudioSource;
    [Tooltip("The landing thump only plays if the footstep sound has been silent at least this long, in seconds.")]
    [SerializeField, Min(0f)] private float footstepSilenceBeforeLanding = 0.2f;
    [Tooltip("The landing thump only plays after the player has moved at least this far since the last thump, in metres.")]
    [SerializeField, Min(0f)] private float minimumMoveBetweenLandings = 3f;
    [Tooltip("The landing thump only plays after being in the air at least this long, in seconds.")]
    [SerializeField, Min(0f)] private float minimumLandingAirTime = 0.3f;

    private float footstepTimer;
    // Raised by Launch() (cannons) so a big launch is not clamped to Maximum Speed. Cleared on landing.
    private float launchSpeedLimit;
    private float MaxSpeed => Mathf.Max(maximumSpeed, launchSpeedLimit);
    public float Gravity => gravity;
    private float footstepBaseVolume = 1f, railBaseVolume = 1f;
    private float airTime, footstepSilentTime, distanceSinceLanding;
    private Vector3 lastTrackedPosition;

    public MovementMode Mode { get; private set; } = MovementMode.Air;
    public float Speed => Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
    public bool CanGrapple => aimPoint != null;
    public bool IsGrappling => grapplePoint != null;
    public float RopeLength => ropeLength;

    private CharacterController controller;
    private RopeTether tether;
    private Vector3 velocity;
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private float pitch, cameraRoll;
    private Vector3 cameraStartLocal;
    private float standingHeight;
    private Vector3 standingCenter;
    private bool crouched, sliding, grounded;
    // A tap during a wall run (or its following airborne phase) survives until
    // the next landing. It does not force a crouch that would interrupt wall running.
    private bool wallSlideEligible, slideOnLandingQueued;
    private float slideTime, wallTime;
    private float wallCooldown, railCooldown, groundIgnoreTime, wallJumpGrace;
    private Vector3 wallNormal;
    private Vector3 wallTravelDirection;
    private float wallTravelSpeed;
    private float wallExitControlTimer;
    private int wallSide;
    private RailPath rail;
    private float railDistance, railDirection, railSpeed;
    private GrapplePoint aimPoint, grapplePoint;
    private Vector3 previousAnchor;
    private float ropeLength;
    private float targetRopeLength;
    private Vector2 moveInput;
    private bool jumpHeld, jumpPressed, slidePressed, grapplePressed;
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly Collider[] overlaps = new Collider[32];
    private enum LadderPhase { None, Climb, Lift, Across, Lower }
    private struct LadderCollisionPair { public Collider collider; public bool wasIgnored; }
    private readonly List<LadderCollisionPair> ladderIgnored = new List<LadderCollisionPair>();
    private ClimbableLadder activeLadder;
    private LadderPhase ladderPhase;
    private float ladderCooldown, ladderDistance, ladderSpeed, ladderExitTime, ladderExitBlockedTime, ladderExitTimeout;
    private float nextLadderExitProbe;
    private bool ladderNeedsInputRelease, ladderBlockedMessage;
    private Vector3 ladderOffset, ladderOutward, ladderExitLift, ladderExitAcross, ladderExitTarget;
    private struct LadderLandingCandidate { public Vector3 floor; public float score; }
    private readonly List<LadderLandingCandidate> ladderLandingCandidates = new List<LadderLandingCandidate>(160);
    private static readonly float[] LadderSearchAngles = { 0f, -25f, 25f, -50f, 50f, -80f, 80f, -110f, 110f, -145f, 145f, 180f };
    private const float SimulationStep = 1f / 120f;

    private Vector3 BodyAttachment => transform.position + Vector3.up * controller.height * 0.65f;
    private Vector3 WishDirection => transform.right * moveInput.x + transform.forward * moveInput.y;

    private void Awake()
    {
        UpgradeGrappleSettings();
        controller = GetComponent<CharacterController>();
        tether = GetComponent<RopeTether>();
        if(footstepAudioSource == null){
            footstepAudioSource = GetComponent<AudioSource>();
        }
        if (railSlidingAudioSource == null)
        {
            railSlidingAudioSource = gameObject.AddComponent<AudioSource>();
        }
        // Remember the volumes set in the Inspector; fades go between 0 and these.
        if (footstepAudioSource != null) footstepBaseVolume = footstepAudioSource.volume;
        if (railSlidingAudioSource != null) railBaseVolume = railSlidingAudioSource.volume;


        if (tether == null) tether = gameObject.AddComponent<RopeTether>();
        if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
        if (playerCamera == null || !playerCamera.transform.IsChildOf(transform))
        {
            enabled = false;
            return;
        }
        standingHeight = controller.height;
        standingCenter = controller.center;
        cameraStartLocal = playerCamera.transform.localPosition;
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        ResetLandingTracking();
        distanceSinceLanding = minimumMoveBetweenLandings; // The very first real landing may thump.
        if (transform.lossyScale != Vector3.one)
            Debug.LogWarning("Keep Player and its parents at scale (1,1,1).", this);
    }

    private void Start() { SetCursorLocked(true); }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.08f);
        if (dt <= 0f) return;
        bool controls = ReadInput();
        if (controls && (enableFreeFlyCheat || IsFreeFlying) && KeyBindings.WasPressed(GameAction.FreeCam))
            SetFreeFly(!IsFreeFlying);
        if (IsFreeFlying)
        {
            if (controls) MoveFreeFly(dt);
            else velocity = Vector3.zero;
            UpdateCamera(dt);
            return; // Skip gravity, collisions and normal parkour attachment logic.
        }
        aimPoint = controls ? FindGrapplePoint() : null;
        if (!controls && grapplePoint != null) EndGrapple();
        if (controls && grapplePoint != null && jumpPressed)
        {
            EndGrapple();
            jumpPressed = jumpHeld = false;
        }
        else if (controls && grapplePressed)
        {
            if (grapplePoint != null) EndGrapple();
            else if (aimPoint != null) BeginGrapple(aimPoint);
        }

        int steps = Mathf.Max(1, Mathf.CeilToInt(dt / SimulationStep));
        float step = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            Simulate(step);
            jumpPressed = slidePressed = false;
        }
        UpdateFootsteps(dt);
        UpdateRailAudio(dt);
        UpdateCamera(dt);
    }

    private void UpdateFootsteps(float dt){
        bool isWalking =
        grounded &&
        Mode == MovementMode.Ground &&
        moveInput.sqrMagnitude > 0.01f &&
        Speed > 0.1f;

        // How long the footsteps have been off (fading out counts as off); used by the landing thump.
        bool footstepsOn = isWalking && footstepAudioSource != null && footstepAudioSource.clip != null;
        if (footstepsOn) footstepSilentTime = 0f;
        else footstepSilentTime += dt;

        FadeLoop(footstepAudioSource, footstepBaseVolume, isWalking, dt);
    }

    private void UpdateRailAudio(float dt){
        bool isSlidingOnRail = Mode == MovementMode.Rail && rail != null;
        FadeLoop(railSlidingAudioSource, railBaseVolume, isSlidingOnRail, dt);
    }

    // Starts a looping sound at volume 0 and fades it up, and fades it down before
    // stopping it, so it never cuts in or out abruptly. If the sound is asked to play
    // again while it is still fading out, it fades back up without restarting the clip.
    private void FadeLoop(AudioSource source, float baseVolume, bool shouldPlay, float dt)
    {
        if (source == null || source.clip == null) return;
        if (shouldPlay)
        {
            if (!source.isPlaying)
            {
                source.loop = true;
                source.volume = 0f;
                source.Play();
            }
            source.volume = soundFadeInTime <= 0f ? baseVolume :
                Mathf.MoveTowards(source.volume, baseVolume, baseVolume / soundFadeInTime * dt);
        }
        else if (source.isPlaying)
        {
            source.volume = soundFadeOutTime <= 0f ? 0f :
                Mathf.MoveTowards(source.volume, 0f, baseVolume / soundFadeOutTime * dt);
            if (source.volume <= 0.0001f)
            {
                source.Stop();
                source.volume = baseVolume;
            }
        }
    }

    // Landing thump. Plays only when ALL of these are true:
    //  - the player just touched the ground after a real stretch in the air,
    //  - the footstep sound is not playing and has been quiet for a moment,
    //  - the player has moved far enough since the last thump.
    // Walking over small objects keeps the footsteps going, so it stays quiet.
    private void UpdateLandingSound(bool wasGrounded, float dt)
    {
        distanceSinceLanding += Vector3.Distance(transform.position, lastTrackedPosition);
        lastTrackedPosition = transform.position;
        if (grounded)
        {
            bool footstepsQuiet = footstepSilentTime >= footstepSilenceBeforeLanding;
            if (!wasGrounded && jumpingAudioSource != null && footstepsQuiet &&
                airTime >= minimumLandingAirTime &&
                distanceSinceLanding >= minimumMoveBetweenLandings)
            {
                // PlayOneShot lets a thump finish even if another one starts.
                if (jumpingAudioSource.clip != null) jumpingAudioSource.PlayOneShot(jumpingAudioSource.clip);
                distanceSinceLanding = 0f;
            }
            airTime = 0f;
            return;
        }
        bool attached = Mode == MovementMode.Ladder || Mode == MovementMode.Rail ||
                        Mode == MovementMode.WallRun || Mode == MovementMode.Grapple;
        if (attached) { airTime = 0f; return; }
        airTime += dt;
    }

    // Call after a teleport so the jump in position is not counted as movement.
    private void ResetLandingTracking()
    {
        airTime = 0f;
        lastTrackedPosition = transform.position;
    }


    private void SetFreeFly(bool enabled, bool forceExit = false)
    {
        if (controller == null || IsFreeFlying == enabled) return;
        if (enabled)
        {
            if (!controller.enabled) return;
            freeFlyEntryPosition = transform.position;
            freeFlyEntryCrouched = crouched;
            // Restore ladder collision pairs before disabling the controller.
            StopLadder();
            EndGrapple();
            rail = null; aimPoint = null;
            sliding = grounded = false;
            ClearLandingSlide();
            controller.enabled = false;
            SetCrouched(false);
            IsFreeFlying = true;
            Mode = MovementMode.FreeFly;
        }
        else
        {
            // Do not re-enable a standing capsule inside a wall after noclipping.
            if (!CanStand())
            {
                if (!forceExit)
                {
                    WaterAnnouncements.Post("Move into open space, then press " + KeyBindings.KeyName(GameAction.FreeCam) + " to stop flying", 3f);
                    return;
                }
                // Component shutdown: restore the original pose/height if the
                // current flight location cannot contain the standing controller.
                transform.position = freeFlyEntryPosition;
                SetCrouched(freeFlyEntryCrouched);
            }
            IsFreeFlying = false;
            controller.enabled = true;
            Mode = MovementMode.Air;
            grounded = false;
            groundIgnoreTime = 0.05f;
            wallCooldown = railCooldown = 0.2f;
            GetComponent<WaterContactRespawn>()?.GrantRespawnGrace(0.2f);
        }
        velocity = Vector3.zero;
        wallTime = wallJumpGrace = wallExitControlTimer = 0f;
        jumpHeld = jumpPressed = slidePressed = grapplePressed = false;
        ResetLandingTracking();
        GetComponent<WaterContactRespawn>()?.ResetContactHistory();
        CheckpointManager.Instance?.NotifyTeleport(this);
    }
    private void MoveFreeFly(float dt)
    {
        // Up = Jump key, down = Slide key (or Ctrl), faster = Free Cam Boost key.
        Keyboard keyboard = Keyboard.current;
        bool ctrl = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
        float vertical = (KeyBindings.IsPressed(GameAction.Jump) ? 1f : 0f) -
            ((KeyBindings.IsPressed(GameAction.Slide) || ctrl) ? 1f : 0f);
        Vector3 input = playerCamera.transform.forward * moveInput.y + playerCamera.transform.right * moveInput.x +
                        Vector3.up * vertical;
        bool boost = KeyBindings.IsPressed(GameAction.FreeCamBoost);
        float speed = Mathf.Max(0.1f, freeFlySpeed) * (boost ? Mathf.Max(1f, freeFlyBoostMultiplier) : 1f);
        velocity = Vector3.ClampMagnitude(input, 1f) * speed;
        transform.position += velocity * dt;
    }

    private bool ReadInput()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        moveInput = Vector2.zero;
        jumpHeld = jumpPressed = slidePressed = grapplePressed = false;
        bool controls = Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
        // Esc is handled by the pause menu. Clicking back into the game re-locks the cursor.
        if (!controls && Application.isFocused && mouse != null && mouse.leftButton.wasPressedThisFrame)
            SetCursorLocked(true);
        if (!controls)
        {
            ClearLandingSlide();
            return false;
        }
        if (mouse != null)
        {
            Vector2 look = mouse.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -lookLimit, lookLimit);
            playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, cameraRoll);
        }
        if (keyboard != null)
        {
            moveInput = Vector2.ClampMagnitude(new Vector2(
                (KeyBindings.IsPressed(GameAction.MoveRight) ? 1f : 0f) - (KeyBindings.IsPressed(GameAction.MoveLeft) ? 1f : 0f),
                (KeyBindings.IsPressed(GameAction.MoveForward) ? 1f : 0f) - (KeyBindings.IsPressed(GameAction.MoveBack) ? 1f : 0f)), 1f);
            jumpHeld = KeyBindings.IsPressed(GameAction.Jump);
            jumpPressed = KeyBindings.WasPressed(GameAction.Jump);
            slidePressed = KeyBindings.WasPressed(GameAction.Slide);
            grapplePressed = KeyBindings.WasPressed(GameAction.Interact);
        }
        return true;
    }

    private void Simulate(float dt)
    {
        wallCooldown = Mathf.Max(0f, wallCooldown - dt);
        railCooldown = Mathf.Max(0f, railCooldown - dt);
        groundIgnoreTime = Mathf.Max(0f, groundIgnoreTime - dt);
        wallJumpGrace = Mathf.Max(0f, wallJumpGrace - dt);
        wallExitControlTimer = Mathf.Max(0f, wallExitControlTimer - dt);
        bool wasGrounded = grounded;
        grounded = ProbeGround(out RaycastHit ground) && groundIgnoreTime <= 0f &&
                   Vector3.Dot(velocity, ground.normal) <= 1f;

        UpdateLandingSound(wasGrounded, dt);
        if (grounded) { wallTime = 0f; wallJumpGrace = 0f; wallExitControlTimer = 0f; launchSpeedLimit = 0f; }
        if (Mode == MovementMode.Ladder || Mode == MovementMode.Rail || Mode == MovementMode.Grapple ||
            Mode == MovementMode.WallRun) launchSpeedLimit = 0f;

        // Pressing slide while airborne (after a jump, grapple, rail, cannon or wall run) queues a slide
        // that starts the moment you land, keeping your speed. Checked here so it also works mid-grapple.
        if (slidePressed && !grounded && Mode != MovementMode.Ladder) slideOnLandingQueued = true;

        ladderCooldown = Mathf.Max(0f, ladderCooldown - dt);
        if (SimulateLadder(dt)) return;

        if (Mode == MovementMode.Grapple &&
            (grapplePoint == null || !grapplePoint.isActiveAndEnabled)) EndGrapple();
        if (grapplePoint != null)
        {
            SimulateGrapple(dt);
            return;
        }
        if (rail != null)
        {
            if (!rail.isActiveAndEnabled) ExitRail();
            else { SimulateRail(dt); return; }
        }
        if (railCooldown <= 0f && velocity.y <= 2f && TryEnterRail())
        {
            SimulateRail(dt);
            return;
        }


        if (sliding && (!grounded || slidePressed)) sliding = false;
        else if ((slidePressed || slideOnLandingQueued) && grounded)
        {
            sliding = true;
            slideTime = 0f;
            SetCrouched(true);
            Vector3 direction = Vector3.ProjectOnPlane(velocity, ground.normal);
            if (direction.sqrMagnitude < 1f) direction = Vector3.ProjectOnPlane(transform.forward, ground.normal);
            velocity = direction.normalized * Mathf.Max(direction.magnitude, slideStartSpeed);
        }
        // Consume once. Holding C cannot repeatedly restart/boost the slide.
        if (grounded) ClearLandingSlide();
        if (!sliding && crouched && CanStand()) SetCrouched(false);

        if (jumpPressed && !grounded && wallJumpGrace > 0f)
        {
            ExitWall(true);
            wallJumpGrace = 0f;
            groundIgnoreTime = 0.15f;
        }

        RaycastHit wall = default;
        bool wantsWall = !grounded && !crouched && jumpHeld && wallCooldown <= 0f &&
                         wallTime < wallRunDuration && TryFindWall(out wall);
        if (wantsWall)
        {
            SimulateWall(dt, wall.normal);
            return;
        }
        if (Mode == MovementMode.WallRun) ExitWall(false);

        if (grounded && jumpPressed && (!crouched || CanStand()))
        {
            sliding = false;
            SetCrouched(false);
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

            grounded = false;
            groundIgnoreTime = 0.15f;
        }

        if (sliding)
        {
            Mode = MovementMode.Slide;
            slideTime += dt;
            velocity = Vector3.ProjectOnPlane(velocity, ground.normal);
            Vector3 slopeGravity = Vector3.ProjectOnPlane(Vector3.up * gravity, ground.normal);
            velocity += slopeGravity * (slideGravityMultiplier * dt);

            Vector3 steering = Vector3.ProjectOnPlane(WishDirection, ground.normal);
            if (velocity.sqrMagnitude > 0.1f)
                steering = Vector3.ProjectOnPlane(steering, velocity.normalized);
            velocity += steering * (slideSteering * dt);
            velocity = Vector3.MoveTowards(velocity, Vector3.zero, slideFriction * dt);

            velocity = Vector3.ClampMagnitude(velocity, MaxSpeed);
            MoveBody(velocity * dt + Vector3.down * (3f * dt));
            if (slideTime > 0.35f && velocity.magnitude < 3f) sliding = false;
            return;
        }

        Mode = grounded ? MovementMode.Ground : MovementMode.Air;
        if (grounded)
        {
            velocity = Vector3.ProjectOnPlane(velocity, ground.normal);

            velocity = Vector3.MoveTowards(velocity, Vector3.zero, groundFriction * dt);
            Vector3 wish = Vector3.ProjectOnPlane(WishDirection, ground.normal).normalized;
            Accelerate(wish, (crouched ? moveSpeed * 0.45f : moveSpeed) * moveInput.magnitude,
                       groundAcceleration, dt);
        }
        else
        {
            if (wallExitControlTimer <= 0f)
                Accelerate(WishDirection.normalized, moveSpeed * moveInput.magnitude, airAcceleration, dt);
            velocity += Vector3.up * gravity * dt;
        }
        velocity = Vector3.ClampMagnitude(velocity, MaxSpeed);

        MoveBody(velocity * dt + (grounded ? Vector3.down * (3f * dt) : Vector3.zero));
    }

    private Vector3 LadderFeetOffset => transform.TransformPoint(controller.center) - transform.position -
                                        Vector3.up * (controller.height * 0.5f);
    private Vector3 LadderFeet => transform.position + LadderFeetOffset;

    private bool SimulateLadder(float dt)
    {
        if (Mathf.Abs(moveInput.y) < 0.1f) ladderNeedsInputRelease = false;
        if (activeLadder == null && ladderPhase != LadderPhase.None) StopLadder();
        if (grapplePoint != null)
        {
            if (activeLadder == null) return false;
            Vector3 grappleVelocity = velocity;
            if (TryDetachLadder(false)) { velocity = grappleVelocity; return false; }
            EndGrapple();
        }
        if (activeLadder != null && (!activeLadder.isActiveAndEnabled || !activeLadder.TryGetPath(out _)))
        { StopLadder(); return false; }
        if (activeLadder == null)
        {
            if (ladderNeedsInputRelease || ladderCooldown > 0f || Mathf.Abs(moveInput.y) < 0.1f || jumpPressed ||
                (crouched && !CanStand())) return false;
            ClimbableLadder best = null;
            ClimbableLadder.Path bestPath = default;
            float bestDistance = 0f, nearest = float.PositiveInfinity;
            foreach (ClimbableLadder ladder in ClimbableLadder.Active)
            {
                if (ladder == null || !ladder.isActiveAndEnabled ||
                    !ladder.CanGrab(controller, transform.forward, moveInput.y, out var path, out float distance)) continue;
                float score = (LadderFeet - path.Point(distance)).sqrMagnitude;
                if (score >= nearest) continue;
                nearest = score; best = ladder; bestPath = path; bestDistance = distance;
            }
            if (best == null) return false;
            ClearLandingSlide();
            activeLadder = best;
            rail = null; aimPoint = null; sliding = false;
            SetCrouched(false);
            ladderDistance = bestDistance;
            // Capture the current offset: no snap toward a box center or camera-facing direction.
            Vector3 offset = LadderFeet - bestPath.Point(ladderDistance);
            ladderOffset = best.StoreOffset(offset);
            ladderOutward = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            if (ladderOutward.sqrMagnitude < 0.01f)
                ladderOutward = -Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            ladderSpeed = 0f; ladderPhase = LadderPhase.Climb;
            ladderBlockedMessage = false; nextLadderExitProbe = 0f;
            velocity = Vector3.zero;
            wallTime = wallJumpGrace = wallExitControlTimer = 0f;
            IgnoreLadderColliders();
        }

        Mode = MovementMode.Ladder;
        grounded = false;
        if (jumpPressed)
        {
            if (TryDetachLadder(true)) return false;
            return true;
        }
        if (ladderPhase != LadderPhase.Climb)
        {
            StepLadderExit(dt);
            return true;
        }
        if (!activeLadder.TryGetPath(out var livePath)) { StopLadder(); return false; }
        ladderDistance = Mathf.Clamp(ladderDistance, 0f, livePath.length);
        float requested = moveInput.y * Mathf.Max(0.1f, activeLadder.climbSpeed);
        ladderSpeed = Mathf.MoveTowards(ladderSpeed, requested, Mathf.Max(0.1f, activeLadder.acceleration) * dt);
        float nextDistance = Mathf.Clamp(ladderDistance + ladderSpeed * dt, 0f, livePath.length);
        Vector3 offsetWorld = activeLadder.RestoreOffset(ladderOffset);
        Vector3 target = livePath.Point(nextDistance) + offsetWorld - LadderFeetOffset;
        MoveLadderWithCollision(target - transform.position);
        ladderDistance = livePath.Distance(LadderFeet - offsetWorld);
        velocity = Vector3.zero;
        bool climbBlocked = Vector3.Distance(transform.position, target) > 0.08f;
        if (climbBlocked)
        {
            ladderSpeed = 0f;
            ShowLadderBlocked("Level geometry is blocking this ladder path");
        }
        float remainingToTop = livePath.length - ladderDistance;
        bool nearExit = remainingToTop <= Mathf.Max(0.02f, ladderExitEarlyDistance) ||
                        (climbBlocked && remainingToTop <= Mathf.Max(0.05f, ladderExitBlockedTopDistance));
        if (moveInput.y > 0.1f && nearExit && Time.time >= nextLadderExitProbe)
        {
            nextLadderExitProbe = Time.time + 0.25f;
            if (!TryBeginObjectLadderExit(livePath))
                ShowLadderBlocked("No clear landing at ladder top — S to descend or Space to jump off");
        }
        else if (moveInput.y < -0.1f && ladderDistance <= 0.02f)
        {
            if (TryDetachLadder(false)) return false;
        }
        return true;
    }

    // Ladder messages are no longer shown on screen.
    private void ShowLadderBlocked(string message)
    {
        ladderBlockedMessage = true;
    }

    private void IgnoreLadderColliders()
    {
        ladderIgnored.Clear();
        foreach (Collider collider in activeLadder.GetModelColliders()) AddIgnoredLadderCollider(collider);
        if (activeLadder.additionalLadderColliders != null)
            foreach (Collider collider in activeLadder.additionalLadderColliders) AddIgnoredLadderCollider(collider);
    }
    private void AddIgnoredLadderCollider(Collider collider)
    {
        if (collider == null || collider == controller || collider.isTrigger || !collider.enabled ||
            !collider.gameObject.activeInHierarchy || collider.transform.IsChildOf(transform)) return;
        foreach (var pair in ladderIgnored) if (pair.collider == collider) return;
        bool ignored = Physics.GetIgnoreCollision(controller, collider);
        ladderIgnored.Add(new LadderCollisionPair { collider = collider, wasIgnored = ignored });
        if (!ignored) Physics.IgnoreCollision(controller, collider, true);
    }
    private void RestoreLadderColliders()
    {
        if (controller != null)
            foreach (var pair in ladderIgnored)
                if (pair.collider != null && pair.collider.enabled && pair.collider.gameObject.activeInHierarchy &&
                    controller.enabled && gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(controller, pair.collider, pair.wasIgnored);
        ladderIgnored.Clear();
    }
    private bool IgnoreLadderQueryCollider(Collider collider, bool includeLadder)
    {
        if (collider == null || collider.transform.IsChildOf(transform)) return true;
        return !includeLadder && activeLadder != null && activeLadder.IsOwnCollider(collider);
    }
    private void LadderCapsule(Vector3 root, out Vector3 bottom, out Vector3 top, out float radius)
    {
        radius = Mathf.Max(0.05f, controller.radius - Mathf.Min(0.025f, controller.skinWidth * 0.25f));
        Vector3 center = root + standingCenter;
        float half = Mathf.Max(0f, standingHeight * 0.5f - radius);
        bottom = center - Vector3.up * half; top = center + Vector3.up * half;
    }
    private bool LadderPoseClear(Vector3 root, bool includeLadder)
    {
        LadderCapsule(root, out Vector3 bottom, out Vector3 top, out float radius);
        Collider[] found = Physics.OverlapCapsule(bottom, top, radius, environmentMask, QueryTriggerInteraction.Ignore);
        foreach (Collider collider in found)
            if (!IgnoreLadderQueryCollider(collider, includeLadder)) return false;
        return true;
    }
    private bool LadderSegmentClear(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.001f) return LadderPoseClear(to, false);
        LadderCapsule(from, out Vector3 bottom, out Vector3 top, out float radius);
        RaycastHit[] found = Physics.CapsuleCastAll(bottom, top, radius, delta / length, length,
                                                   environmentMask, QueryTriggerInteraction.Ignore);
        foreach (var hit in found)
            if (!IgnoreLadderQueryCollider(hit.collider, false) && hit.distance < length - 0.01f) return false;
        return LadderPoseClear(to, false);
    }
    private void MoveLadderWithCollision(Vector3 delta)
    {
        if (delta.sqrMagnitude < 0.00000001f) return;
        // Controller stays enabled: only this ladder's own rungs are ignored, never the whole world.
        controller.Move(delta);
    }

    private bool TryLadderSupport(Vector3 horizontalPoint, float expectedFloor, float above, out RaycastHit support)
    {
        support = default;
        Vector3 origin = horizontalPoint; origin.y = expectedFloor + above;
        RaycastHit[] found = Physics.RaycastAll(origin, Vector3.down, above + Mathf.Max(1.1f, ladderExitMaximumDrop + 0.2f), environmentMask, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        foreach (var hit in found)
        {
            if (IgnoreLadderQueryCollider(hit.collider, false) || hit.distance >= nearest ||
                hit.normal.y < Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad)) continue;
            nearest = hit.distance; support = hit;
        }
        return nearest < float.PositiveInfinity;
    }
    private bool TryBeginObjectLadderExit(ClimbableLadder.Path path)
    {
        float allowedRise = Mathf.Max(0.1f, activeLadder.maximumExitRise) + Mathf.Max(0f, ladderExitExtraRise);
        float allowedDrop = Mathf.Max(0.1f, ladderExitMaximumDrop);
        float reach = Mathf.Max(0.5f, activeLadder.exitReach) + Mathf.Max(0f, ladderExitExtraReach);
        // An authored marker is preferred, but still needs a nearby floor, a
        // standing-sized landing and a clear route. Never teleport to it blindly.
        if (activeLadder.topExitPoint != null)
        {
            Vector3 marker = activeLadder.topExitPoint.position;
            if (Vector3.ProjectOnPlane(marker - transform.position, Vector3.up).magnitude <= reach + controller.radius &&
                TryLadderSupport(marker, path.top.y, allowedRise + 0.25f, out var markerFloor) &&
                IsLadderLandingHeight(markerFloor.point, path.top.y, allowedRise, allowedDrop) &&
                TryPrepareLadderExit(markerFloor.point)) return true;
        }
        Vector3 preferred = Vector3.ProjectOnPlane(-ladderOutward, Vector3.up).normalized;
        if (preferred.sqrMagnitude < 0.01f) preferred = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (preferred.sqrMagnitude < 0.01f) preferred = Vector3.forward;
        ladderLandingCandidates.Clear();
        float first = Mathf.Max(0.25f, controller.radius + 0.1f);
        foreach (float angle in LadderSearchAngles)
        {
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * preferred;
            // Include the far boundary even when Reach is not a multiple of 0.3.
            for (float distance = first; distance <= reach + 0.299f; distance += 0.3f)
            {
                float actualDistance = Mathf.Min(distance, reach);
                Vector3 probe = LadderFeet + direction * actualDistance;
                if (TryLadderSupport(probe, path.top.y, allowedRise + 0.25f, out var floor) &&
                    IsLadderLandingHeight(floor.point, path.top.y, allowedRise, allowedDrop))
                {
                    ladderLandingCandidates.Add(new LadderLandingCandidate {
                        floor = floor.point,
                        score = (floor.point - LadderFeet).sqrMagnitude + Mathf.Abs(angle) * 0.008f
                    });
                }
                if (actualDistance >= reach) break;
            }
        }
        ladderLandingCandidates.Sort(CompareLadderLandings);
        foreach (LadderLandingCandidate candidate in ladderLandingCandidates)
            if (TryPrepareLadderExit(candidate.floor)) return true;
        return false;
    }
    private static int CompareLadderLandings(LadderLandingCandidate a, LadderLandingCandidate b) => a.score.CompareTo(b.score);
    private static bool IsLadderLandingHeight(Vector3 floor, float top, float rise, float drop) =>
        floor.y >= top - drop && floor.y <= top + rise;

    private bool LadderLandingHasSupport(Vector3 floor)
    {
        // Center plus at least two footprint samples. This tolerates an edge or
        // uneven stone floor without treating a single isolated point as a platform.
        float spread = Mathf.Max(0.08f, controller.radius * 0.65f);
        int supported = 0;
        for (int i = 0; i < 4; i++)
        {
            Vector3 offset = i == 0 ? Vector3.right : i == 1 ? Vector3.left : i == 2 ? Vector3.forward : Vector3.back;
            if (TryLadderSupport(floor + offset * spread, floor.y, 0.3f, out var hit) &&
                Mathf.Abs(hit.point.y - floor.y) <= Mathf.Max(0.2f, controller.stepOffset)) supported++;
        }
        return supported >= 2;
    }
    private bool TryPrepareLadderExit(Vector3 floor)
    {
        if (!LadderLandingHasSupport(floor)) return false;
        float clearance = Mathf.Max(activeLadder.topClearance, controller.skinWidth + 0.04f);
        Vector3 target = floor - LadderFeetOffset + Vector3.up * clearance;
        if (!LadderPoseClear(target, true)) return false;
        float extraLimit = Mathf.Max(0f, ladderExitObstacleClearance);
        // Try the lowest clear route first. If it catches the platform lip,
        // progressively raise the crossing rather than rejecting the platform.
        for (float extra = 0f; extra <= extraLimit + 0.199f; extra += 0.2f)
        {
            float liftExtra = Mathf.Min(extra, extraLimit);
            Vector3 lifted = transform.position;
            lifted.y = Mathf.Max(lifted.y, target.y + 0.05f) + liftExtra;
            Vector3 across = target; across.y = lifted.y;
            if (LadderSegmentClear(transform.position, lifted) && LadderSegmentClear(lifted, across) &&
                LadderSegmentClear(across, target))
            {
                ladderExitLift = lifted; ladderExitAcross = across; ladderExitTarget = target;
                ladderPhase = LadderPhase.Lift;
                ladderExitTime = ladderExitBlockedTime = 0f;
                ladderExitTimeout = 1f + (Vector3.Distance(transform.position, lifted) + Vector3.Distance(lifted, across) +
                                        Vector3.Distance(across, target)) / Mathf.Max(0.1f, activeLadder.topExitSpeed);
                return true;
            }
            if (liftExtra >= extraLimit) break;
        }
        return false;
    }
    private void StepLadderExit(float dt)
    {
        Vector3 target = ladderPhase == LadderPhase.Lift ? ladderExitLift :
                          ladderPhase == LadderPhase.Across ? ladderExitAcross : ladderExitTarget;
        Vector3 before = transform.position;
        Vector3 desired = Vector3.MoveTowards(before, target, Mathf.Max(0.1f, activeLadder.topExitSpeed) * dt);
        MoveLadderWithCollision(desired - before);
        ladderExitTime += dt;
        if ((transform.position - target).sqrMagnitude < 0.0004f)
        {
            if (ladderPhase == LadderPhase.Lift) ladderPhase = LadderPhase.Across;
            else if (ladderPhase == LadderPhase.Across) ladderPhase = LadderPhase.Lower;
            else if (TryDetachLadder(false)) return;
        }
        if ((transform.position - before).sqrMagnitude < 0.0000001f && (desired - before).sqrMagnitude > 0.000001f)
            ladderExitBlockedTime += dt;
        else ladderExitBlockedTime = 0f;
        if (ladderExitBlockedTime > 0.25f || ladderExitTime > ladderExitTimeout)
        {
            // A moving obstruction appeared. Release at the current safe position if possible.
            // Never pull a partially completed exit back across the platform to its old offset.
            if (TryDetachLadder(false)) return;
            if (activeLadder.TryGetPath(out var path))
            {
                ladderDistance = path.Distance(LadderFeet);
                ladderOffset = activeLadder.StoreOffset(LadderFeet - path.Point(ladderDistance));
            }
            ladderPhase = LadderPhase.Climb;
            ladderSpeed = 0f;
            ShowLadderBlocked("Ladder landing became blocked — S to descend or Space to jump off");
        }
    }
    private bool TryDetachLadder(bool jump)
    {
        if (activeLadder == null) { StopLadder(); return true; }
        float away = activeLadder.jumpAwaySpeed, up = activeLadder.jumpUpSpeed;
        Vector3 outward = ladderOutward;
        if (!LadderPoseClear(transform.position, true))
        {
            bool cleared = false;
            for (float distance = 0.15f; distance <= 1.5f; distance += 0.15f)
            {
                Vector3 candidate = transform.position + outward * distance;
                if (!LadderPoseClear(candidate, true) || !LadderSegmentClear(transform.position, candidate)) continue;
                MoveLadderWithCollision(candidate - transform.position);
                cleared = LadderPoseClear(transform.position, true);
                if (cleared) break;
            }
            if (!cleared) { ShowLadderBlocked("No clear ladder release space — move up or down first"); return false; }
        }
        StopLadder();
        velocity = jump ? outward * away + Vector3.up * up : Vector3.zero;
        groundIgnoreTime = jump ? 0.15f : 0f;
        return true;
    }
    private void StopLadder()
    {
        RestoreLadderColliders();
        activeLadder = null; ladderPhase = LadderPhase.None; ladderSpeed = 0f;
        ladderNeedsInputRelease = true; ladderCooldown = 0.4f;
        wallCooldown = railCooldown = 0.4f;
        Mode = MovementMode.Air;
    }

    private void ClearLandingSlide()
    {
        slideOnLandingQueued = false;
        wallSlideEligible = false;
    }

    private void Accelerate(Vector3 direction, float desiredSpeed, float acceleration, float dt)
    {

        float missing = desiredSpeed - Vector3.Dot(velocity, direction);
        if (missing > 0f) velocity += direction * Mathf.Min(missing, acceleration * dt);
    }

    private bool ProbeGround(out RaycastHit hit)
    {
        float radius = controller.radius * 0.85f;
        Vector3 origin = transform.position + Vector3.up * (radius + 0.12f);
        return Cast(origin, radius, Vector3.down, 0.25f, environmentMask, out hit) &&
               hit.normal.y >= Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
    }

    private bool TryFindWall(out RaycastHit wall)
    {
        Vector3 origin = transform.position + Vector3.up * (standingHeight * 0.6f);

        if (Mode == MovementMode.WallRun &&
            Cast(origin, 0.15f, -wallNormal, wallCheckDistance, wallMask, out wall) &&
            Mathf.Abs(wall.normal.y) < 0.2f && IsWallRideSurface(wall)) return true;
        bool left = Cast(origin, 0.15f, -transform.right, wallCheckDistance, wallMask, out RaycastHit l);
        bool right = Cast(origin, 0.15f, transform.right, wallCheckDistance, wallMask, out RaycastHit r);
        left &= Mathf.Abs(l.normal.y) < 0.2f && IsWallRideSurface(l);
        right &= Mathf.Abs(r.normal.y) < 0.2f && IsWallRideSurface(r);
        wall = left && (!right || l.distance < r.distance) ? l : r;
        wallSide = left && (!right || l.distance < r.distance) ? -1 : 1;
        return left || right;
    }

    private bool IsWallRideMaterial(Material material)
    {
        if (material == null) return false;
        if (wallRideMaterial != null && material == wallRideMaterial) return true;
        string expected = wallRideMaterial != null ? wallRideMaterial.name : "Wall";
        // sharedMaterials avoids creating material instances. Also accept Unity's
        // instance suffix if another script already instantiated this material.
        return string.Equals(material.name, expected, System.StringComparison.Ordinal) ||
               string.Equals(material.name, expected + " (Instance)", System.StringComparison.Ordinal);
    }
    private bool IsWallRideSurface(RaycastHit hit)
    {
        if (hit.collider == null) return false;
        Renderer renderer = hit.collider.GetComponent<Renderer>();
        if (renderer == null) renderer = hit.collider.GetComponentInParent<Renderer>();
        if (renderer == null)
        {
            // A parent collider can represent one visual child. Never choose an
            // arbitrary material from a group containing several unrelated meshes.
            Renderer[] children = hit.collider.GetComponentsInChildren<Renderer>();
            if (children.Length == 1) renderer = children[0];
        }
        if (renderer == null) return false;
        Material[] materials = renderer.sharedMaterials;
        if (materials.Length == 0) return false;
        if (materials.Length == 1) return IsWallRideMaterial(materials[0]);
        bool allAllowed = true, anyAllowed = false;
        foreach (Material material in materials)
        {
            bool allowed = IsWallRideMaterial(material);
            allAllowed &= allowed; anyAllowed |= allowed;
        }
        if (allAllowed) return true;
        if (!anyAllowed) return false;
        // Mixed-material objects: only allow the face actually touched, when
        // its MeshCollider and render mesh share the same triangle layout.
        MeshCollider meshCollider = hit.collider as MeshCollider;
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        if (meshCollider == null || meshCollider.sharedMesh == null || filter == null ||
            filter.sharedMesh != meshCollider.sharedMesh || meshCollider.convex) return false;
        Mesh mesh = meshCollider.sharedMesh;
        int triangle = hit.triangleIndex;
        if (triangle < 0)
        {
            Ray ray = new Ray(hit.point + hit.normal * 0.1f, -hit.normal);
            if (!meshCollider.Raycast(ray, out RaycastHit precise, 0.3f)) return false;
            triangle = precise.triangleIndex;
        }
        if (triangle < 0) return false;
        long firstTriangle = 0;
        for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
        {
            if (mesh.GetTopology(submesh) != MeshTopology.Triangles) return false;
            long triangleCount = (long)mesh.GetIndexCount(submesh) / 3;
            if (triangle < firstTriangle + triangleCount)
                return IsWallRideMaterial(materials[Mathf.Min(submesh, materials.Length - 1)]);
            firstTriangle += triangleCount;
        }
        return false;
    }

    private void SimulateWall(float dt, Vector3 normal)
    {
        bool entering = Mode != MovementMode.WallRun;
        Mode = MovementMode.WallRun;
        wallSlideEligible = true;
        // Handle C pressed on the exact simulation step the wall run starts.
        if (slidePressed) slideOnLandingQueued = true;
        wallTime += dt;
        wallJumpGrace = 0.2f;
        wallNormal = normal;

        Vector3 along = Vector3.Cross(normal, Vector3.up).normalized;
        Vector3 reference = velocity.sqrMagnitude > 1f ? velocity : transform.forward;

        if (Vector3.Dot(along, reference) < 0f) along = -along;

        float speed = Mathf.Max(wallRunSpeed, Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude);
        float y = entering ? Mathf.Clamp(velocity.y, -1f, 2f) : velocity.y;

        y = Mathf.Max(y - wallRunGravity * dt, -3f);
        velocity = along * Mathf.Min(speed, maximumSpeed) + Vector3.up * y;
        wallTravelDirection = along;
        wallTravelSpeed = Mathf.Min(speed, maximumSpeed);

        MoveBody(velocity * dt - normal * (4f * dt));
    }

    private void ExitWall(bool jump)
    {
        velocity = wallTravelDirection * wallTravelSpeed + Vector3.up * (jump ? wallJumpUpSpeed : velocity.y);
        wallExitControlTimer = wallExitControlDelay;
        wallCooldown = jump ? 0.25f : 0.15f;
        Mode = MovementMode.Air;
    }

    private bool TryEnterRail()
    {
        RailPath best = null;
        float bestError = float.PositiveInfinity;
        float distance = 0f;
        foreach (RailPath candidate in RailPath.Active)
        {
            if (candidate == null || !candidate.isActiveAndEnabled || candidate.Length < 0.1f) continue;
            if (!candidate.Closest(transform.position, out float along, out Vector3 point)) continue;
            Vector3 offset = transform.position - point;

            if (offset.y < -0.15f || offset.y > candidate.captureRadius || offset.sqrMagnitude >
                candidate.captureRadius * candidate.captureRadius) continue;
            if (offset.sqrMagnitude < bestError)
            {
                best = candidate;
                bestError = offset.sqrMagnitude;
                distance = along;
            }
        }
        if (best == null) return false;
        rail = best;
        railDistance = distance;
        rail.Sample(distance, out _, out Vector3 tangent);
        Vector3 reference = Speed > 1f ? velocity : transform.forward;
        railDirection = Vector3.Dot(reference, tangent) >= 0f ? 1f : -1f;
        railSpeed = Mathf.Clamp(Speed, railStartSpeed, railMaximumSpeed);
        sliding = false;
        if (crouched && CanStand()) SetCrouched(false);
        ClearLandingSlide();
        Mode = MovementMode.Rail;
        return true;
    }

    private void SimulateRail(float dt)
    {
        Mode = MovementMode.Rail;
        rail.Sample(railDistance, out _, out Vector3 tangent);
        tangent *= railDirection;
        if (jumpPressed && (!crouched || CanStand()))
        {
            velocity = tangent * railSpeed + Vector3.up * Mathf.Sqrt(jumpHeight * -2f * gravity);
            ExitRail();
            groundIgnoreTime = 0.15f;
            if (crouched) SetCrouched(false);
            MoveBody(velocity * dt);
            return;
        }
        railSpeed = Mathf.Clamp(railSpeed + (railAcceleration + Vector3.Dot(Vector3.up * gravity, tangent)) * dt,
                                railStartSpeed * 0.7f, railMaximumSpeed);
        float next = railDistance + railDirection * railSpeed * dt;
        float length = rail.Length;
        railDistance = Mathf.Clamp(next, 0f, length);
        rail.Sample(railDistance, out Vector3 target, out tangent);
        velocity = tangent * (railDirection * railSpeed);
        target += Vector3.up * controller.skinWidth;
        MoveBody(target - transform.position);
        if ((transform.position - target).sqrMagnitude > 0.16f || next < 0f || next > length)
            ExitRail();
    }

    private void ExitRail()
    {
        rail = null;
        railCooldown = 0.3f;
        groundIgnoreTime = 0.08f;
        Mode = MovementMode.Air;
    }

    private GrapplePoint FindGrapplePoint()
    {
        GrapplePoint best = null;
        float bestScore = float.PositiveInfinity;
        Vector3 origin = playerCamera.transform.position;
        Vector3 forward = playerCamera.transform.forward;
        foreach (GrapplePoint point in GrapplePoint.Active)
        {
            if (point == null || !point.isActiveAndEnabled ||
                Vector3.Distance(BodyAttachment, point.Position) > grappleRange) continue;
            Vector3 delta = point.Position - origin;
            float along = Vector3.Dot(delta, forward);
            if (along <= 0f) continue;
            float lateralSquared = (delta - forward * along).sqrMagnitude;
            if (lateralSquared > grappleAimRadius * grappleAimRadius) continue;
            float score = lateralSquared / Mathf.Max(delta.sqrMagnitude, 0.001f);
            if (score >= bestScore) continue;
            if (Cast(origin, 0f, delta.normalized, delta.magnitude, environmentMask, out RaycastHit hit) &&
                hit.collider.GetComponentInParent<GrapplePoint>() != point) continue;
            if (RopeBlocked(point)) continue;
            best = point;
            bestScore = score;
        }
        return best;
    }

    private void BeginGrapple(GrapplePoint point)
    {
        ClearLandingSlide();
        Vector3 toAnchor = point.Position - BodyAttachment;
        if (toAnchor.magnitude < minimumRopeLength || RopeBlocked(point)) return;
        grapplePoint = point;
        previousAnchor = point.Position;
        Vector3 tangent = Vector3.ProjectOnPlane(transform.forward, toAnchor.normalized);
        if (tangent.sqrMagnitude > 0.01f) velocity += tangent.normalized * grappleLaunchBoost;
        rail = null;
        railCooldown = 0.3f;
        sliding = false;
        if (crouched && CanStand()) SetCrouched(false);
        ropeLength = Vector3.Distance(BodyAttachment, point.Position);
        targetRopeLength = Mathf.Clamp(ropeLength * grappleLengthMultiplier,
                                      Mathf.Min(minimumRopeLength, ropeLength), ropeLength);
        Vector3 towardHook = (point.Position - BodyAttachment).normalized;
        float towardSpeed = Vector3.Dot(velocity, towardHook);
        if (towardSpeed < grappleAttachPullSpeed)
            velocity += towardHook * (grappleAttachPullSpeed - towardSpeed);
        velocity = Vector3.ClampMagnitude(velocity, maximumSpeed);
        Mode = MovementMode.Grapple;
    }

    private void SimulateGrapple(float dt)
    {
        Mode = MovementMode.Grapple;
        if (RopeBlocked(grapplePoint)) { EndGrapple(); return; }
        Vector3 anchor = grapplePoint.Position;
        Vector3 anchorVelocity = (anchor - previousAnchor) / dt;
        previousAnchor = anchor;
        ropeLength = Mathf.MoveTowards(ropeLength, targetRopeLength, grappleRetractSpeed * dt);
        Vector3 radial = (BodyAttachment - anchor).normalized;
        Vector3 pump = Vector3.ProjectOnPlane(WishDirection, radial);
        velocity += (Vector3.up * gravity + pump * swingAcceleration) * dt;
        velocity = Vector3.ClampMagnitude(velocity, maximumSpeed);
        MoveBody(velocity * dt);

        for (int i = 0; i < 3; i++)
        {
            Vector3 offset = BodyAttachment - anchor;
            float distance = offset.magnitude;
            if (distance <= ropeLength || distance < 0.001f) break;
            MoveBody(-offset * ((distance - ropeLength) / distance));
        }
        Vector3 finalOffset = BodyAttachment - anchor;
        if (finalOffset.magnitude >= ropeLength - 0.03f)
        {
            Vector3 normal = finalOffset.normalized;
            float outward = Vector3.Dot(velocity - anchorVelocity, normal);
            if (outward > 0f) velocity -= normal * outward;
        }
        if (finalOffset.magnitude > ropeLength + 1.5f || RopeBlocked(grapplePoint)) EndGrapple();
    }

    private bool RopeBlocked(GrapplePoint point)
    {
        if (point == null) return true;
        Vector3 start = BodyAttachment;
        Vector3 delta = point.Position - start;
        if (delta.magnitude < 0.1f) return false;
        if (!Cast(start, 0f, delta.normalized, delta.magnitude, environmentMask, out RaycastHit hit)) return false;
        return hit.collider.GetComponentInParent<GrapplePoint>() != point;
    }

    private void EndGrapple()
    {
        grapplePoint = null;
        if (tether != null) tether.Release();
        Mode = MovementMode.Air;
    }

    private void MoveBody(Vector3 displacement)
    {
        CollisionFlags flags = controller.Move(displacement);
        if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {

        float into = Vector3.Dot(velocity, hit.normal);
        if (into < 0f) velocity -= hit.normal * into;
    }

    private bool Cast(Vector3 origin, float radius, Vector3 direction, float distance,
                      LayerMask mask, out RaycastHit nearest)
    {
        int count = radius > 0f
            ? Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, mask, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(origin, direction, hits, distance, mask, QueryTriggerInteraction.Ignore);

        RaycastHit[] results = hits;
        if (count == hits.Length)
        {
            results = radius > 0f
                ? Physics.SphereCastAll(origin, radius, direction, distance, mask, QueryTriggerInteraction.Ignore)
                : Physics.RaycastAll(origin, direction, distance, mask, QueryTriggerInteraction.Ignore);
            count = results.Length;
        }
        nearest = default;
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (results[i].collider.transform.IsChildOf(transform) || results[i].distance >= best) continue;
            nearest = results[i];
            best = nearest.distance;
        }
        return best < float.PositiveInfinity;
    }

    private bool CanStand()
    {
        float radius = Mathf.Max(0.05f, controller.radius - controller.skinWidth);
        Vector3 bottom = transform.position + standingCenter + Vector3.down * (standingHeight * 0.5f - radius);
        Vector3 top = transform.position + standingCenter + Vector3.up * (standingHeight * 0.5f - radius);
        int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overlaps, environmentMask,
                                                 QueryTriggerInteraction.Ignore);

        if (count == overlaps.Length) return false;
        for (int i = 0; i < count; i++)
            if (!overlaps[i].transform.IsChildOf(transform)) return false;
        return true;
    }

    private void SetCrouched(bool value)
    {
        crouched = value;
        float height = value ? Mathf.Clamp(slideHeight, controller.radius * 2f, standingHeight) : standingHeight;
        controller.height = height;
        controller.center = standingCenter + Vector3.down * ((standingHeight - height) * 0.5f);
        controller.stepOffset = Mathf.Min(controller.stepOffset, height * 0.45f);
    }

    private void UpdateCamera(float dt)
    {
        float blend = 1f - Mathf.Exp(-14f * dt);
        float targetRoll = Mode == MovementMode.WallRun ? -wallSide * wallCameraTilt : 0f;
        cameraRoll = Mathf.Lerp(cameraRoll, targetRoll, blend);
        Vector3 target = cameraStartLocal;
        if (crouched) target.y -= standingHeight - controller.height;
        playerCamera.transform.localPosition = Vector3.Lerp(playerCamera.transform.localPosition, target, blend);
        playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, cameraRoll);
    }

    private void LateUpdate()
    {
        if (grapplePoint != null && playerCamera != null)
        {
            Transform cameraTransform = playerCamera.transform;
            Vector3 hand = cameraTransform.position + cameraTransform.right * 0.22f -
                           cameraTransform.up * 0.18f + cameraTransform.forward * 0.35f;
            tether.Draw(hand, grapplePoint.Position, ropeLength, Time.deltaTime);
        }
    }

    public Vector3 StartSpawnPosition => respawnPoint != null ? respawnPoint.position : spawnPosition;
    public Quaternion StartSpawnRotation => respawnPoint != null ? respawnPoint.rotation : spawnRotation;

    // Manual respawns use the saved checkpoint but do not charge health; water deaths are routed by the manager.
    public void Respawn()
    {
        if (CheckpointManager.Instance != null && CheckpointManager.Instance.player == this &&
            CheckpointManager.Instance.TryGetCheckpoint(out Vector3 checkpointPosition, out Quaternion checkpointRotation))
            RespawnAt(checkpointPosition, checkpointRotation);
        else RespawnAt(StartSpawnPosition, StartSpawnRotation);
    }

    public void RespawnAt(Vector3 position, Quaternion rotation)
    {
        IsFreeFlying = false; // The normal respawn below restores the controller.
        ClearLandingSlide();
        StopLadder();
        EndGrapple();
        rail = null;
        aimPoint = null;
        sliding = grounded = false;
        Mode = MovementMode.Air;
        controller.enabled = false;
        SetCrouched(false);
        transform.SetPositionAndRotation(position, rotation);
        controller.enabled = true;
        velocity = Vector3.zero;
        moveInput = Vector2.zero;
        jumpHeld = jumpPressed = slidePressed = grapplePressed = false;
        pitch = cameraRoll = wallTime = wallCooldown = groundIgnoreTime = wallJumpGrace = 0f;
        wallExitControlTimer = slideTime = railDistance = railSpeed = wallTravelSpeed = 0f;
        wallTravelDirection = wallNormal = Vector3.zero;
        wallSide = 0;
        railCooldown = 0.3f;
        launchSpeedLimit = 0f;
        ResetLandingTracking();
        playerCamera.transform.localPosition = cameraStartLocal;
        playerCamera.transform.localRotation = Quaternion.identity;
        var waterContact = GetComponent<WaterContactRespawn>();
        if (waterContact != null) waterContact.GrantRespawnGrace(waterContact.respawnGraceSeconds);
        CheckpointManager.Instance?.NotifyTeleport(this);
    }

    // Teleports the player to a point (feet position) and fires them with the given velocity.
    // Used by Cannon. The normal Maximum Speed is lifted until the player lands or grabs something.
    // Used by moving platforms (ShipSailing): add the platform's speed when you leave it,
    // and take it back off when you land on it again, so momentum carries over naturally.
    public void AddExternalVelocity(Vector3 extra)
    {
        velocity += extra;
        velocity = Vector3.ClampMagnitude(velocity, MaxSpeed);
    }

    public void RemoveExternalVelocity(Vector3 platformVelocity)
    {
        Vector3 flat = new Vector3(platformVelocity.x, 0f, platformVelocity.z);
        float speed = flat.magnitude;
        if (speed < 0.001f) return;
        Vector3 dir = flat / speed;
        float along = Vector3.Dot(velocity, dir);
        // Remove up to the platform's speed in its direction (never push the player backwards).
        float remove = Mathf.Clamp(along, 0f, speed);
        velocity -= dir * remove;
    }

    public void Launch(Vector3 feetPosition, Vector3 launchVelocity)
    {
        if (controller == null || IsFreeFlying) return;
        ClearLandingSlide();
        StopLadder();
        EndGrapple();
        rail = null;
        aimPoint = null;
        sliding = grounded = false;
        controller.enabled = false;
        SetCrouched(false);
        Vector3 flat = Vector3.ProjectOnPlane(launchVelocity, Vector3.up);
        Quaternion facing = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : transform.rotation;
        transform.SetPositionAndRotation(feetPosition, facing);
        controller.enabled = true;
        velocity = launchVelocity;
        launchSpeedLimit = launchVelocity.magnitude;
        Mode = MovementMode.Air;
        groundIgnoreTime = 0.25f;
        wallTime = wallJumpGrace = wallExitControlTimer = 0f;
        wallCooldown = railCooldown = 0.35f;
        ladderCooldown = 0.35f;
        jumpPressed = slidePressed = grapplePressed = false;
        ResetLandingTracking();
        // Do not treat the teleport as movement through water or checkpoints.
        GetComponent<WaterContactRespawn>()?.ResetContactHistory();
        CheckpointManager.Instance?.NotifyTeleport(this);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) { ClearLandingSlide(); EndGrapple(); SetCursorLocked(false); }
    }

    private void OnDisable()
    {
        if (IsFreeFlying) SetFreeFly(false, true);
        ClearLandingSlide();
        StopLadder();
        EndGrapple();
        rail = null;
        sliding = false;
        if (controller != null && crouched && CanStand()) SetCrouched(false);
        SetCursorLocked(false);
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void OnValidate()
    {
        UpgradeGrappleSettings();
        gravity = Mathf.Min(gravity, -0.01f);
        grappleRange = Mathf.Max(grappleRange, minimumRopeLength);
        railMaximumSpeed = Mathf.Max(railMaximumSpeed, railStartSpeed);
        maximumSpeed = Mathf.Max(1f, maximumSpeed);
    }

    private void UpgradeGrappleSettings()
    {

        if (grappleSettingsVersion >= 1) return;
        grappleAimRadius = Mathf.Max(grappleAimRadius, 2.5f);
        grappleSettingsVersion = 1;
    }
}
