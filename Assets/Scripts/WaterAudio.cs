using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

// Ocean and wave sounds that react to the player.
//  - Ocean: louder the closer the player is to the water surface (works while the ocean rises and falls).
//  - Waves: every spawned wave gets its own rushing sound that gets louder as the wave wall approaches
//    and fades after it passes. A one-time warning sound plays when a wave spawns.
// Put this on the WaterEvents object (the one with WaterEventDirector).
[DisallowMultipleComponent]
public class WaterAudio : MonoBehaviour
{
    [Header("Listener")]
    [Tooltip("Who hears the water. Empty finds the Player automatically.")]
    public Transform listener;
    [Tooltip("Optional. Route all water sounds through an Audio Mixer group.")]
    public AudioMixerGroup outputMixerGroup;

    [Header("Ocean")]
    [Tooltip("Drag AudioManager's Audio Source here to reuse your current ocean sound. " +
             "Or leave empty and put a clip in Ocean Clip instead.")]
    public AudioSource oceanAudioSource;
    public AudioClip oceanClip;
    [Range(0f, 1f)] public float oceanMaxVolume = 0.6f;
    [Tooltip("Volume when far from the water. 0 = silent.")]
    [Range(0f, 1f)] public float oceanMinVolume = 0.05f;
    [Tooltip("At or below this height above the water, the ocean plays at Max Volume (metres).")]
    [Min(0f)] public float oceanFullVolumeDistance = 3f;
    [Tooltip("At or above this height above the water, the ocean plays at Min Volume (metres).")]
    [Min(0.1f)] public float oceanQuietDistance = 40f;

    [Header("Waves (rushing sound per wave)")]
    public AudioClip waveLoopClip;
    [Range(0f, 1f)] public float waveMaxVolume = 0.9f;
    [Tooltip("Start hearing a wave when it is this close (metres).")]
    [Min(1f)] public float waveHearDistance = 80f;
    [Tooltip("The wave is at Max Volume when this close (metres).")]
    [Min(0f)] public float waveFullVolumeDistance = 8f;
    [Tooltip("How much the wave sound leans to the left/right speaker toward the wave. 0 = centred.")]
    [Range(0f, 1f)] public float waveStereoPan = 0.6f;

    [Header("Wave warning (plays once when a wave spawns)")]
    public AudioClip waveWarningClip;
    [Range(0f, 1f)] public float waveWarningVolume = 0.8f;

    [Header("Smoothing")]
    [Tooltip("Seconds for volume changes to settle, so nothing jumps.")]
    [Min(0.01f)] public float volumeSmoothing = 0.25f;
    [Tooltip("Seconds for a wave's sound to fade out after the wave is removed.")]
    [Min(0.01f)] public float waveRemoveFade = 0.6f;

    private class WaveSound { public AudioSource source; public float pan; }
    private readonly Dictionary<WaterHazardSurface, WaveSound> waveSounds = new Dictionary<WaterHazardSurface, WaveSound>();
    private readonly List<AudioSource> fadingOut = new List<AudioSource>();
    private readonly List<WaterHazardSurface> removed = new List<WaterHazardSurface>();
    private AudioSource ownOceanSource, warningSource;

    private void Start()
    {
        FindListener();
        warningSource = CreateSource("Wave Warning", false);
        if (oceanAudioSource == null && oceanClip != null)
        {
            ownOceanSource = CreateSource("Ocean", true);
            ownOceanSource.clip = oceanClip;
            ownOceanSource.volume = 0f;
            ownOceanSource.Play();
        }
        if (oceanAudioSource != null)
        {
            oceanAudioSource.loop = true;
            oceanAudioSource.spatialBlend = 0f; // This script controls its volume by distance.
            if (!oceanAudioSource.isPlaying) oceanAudioSource.Play();
        }
        if (waveLoopClip != null) waveLoopClip.LoadAudioData();
        if (waveWarningClip != null) waveWarningClip.LoadAudioData();
    }

    private void FindListener()
    {
        if (listener != null) return;
        if (CheckpointManager.Instance != null && CheckpointManager.Instance.player != null)
            listener = CheckpointManager.Instance.player.transform;
        if (listener == null)
        {
            PlayerMovement player = FindFirstObjectByType<PlayerMovement>();
            if (player != null) listener = player.transform;
        }
        if (listener == null && Camera.main != null) listener = Camera.main.transform;
    }

