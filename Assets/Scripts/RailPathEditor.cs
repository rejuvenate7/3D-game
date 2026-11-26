#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(RailPath))]
public sealed class RailPathEditor : Editor
{
    private int selectedPoint;
    private bool dragging;
    private int dragUndoGroup;
    private bool showCoordinates;
    private float surfaceOffset = 0.15f;
    private RailPath Rail => (RailPath)target;

    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("Edit in Scene view: click a point, then drag its arrows. Shift-click solid scenery to add an endpoint. No coordinates needed. Visual rail updates after you release the mouse.", MessageType.Info);
        serializedObject.Update();
        DrawPropertiesExcluding(serializedObject, "m_Script", "points");
        bool changedSettings = serializedObject.ApplyModifiedProperties();
        int count = Rail.points != null ? Rail.points.Length : 0;
        selectedPoint = Mathf.Clamp(selectedPoint, 0, Mathf.Max(0, count - 1));
        EditorGUILayout.LabelField("Points", count.ToString());
        if (count > 0) selectedPoint = EditorGUILayout.IntSlider("Selected point", selectedPoint, 0, count - 1);
        surfaceOffset = EditorGUILayout.FloatField("Click placement offset", surfaceOffset);
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Add point at end")) AddPoint(false);
            if (GUILayout.Button("Insert point after selected")) AddPoint(true);
            using (new EditorGUI.DisabledScope(count <= 2))
                if (GUILayout.Button("Delete selected point")) DeletePoint();
            if (GUILayout.Button("Update visual rail (keep previous as backup)")) FinishEdit();
        }
        showCoordinates = EditorGUILayout.Foldout(showCoordinates, "Advanced: coordinates");
        if (showCoordinates)
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("points"), true);
            if (serializedObject.ApplyModifiedProperties()) changedSettings = true;
        }
        if (changedSettings) SceneView.RepaintAll();
        EditorGUILayout.HelpBox("Width/material/advanced-coordinate edits use Update visual rail. Point dragging updates automatically on release. Each update keeps the previous geometry as an inactive backup child; remove old backups only after reviewing your rail.", MessageType.None);
    }
    private void OnSceneGUI()
    {
        if (Application.isPlaying) return;
        RailPath rail = Rail;
        Event e = Event.current;
        if (e.shift && e.type == EventType.Layout)
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
        if (e.shift && e.type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            RaycastHit best = default;
            float nearest = Mathf.Infinity;
            foreach (RaycastHit hit in Physics.RaycastAll(ray, 10000f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(rail.transform) || hit.distance >= nearest) continue;
                nearest = hit.distance; best = hit;
            }
            if (best.collider != null)
            {
                BeginEdit("Place rail point");
                Append(rail.transform.InverseTransformPoint(best.point + best.normal * surfaceOffset));
                FinishEdit(); e.Use();
            }
        }
        if (rail.points == null || rail.points.Length == 0) return;
        selectedPoint = Mathf.Clamp(selectedPoint, 0, rail.points.Length - 1);
        for (int i = 0; i < rail.points.Length; i++)
        {
            Vector3 world = rail.transform.TransformPoint(rail.points[i]);
            float size = HandleUtility.GetHandleSize(world) * 0.075f;
            Handles.color = i == selectedPoint ? Color.green : Color.yellow;
            if (Handles.Button(world, Quaternion.identity, size, size * 1.5f, Handles.SphereHandleCap))
            { selectedPoint = i; Repaint(); }
            Handles.Label(world + Vector3.up * size * 2f, "Point " + i);
        }
        Vector3 position = rail.transform.TransformPoint(rail.points[selectedPoint]);
        Quaternion orientation = Tools.pivotRotation == PivotRotation.Local ? rail.transform.rotation : Quaternion.identity;
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.PositionHandle(position, orientation);
        if (EditorGUI.EndChangeCheck())
        {
            if (!dragging)
            {
                Undo.IncrementCurrentGroup(); dragUndoGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Move rail point"); dragging = true;
            }
            Undo.RecordObject(rail, "Move rail point");
            rail.points[selectedPoint] = rail.transform.InverseTransformPoint(moved);
            MarkDirty(); Repaint();
        }
        if (dragging && (e.rawType == EventType.MouseUp || GUIUtility.hotControl == 0))
        {
            dragging = false;
            FinishEdit(false);
            Undo.CollapseUndoOperations(dragUndoGroup);
        }
    }
    private void BeginEdit(string name)
    {
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(name);
        Undo.RecordObject(Rail, name);
    }
    private void Append(Vector3 local)
    {
        Vector3[] points = Rail.points ?? Array.Empty<Vector3>();
        Array.Resize(ref points, points.Length + 1);
        points[points.Length - 1] = local;
        Rail.points = points; selectedPoint = points.Length - 1;
    }
    private void AddPoint(bool insert)
    {
        BeginEdit("Add rail point");
        Vector3[] points = Rail.points ?? Array.Empty<Vector3>();
        if (points.Length == 0) Append(Vector3.zero);
        else
        {
            int index = insert ? Mathf.Clamp(selectedPoint, 0, points.Length - 1) : points.Length - 1;
            Vector3 direction = index > 0 ? points[index] - points[index - 1] : Vector3.forward;
            if (direction.sqrMagnitude < 0.0001f) direction = Vector3.forward;
            Vector3 value = index + 1 < points.Length ? (points[index] + points[index + 1]) * 0.5f
                : points[index] + direction.normalized * 3f;
            var updated = new Vector3[points.Length + 1];
            Array.Copy(points, 0, updated, 0, index + 1);
            updated[index + 1] = value;
            Array.Copy(points, index + 1, updated, index + 2, points.Length - index - 1);
            Rail.points = updated; selectedPoint = index + 1;
        }
        FinishEdit();
    }
    private void DeletePoint()
    {
        if (Rail.points == null || Rail.points.Length <= 2) return;
        BeginEdit("Delete rail point");
        int index = Mathf.Clamp(selectedPoint, 0, Rail.points.Length - 1);
        var points = new Vector3[Rail.points.Length - 1];
        Array.Copy(Rail.points, 0, points, 0, index);
        Array.Copy(Rail.points, index + 1, points, index, points.Length - index);
        Rail.points = points; selectedPoint = Mathf.Min(index, points.Length - 1);
        FinishEdit();
    }
    private void FinishEdit(bool collapse = true)
    {
        int group = Undo.GetCurrentGroup();
        MarkDirty();
        Rail.RebuildGeometry();
        if (collapse) Undo.CollapseUndoOperations(group);
        SceneView.RepaintAll(); Repaint();
    }
    private void MarkDirty()
    {
        EditorUtility.SetDirty(Rail);
        PrefabUtility.RecordPrefabInstancePropertyModifications(Rail);
        if (Rail.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(Rail.gameObject.scene);
    }
}
#endif
