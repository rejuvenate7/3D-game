using UnityEngine;

// Makes soft, round particle materials that also work in builds.
// Copies Assets/Resources/ParticlesTransparent.mat (URP Particles/Unlit, Transparent, Alpha) so the build
// always has the exact transparent shader version the particles need. Without that material it falls back
// to building one from the shader (fine in the editor, but can show squares in a build).
public static class ParticleMaterialUtility
{
    public const string TemplateName = "ParticlesTransparent";
    private static Material template;
    private static bool looked;

    public static Material Create(Shader fallbackShader)
    {
        if (!looked) { template = Resources.Load<Material>(TemplateName); looked = true; }
        if (template != null) return new Material(template);
        if (fallbackShader == null) return null;
        return new Material(fallbackShader);
    }
}
