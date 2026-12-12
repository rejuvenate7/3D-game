using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// DEBUG TOOL: finds what is casting a shadow onto a spot on the ocean.
//
// How to use (Play mode):
//  1. Stand where you can see the shadow line. Press Esc so the mouse cursor is free.
//  2. Put the mouse cursor exactly on the dark line on the water.
//  3. Press K. The Console lists every shadow-casting object between that water point and
//     the sun (closest first), and the first one is selected in the Hierarchy.
//  The yellow line in the Scene view shows the path from the water point toward the sun.
//
// Remove this component (or the object) when you are done; it does nothing else.
public class ShadowCasterFinder : MonoBehaviour
{
    [Tooltip("Key to press while the mouse is over the shadow line. K by default (F-keys often need Fn on laptops).")]
    public Key triggerKey = Key.K;
    [Tooltip("Extra size added around each object's bounds, in metres, so very thin objects are not missed.")]
    [Min(0f)] public float tolerance = 0.5f;
    [Tooltip("How far toward the sun to search, in metres.")]
    [Min(10f)] public float searchDistance = 5000f;
    [Min(1)] public int maxResults = 15;

    private Vector3 lastPoint, lastDirection;
    private bool hasLast;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard[triggerKey].wasPressedThisFrame) return;
        Debug.Log("[ShadowCasterFinder] Key pressed, searching...");
        Camera cam = Camera.main;
        if (cam == null) { Debug.LogWarning("[ShadowCasterFinder] No Main Camera."); return; }

        Light sun = FindSun();
        if (sun == null) { Debug.LogWarning("[ShadowCasterFinder] No directional light found."); return; }

        // Where the mouse points on the water. The water has no collider, so intersect the ocean's height plane.
        Vector2 mouse = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (Cursor.lockState == CursorLockMode.Locked) mouse = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Ray view = cam.ScreenPointToRay(mouse);
        float waterHeight = WaterEventDirector.Active != null && WaterEventDirector.Active.ocean != null
            ? WaterEventDirector.Active.ocean.transform.position.y : 0f;
        Plane water = new Plane(Vector3.up, new Vector3(0f, waterHeight, 0f));
        if (!water.Raycast(view, out float hitDistance))
        {
            Debug.LogWarning("[ShadowCasterFinder] The mouse is not pointing at the water. Aim at the line on the ocean.");
            return;
        }
        Vector3 point = view.GetPoint(hitDistance);
        Vector3 towardSun = -sun.transform.forward;
        Ray sunRay = new Ray(point + towardSun * 0.05f, towardSun);
        lastPoint = point; lastDirection = towardSun; hasLast = true;

        // Every enabled renderer that casts shadows and whose (padded) bounds lie on the path to the sun.
        var found = new List<(Renderer renderer, float distance)>();
        foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!renderer.enabled || renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) continue;
            Bounds bounds = renderer.bounds;
            bounds.Expand(tolerance * 2f);
            if (bounds.IntersectRay(sunRay, out float distance) && distance <= searchDistance)
                found.Add((renderer, distance));
        }
        found.Sort((a, b) => a.distance.CompareTo(b.distance));

        var report = new StringBuilder();
        report.AppendLine("[ShadowCasterFinder] Water point " + point.ToString("F1") + ", sun direction " + towardSun.ToString("F2"));
        if (found.Count == 0)
            report.AppendLine("  No shadow-casting objects on the path to the sun. It is a shadow-map artifact, not a caster " +
                              "(try the Rendering Debugger shadow map overlay / bias settings).");
        for (int i = 0; i < found.Count && i < maxResults; i++)
        {
            Renderer r = found[i].renderer;
            report.AppendLine("  " + (i + 1) + ". " + Path(r.transform) + "  (" + r.GetType().Name + ", " +
                              found[i].distance.ToString("F0") + " m toward the sun, cast shadows = " + r.shadowCastingMode + ")");
        }
        Debug.Log(report.ToString(), found.Count > 0 ? found[0].renderer : null);
#if UNITY_EDITOR
        if (found.Count > 0) UnityEditor.Selection.activeGameObject = found[0].renderer.gameObject;
#endif
    }

    private static Light FindSun()
    {
        if (RenderSettings.sun != null) return RenderSettings.sun;
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (light.type == LightType.Directional && light.isActiveAndEnabled) return light;
        return null;
    }

    private static string Path(Transform t)
    {
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

    private void OnDrawGizmos()
    {
        if (!hasLast) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(lastPoint, 0.4f);
        Gizmos.DrawLine(lastPoint, lastPoint + lastDirection * Mathf.Min(searchDistance, 1000f));
    }
}
