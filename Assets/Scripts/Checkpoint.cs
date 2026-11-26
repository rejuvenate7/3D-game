using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class Checkpoint : MonoBehaviour
{
    public static readonly List<Checkpoint> Active = new List<Checkpoint>();
    public string checkpointName = "Checkpoint";
    [Tooltip("Safe PLAYER ROOT position above the platform. Required; do not place it inside the plate.")]
    public Transform spawnPoint;
    [Header("Activation feedback")]
    [Tooltip("Optional scene particle system or prefab. Empty creates a small blue spark burst.")]
    public ParticleSystem activationParticles;
    public Transform feedbackPoint;
    public AudioClip activationSound;
    [Range(0f, 1f)] public float soundVolume = 0.8f;
    private BoxCollider box;
    private AudioSource audioSource;
    private ParticleSystem generatedParticles;
    private Material generatedMaterial;
    private Texture2D generatedTexture;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { Active.Clear(); }
    private void OnEnable()
    {
        box = GetComponent<BoxCollider>();
        if (box != null) box.isTrigger = true;
        if (!Active.Contains(this)) Active.Add(this);
    }
    private void OnDisable() { Active.Remove(this); }
    private void Reset()
    {
        var b = GetComponent<BoxCollider>();
        if (b == null) return;
        b.isTrigger = true; b.size = new Vector3(3f, 2f, 3f); b.center = Vector3.up;
    }
    private void OnValidate() { var b = GetComponent<BoxCollider>(); if (b != null) b.isTrigger = true; }
    public bool Touches(CharacterController player, Vector3 previousCenter) => RunTriggerUtility.Touches(box, player, previousCenter);
    public bool TryGetSpawn(out Vector3 position, out Quaternion rotation)
    {
        position = spawnPoint != null ? spawnPoint.position : transform.position;
        rotation = spawnPoint != null ? spawnPoint.rotation : transform.rotation;
        return spawnPoint != null;
    }
    public void PlayFeedback()
    {
        Vector3 position = feedbackPoint != null ? feedbackPoint.position :
            (box != null ? new Vector3(box.bounds.center.x, box.bounds.min.y + 0.15f, box.bounds.center.z) : transform.position);
        if (activationParticles != null)
        {
            if (activationParticles.gameObject.scene.IsValid())
            {
                activationParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                activationParticles.Play(true);
            }
            else
            {
                ParticleSystem instance = Instantiate(activationParticles, position, Quaternion.identity);
                instance.Play(true);
                var main = instance.main;
                Destroy(instance.gameObject, Mathf.Max(2f, main.duration + main.startLifetime.constantMax + 0.5f));
            }
        }
        else
        {
            if (generatedParticles == null) CreateDefaultParticles();
            generatedParticles.transform.position = position;
            generatedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            generatedParticles.Play(true);
        }
        if (activationSound != null)
        {
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false; audioSource.spatialBlend = 0.4f; audioSource.maxDistance = 35f;
            }
            audioSource.PlayOneShot(activationSound, soundVolume);
        }
    }
    private void CreateDefaultParticles()
    {
        GameObject effect = new GameObject("Checkpoint Activation Sparks");
        effect.transform.SetParent(transform, false);
        generatedParticles = effect.AddComponent<ParticleSystem>();
        generatedParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = generatedParticles.main;
        main.playOnAwake = false; main.loop = false; main.duration = 0.6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
        main.startColor = new Color(0.1f, 0.7f, 1f, 1f);
        main.gravityModifier = 0.7f; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = generatedParticles.emission;
        emission.rateOverTime = 0f; emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        var shape = generatedParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 40f; shape.radius = 0.5f;
        effect.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader != null)
        {
            generatedMaterial = new Material(shader);
            generatedTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            generatedTexture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 15.5f;
                generatedTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - distance) * Mathf.Clamp01(1f - distance)));
            }
            generatedTexture.Apply();
            if (generatedMaterial.HasProperty("_BaseMap")) generatedMaterial.SetTexture("_BaseMap", generatedTexture);
            if (generatedMaterial.HasProperty("_MainTex")) generatedMaterial.SetTexture("_MainTex", generatedTexture);
            if (generatedMaterial.HasProperty("_BaseColor")) generatedMaterial.SetColor("_BaseColor", Color.white);
            if (generatedMaterial.HasProperty("_Surface")) generatedMaterial.SetFloat("_Surface", 1f);
            if (generatedMaterial.HasProperty("_SrcBlend")) generatedMaterial.SetFloat("_SrcBlend", 5f);
            if (generatedMaterial.HasProperty("_DstBlend")) generatedMaterial.SetFloat("_DstBlend", 10f);
            if (generatedMaterial.HasProperty("_ZWrite")) generatedMaterial.SetFloat("_ZWrite", 0f);
            generatedMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            generatedMaterial.renderQueue = 3000;
            generatedParticles.GetComponent<ParticleSystemRenderer>().sharedMaterial = generatedMaterial;
        }
    }
    private void OnDestroy()
    {
        if (generatedMaterial != null) Destroy(generatedMaterial);
        if (generatedTexture != null) Destroy(generatedTexture);
    }
}