    private AudioSource CreateSource(string label, bool loop)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f; // Volume and panning are worked out by this script.
        source.outputAudioMixerGroup = outputMixerGroup;
        source.hideFlags = HideFlags.DontSave;
        return source;
    }

    private void Update()
    {
        if (listener == null) { FindListener(); if (listener == null) return; }
        float dt = Time.deltaTime;
        float blend = 1f - Mathf.Exp(-dt / volumeSmoothing);
        UpdateOcean(blend);
        UpdateWaves(blend, dt);
    }

    // ---------- Ocean ----------
    private void UpdateOcean(float blend)
    {
        AudioSource source = oceanAudioSource != null ? oceanAudioSource : ownOceanSource;
        if (source == null) return;
        WaterEventDirector director = WaterEventDirector.Active;
        if (director == null || director.ocean == null) return;
        float heightAboveWater = Mathf.Max(0f, listener.position.y - director.ocean.transform.position.y);
        float t = Mathf.InverseLerp(oceanFullVolumeDistance, Mathf.Max(oceanFullVolumeDistance + 0.1f, oceanQuietDistance), heightAboveWater);
        float target = Mathf.Lerp(oceanMaxVolume, oceanMinVolume, t);
        source.volume = Mathf.Lerp(source.volume, target, blend);
    }

    // ---------- Waves ----------
    private void UpdateWaves(float blend, float dt)
    {
        WaterEventDirector director = WaterEventDirector.Active;
        // New waves: any active wave wall we have not seen yet.
        for (int i = 0; i < WaterHazardSurface.Active.Count; i++)
        {
            WaterHazardSurface surface = WaterHazardSurface.Active[i];
            if (surface == null || !surface.isActiveAndEnabled || waveSounds.ContainsKey(surface)) continue;
            if (surface.shape != WaterHazardSurface.HazardShape.WaveWall) continue;
            if (director != null && surface == director.ocean) continue;
            OnWaveSpawned(surface);
        }

        // Existing waves: volume by distance to the wave wall, removed waves fade out.
        removed.Clear();
        foreach (var pair in waveSounds)
        {
            WaterHazardSurface surface = pair.Key;
            WaveSound sound = pair.Value;
            if (surface == null || !surface.isActiveAndEnabled)
            {
                removed.Add(surface);
                if (sound.source != null) fadingOut.Add(sound.source);
                continue;
            }
            if (sound.source == null) continue;
            // The wave is a big flat wall: use the distance to the wall itself, not to its centre.
            Transform wave = surface.transform;
            Vector3 toListener = listener.position - wave.position;
            float distance = Mathf.Abs(Vector3.Dot(toListener, wave.up));
            float t = Mathf.InverseLerp(waveHearDistance, Mathf.Min(waveFullVolumeDistance, waveHearDistance - 0.1f), distance);
            float target = waveMaxVolume * t * t; // Builds up more as it gets close.
            sound.source.volume = Mathf.Lerp(sound.source.volume, target, blend);
            // Lean toward the side the wave is on.
            Vector3 toWave = -Vector3.ProjectOnPlane(toListener, Vector3.up);
            float side = toWave.sqrMagnitude > 0.01f ? Vector3.Dot(listener.right, toWave.normalized) : 0f;
            sound.pan = Mathf.Lerp(sound.pan, side * waveStereoPan, blend);
            sound.source.panStereo = sound.pan;
        }
        foreach (WaterHazardSurface surface in removed) waveSounds.Remove(surface);

        for (int i = fadingOut.Count - 1; i >= 0; i--)
        {
            AudioSource source = fadingOut[i];
            if (source == null) { fadingOut.RemoveAt(i); continue; }
            source.volume = Mathf.MoveTowards(source.volume, 0f, dt / waveRemoveFade);
            if (source.volume <= 0.0001f) { Destroy(source); fadingOut.RemoveAt(i); }
        }
    }

    private void OnWaveSpawned(WaterHazardSurface surface)
    {
        WaveSound sound = new WaveSound();
        if (waveLoopClip != null)
        {
            sound.source = CreateSource("Wave", true);
            sound.source.clip = waveLoopClip;
            sound.source.volume = 0f;
            // Start each wave at a random point so two waves never sound identical.
            sound.source.time = Random.Range(0f, Mathf.Max(0f, waveLoopClip.length - 0.1f));
            sound.source.Play();
        }
        waveSounds.Add(surface, sound);
        if (waveWarningClip != null && warningSource != null)
        {
            Vector3 toWave = Vector3.ProjectOnPlane(surface.transform.position - listener.position, Vector3.up);
            warningSource.panStereo = toWave.sqrMagnitude > 0.01f
                ? Vector3.Dot(listener.right, toWave.normalized) * waveStereoPan : 0f;
            warningSource.PlayOneShot(waveWarningClip, waveWarningVolume);
        }
    }

    private void OnDisable()
    {
        foreach (var pair in waveSounds) if (pair.Value.source != null) Destroy(pair.Value.source);
        foreach (AudioSource source in fadingOut) if (source != null) Destroy(source);
        waveSounds.Clear();
        fadingOut.Clear();
    }
}
