using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class EndPlate : MonoBehaviour
{
    public static readonly List<EndPlate> Active = new List<EndPlate>();
    [Tooltip("Show the glowing mystical aura (same as the snake path start) on the finish plate.")]
    public bool showAura = true;
    [Tooltip("Played when the player completes the level on this plate.")]
    public AudioClip finishSound;
    [Range(0f, 1f)] public float finishVolume = 1f;
    private AudioSource audioSource;
    private BoxCollider box;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { Active.Clear(); }
    private void OnEnable()
    {
        box = GetComponent<BoxCollider>();
        if (box != null) box.isTrigger = true;
        if (!Active.Contains(this)) Active.Add(this);
    }
    private void OnDisable() { Active.Remove(this); }

    private void Start()
    {
        if (finishSound != null)
        {
            // 2D, so it is heard clearly even though the player is sent back to the start right away.
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            audioSource.dopplerLevel = 0f;
            finishSound.LoadAudioData();
        }
        if (!showAura || box == null) return;
        // Use an aura already on this object (to customise it in the Inspector), or add one fitted to the plate.
        MysticalAura aura = GetComponent<MysticalAura>();
        if (aura != null) return;
        aura = gameObject.AddComponent<MysticalAura>();
        Vector3 size = Vector3.Scale(box.size, transform.lossyScale);
        aura.ringRadius = Mathf.Max(0.5f, Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.z)) * 0.5f);
        // Ring at the bottom of the trigger box (the plate's surface).
        aura.localOffset = box.center - Vector3.up * (box.size.y * 0.5f);
        aura.rate = 30f * Mathf.Clamp(aura.ringRadius / 1.6f, 0.75f, 3f); // Same density on bigger plates.
    }
    private void Reset()
    {
        var b = GetComponent<BoxCollider>();
        if (b == null) return;
        b.isTrigger = true; b.size = new Vector3(3f, 2f, 3f); b.center = Vector3.up;
    }
    private void OnValidate() { var b = GetComponent<BoxCollider>(); if (b != null) b.isTrigger = true; }
    public void PlayFinishSound()
    {
        if (finishSound == null) return;
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
        audioSource.PlayOneShot(finishSound, finishVolume);
    }
    public bool Touches(CharacterController player, Vector3 previousCenter) => RunTriggerUtility.Touches(box, player, previousCenter);
}
