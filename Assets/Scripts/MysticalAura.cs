using UnityEngine;

// Glowing, swirling "mystical" particles that rise from a ring around this object.
// The same effect as the snake path's start point, as a reusable component.
// Add it to any object, or let EndPlate add one automatically.
[DisallowMultipleComponent]
public class MysticalAura : MonoBehaviour
{
    public Color colorA = new Color(0.12f, 0.55f, 1f, 1f);   // Wave-popup blue.
    public Color colorB = new Color(0.65f, 0.35f, 1f, 1f);   // Mystic purple.
    [Tooltip("Radius of the ring the particles rise from, in metres.")]
    [Min(0.1f)] public float ringRadius = 1.6f;
    [Tooltip("Particles per second.")]
    [Min(0f)] public float rate = 30f;
    [Tooltip("How high the particles float before fading, roughly, in metres.")]
    [Min(0.1f)] public float riseHeight = 3f;
    [Tooltip("Where the ring sits, relative to this object (local position).")]
    public Vector3 localOffset = Vector3.zero;

    private ParticleSystem particles;
    private Material particleMaterial;
    private Texture2D particleTexture;

    private void Start()
    {
        particles = CreateParticles();
        if (particles != null) particles.Play(true);
    }

    private void OnValidate()
    {
        // Live tweaks while playing.
        if (particles == null) return;
        var emission = particles.emission; emission.rateOverTime = rate;
        var shape = particles.shape; shape.radius = ringRadius;
        particles.transform.localPosition = localOffset;
    }

    public void SetRate(float value)
    {
        rate = value;
        if (particles == null) return;
        var emission = particles.emission; emission.rateOverTime = value;
    }

    private ParticleSystem CreateParticles()
    {
        GameObject effect = new GameObject("Mystical Aura Particles");
        effect.transform.SetParent(transform, false);
        effect.transform.localPosition = localOffset;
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
        main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;

        var emission = particles.emission;
        emission.rateOverTime = rate;

        // A flat ring; particles leave it gently outward.
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = ringRadius;
        shape.radiusThickness = 0.35f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        // Rise up and swirl around the center.
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        float rise = riseHeight / lifetime;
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

    private void OnDestroy()
    {
        if (particleMaterial != null) Destroy(particleMaterial);
        if (particleTexture != null) Destroy(particleTexture);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = colorA;
        Gizmos.matrix = Matrix4x4.TRS(transform.TransformPoint(localOffset), transform.rotation, Vector3.one);
        const int segments = 40;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            Gizmos.DrawLine(new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * ringRadius, new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * ringRadius);
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
