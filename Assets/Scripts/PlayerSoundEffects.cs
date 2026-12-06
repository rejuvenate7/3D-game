using UnityEngine;
using UnityEngine.Audio;

// Movement sound effects for the player: wall riding, ladder climbing, sliding and water splash.
// Add this to the same GameObject as PlayerMovement, then drag your clips into the slots.
// Every sound has its own volume slider, plus one Master Volume slider for all of them.
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerMovement))]
public class PlayerSoundEffects : MonoBehaviour
{
    [Header("Volume")]
    [Tooltip("Scales every sound on this component.")]
    [Range(0f, 1f)] public float masterVolume = 1f;
    [Tooltip("Optional. Route these sounds through an Audio Mixer group (for example 'SFX').")]
    public AudioMixerGroup outputMixerGroup;
    [Tooltip("Seconds for looping sounds (wall ride, ladder, slide) to fade in. Keep small so they still start instantly.")]
    [Min(0f)] public float fadeInTime = 0.05f;
    [Tooltip("Seconds for looping sounds to fade out instead of cutting off.")]
    [Min(0f)] public float fadeOutTime = 0.2f;

    [Header("Wall riding (loops while wall running)")]
    public AudioClip wallRideClip;
    [Range(0f, 1f)] public float wallRideVolume = 0.6f;
    [Tooltip("Skip this many seconds at the start of the clip, e.g. to cut silence before the sound begins.")]
    [Min(0f)] public float wallRideStartOffset = 0f;

    [Header("Ladder climbing (loops while moving on a ladder)")]
    public AudioClip ladderClimbClip;
    [Range(0f, 1f)] public float ladderClimbVolume = 0.7f;
    [Min(0f)] public float ladderClimbStartOffset = 0f;
    [Tooltip("Stop the climbing sound when slower than this, in metres per second.")]
    [Min(0f)] public float ladderMinimumSpeed = 0.3f;

    [Header("Sliding")]
    public AudioClip slideClip;
    [Range(0f, 1f)] public float slideVolume = 0.6f;
    [Min(0f)] public float slideStartOffset = 0f;
    [Tooltip("On: the clip loops for the whole slide. Off: it plays once when the slide starts.")]
    public bool loopSlideSound = true;

    [Header("Grappling hook (plays once when the hook attaches)")]
    public AudioClip grappleClip;
    [Range(0f, 1f)] public float grappleVolume = 0.8f;

    [Header("Water death splash")]
    public AudioClip splashClip;
    [Range(0f, 1f)] public float splashVolume = 0.9f;

    private PlayerMovement player;
    private AudioSource wallRideSource, ladderSource, slideSource, oneShotSource;
    private PlayerMovement.MovementMode previousMode;
    private Vector3 previousPosition;
    private float ladderSpeed;
    private bool wasGrappling;

    private void Awake()
    {
        player = GetComponent<PlayerMovement>();
        previousPosition = transform.position;
    }

    // Start runs after every Awake, so PlayerMovement has already picked its footstep
    // AudioSource. Creating the sources and loading the clips now means the first
    // wall ride / slide / climb plays instantly instead of waiting for the clip to load.
    private void Start()
    {
        wallRideSource = CreateSource(true);
        ladderSource = CreateSource(true);
        slideSource = CreateSource(true);
        oneShotSource = CreateSource(false);
        Preload(wallRideClip); Preload(ladderClimbClip); Preload(slideClip); Preload(splashClip); Preload(grappleClip);
    }

    private static void Preload(AudioClip clip)
    {
        if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
    }

    private AudioSource CreateSource(bool loop)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f; // 2D: the player's own sounds are always heard clearly.
        source.outputAudioMixerGroup = outputMixerGroup;
        source.hideFlags = HideFlags.DontSave;
        return source;
    }

    private void LateUpdate()
    {
        PlayerMovement.MovementMode mode = player.Mode;
        float dt = Time.deltaTime;

        // Measure real ladder movement so the sound stops when the player holds still on it.
        if (mode == PlayerMovement.MovementMode.Ladder && previousMode == PlayerMovement.MovementMode.Ladder && dt > 0f)
        {
            float speed = Vector3.Distance(transform.position, previousPosition) / dt;
            ladderSpeed = Mathf.Lerp(ladderSpeed, speed, 1f - Mathf.Exp(-15f * dt));
        }
        else ladderSpeed = 0f;

        UpdateLoop(wallRideSource, wallRideClip, wallRideVolume, wallRideStartOffset,
            mode == PlayerMovement.MovementMode.WallRun);
        UpdateLoop(ladderSource, ladderClimbClip, ladderClimbVolume, ladderClimbStartOffset,
            mode == PlayerMovement.MovementMode.Ladder && ladderSpeed > ladderMinimumSpeed);

        bool sliding = mode == PlayerMovement.MovementMode.Slide;
        if (loopSlideSound)
            UpdateLoop(slideSource, slideClip, slideVolume, slideStartOffset, sliding);
        else
        {
            UpdateLoop(slideSource, slideClip, slideVolume, slideStartOffset, false);
            if (sliding && previousMode != PlayerMovement.MovementMode.Slide) PlayOnce(slideClip, slideVolume);
        }

        // Grapple: play once on the frame the hook attaches.
        bool grappling = player.IsGrappling;
        if (grappling && !wasGrappling) PlayOnce(grappleClip, grappleVolume);
        wasGrappling = grappling;

        previousMode = mode;
        previousPosition = transform.position;
    }

    private void UpdateLoop(AudioSource source, AudioClip clip, float volume, float startOffset, bool shouldPlay)
    {
        if (source == null) return;
        if (clip == null) { if (source.isPlaying) source.Stop(); return; }
        float target = volume * masterVolume;
        float dt = Time.deltaTime;
        source.outputAudioMixerGroup = outputMixerGroup;
        if (shouldPlay)
        {
            if (source.clip != clip) { source.Stop(); source.clip = clip; Preload(clip); }
            if (!source.isPlaying)
            {
                source.volume = fadeInTime <= 0f ? target : 0f;
                source.Play();
                // Jump past any silence at the start of the file.
                if (startOffset > 0f) source.time = Mathf.Min(startOffset, Mathf.Max(0f, clip.length - 0.05f));
            }
            // Fade up; if it was fading out, it comes back up without restarting.
            source.volume = fadeInTime <= 0f ? target :
                Mathf.MoveTowards(source.volume, target, Mathf.Max(target, 0.01f) / fadeInTime * dt);
        }
        else if (source.isPlaying)
        {
            source.volume = fadeOutTime <= 0f ? 0f :
                Mathf.MoveTowards(source.volume, 0f, Mathf.Max(target, 0.01f) / fadeOutTime * dt);
            if (source.volume <= 0.0001f) source.Stop();
        }
    }

    private void PlayOnce(AudioClip clip, float volume)
    {
        if (clip == null || oneShotSource == null) return;
        oneShotSource.outputAudioMixerGroup = outputMixerGroup;
        oneShotSource.PlayOneShot(clip, volume * masterVolume);
    }

    // Called by WaterContactRespawn the moment the player touches deadly water.
    public void PlaySplash()
    {
        PlayOnce(splashClip, splashVolume);
    }

    private void OnDisable()
    {
        if (wallRideSource != null) wallRideSource.Stop();
        if (ladderSource != null) ladderSource.Stop();
        if (slideSource != null) slideSource.Stop();
    }
}
