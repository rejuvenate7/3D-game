using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Floating "hologram" leaderboard, like Minecraft holograms: the text always turns
// to face the camera. Shows the best parkour completion times, saved between sessions.
//
// Setup: create an empty GameObject where the hologram should float (e.g. at spawn)
// and add this component. That's it: the text lines are created automatically.
[DisallowMultipleComponent]
public class Leaderboard : MonoBehaviour
{
    [Header("Content")]
    public string title = "Leaderboard";
    [Tooltip("How many time lines are shown under the title.")]
    [Range(1, 20)] public int entryCount = 5;
    [Tooltip("Shown on a line that has no time yet.")]
    public string emptyText = "---";
    [Tooltip("Post a message when a finish time makes it onto the board.")]
    public bool announceNewRecords = true;

    [Header("Look")]
    public Color titleColor = new Color(0.12f, 0.55f, 1f, 1f); // Same blue as the wave popups.
    public Color entryColor = Color.white;
    [Tooltip("Height of one line of text, in metres.")]
    [Min(0.05f)] public float lineHeight = 0.45f;
    [Tooltip("The title is this much bigger than the time lines.")]
    [Min(0.5f)] public float titleScale = 1.35f;
    [Tooltip("Dark shadow behind each line so it reads against bright skies.")]
    public bool textShadow = true;
    [Tooltip("Optional font. Empty uses Unity's built-in font.")]
    public Font font;

    [Header("Visibility")]
    [Tooltip("Only show the leaderboard while the player is inside the spawn area (CheckpointManager's Spawn Area).")]
    public bool onlyVisibleInSpawn = true;
    [Tooltip("Seconds to fade in/out.")]
    [Min(0f)] public float fadeSeconds = 0.3f;

    [Header("Facing")]
    [Tooltip("On: only turns left/right (stays upright). Off: fully faces the camera like Minecraft holograms.")]
    public bool uprightOnly = false;

    private const int FontSize = 96;          // Large font size + small character size = crisp text.
    private readonly List<TextMesh> lines = new List<TextMesh>();
    private readonly List<TextMesh> shadows = new List<TextMesh>();
    private Transform textRoot;
    private int builtEntryCount = -1;
    private float visibility = 1f;
    private bool visibilityStarted;

    private void OnEnable()
    {
        LeaderboardStore.Changed += Refresh;
        BuildLines();
        Refresh();
    }

    private void OnDisable() { LeaderboardStore.Changed -= Refresh; }

    private void BuildLines()
    {
        if (textRoot != null && builtEntryCount == entryCount) return;
        if (textRoot != null) Destroy(textRoot.gameObject);
        lines.Clear(); shadows.Clear();
        textRoot = new GameObject("Hologram Text").transform;
        textRoot.SetParent(transform, false);
        Font useFont = font != null ? font : BuiltInFont();
        int total = entryCount + 1;
        for (int i = 0; i < total; i++)
        {
            bool isTitle = i == 0;
            float scale = isTitle ? titleScale : 1f;
            // Stack lines downward from the object's position; the title is on top.
            float y = -LineOffset(i);
            if (textShadow) shadows.Add(CreateLine("Shadow " + i, useFont, scale, new Vector3(0.03f * scale, y - 0.03f * scale, 0.02f), isTitle, 0));
            lines.Add(CreateLine(isTitle ? "Title" : "Entry " + i, useFont, scale, new Vector3(0f, y, 0f), isTitle, 1));
        }
        builtEntryCount = entryCount;
    }

    private float LineOffset(int index)
    {
        // The title takes more room than a normal line.
        if (index == 0) return 0f;
        return lineHeight * (titleScale * 0.5f + 0.5f) + lineHeight * (index - 1) + lineHeight * 0.2f;
    }

    private TextMesh CreateLine(string label, Font useFont, float scale, Vector3 localPosition, bool bold, int sortingOrder)
    {
        GameObject go = new GameObject(label);
        go.transform.SetParent(textRoot, false);
        go.transform.localPosition = localPosition;
        TextMesh text = go.AddComponent<TextMesh>();
        text.font = useFont;
        text.fontSize = FontSize;
        // characterSize scales the glyphs: a FontSize-high line becomes lineHeight metres tall.
        text.characterSize = lineHeight * scale * 10f / FontSize;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.richText = false;
        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (useFont != null) renderer.sharedMaterial = useFont.material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        // Fixed draw order: shadows (0) always draw first, text (1) always on top of them,
        // no matter where the camera is. Without this, Unity sorts by distance and the
        // shadow can jump in front of the text when you stand close.
        renderer.sortingOrder = sortingOrder;
        return text;
    }

    private static Font BuiltInFont()
    {
        Font builtIn = null;
        try { builtIn = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (builtIn == null) { try { builtIn = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
        return builtIn;
    }

    private void Refresh()
    {
        if (lines.Count == 0) return;
        IReadOnlyList<double> times = LeaderboardStore.Times;
        for (int i = 0; i < lines.Count; i++)
        {
            string text = i == 0 ? title
                : (i - 1 < times.Count ? i + ". " + RunTimer.Format(times[i - 1]) : i + ". " + emptyText);
            lines[i].text = text;
            Color c = i == 0 ? titleColor : entryColor;
            c.a *= visibility;
            lines[i].color = c;
            if (i < shadows.Count)
            {
                shadows[i].text = text;
                shadows[i].color = new Color(0f, 0f, 0f, 0.75f * visibility);
            }
        }
    }

    private void LateUpdate()
    {
        if (builtEntryCount != entryCount) { BuildLines(); Refresh(); }
        UpdateVisibility();
        Camera cam = Camera.main;
        if (cam == null || textRoot == null) return;
        // Face the camera, like a Minecraft hologram (text reads correctly from any side).
        Vector3 toText = textRoot.position - cam.transform.position;
        if (uprightOnly) toText.y = 0f;
        if (toText.sqrMagnitude < 0.0001f) return;
        textRoot.rotation = Quaternion.LookRotation(toText.normalized, Vector3.up);
    }

    private bool ShouldShow()
    {
        if (!onlyVisibleInSpawn) return true;
        CheckpointManager manager = CheckpointManager.Instance;
        if (manager == null || manager.spawnArea == null || manager.player == null) return true;
        return manager.spawnArea.Contains(manager.player);
    }

    private void UpdateVisibility()
    {
        if (textRoot == null) return;
        float target = ShouldShow() ? 1f : 0f;
        if (!visibilityStarted) { visibility = target; visibilityStarted = true; }
        float before = visibility;
        visibility = fadeSeconds <= 0f ? target : Mathf.MoveTowards(visibility, target, Time.unscaledDeltaTime / fadeSeconds);
        if (!Mathf.Approximately(before, visibility) || visibility == 0f != !textRoot.gameObject.activeSelf)
        {
            textRoot.gameObject.SetActive(visibility > 0f);
            Refresh();
        }
    }

    [ContextMenu("Reset Leaderboard (clears saved times)")]
    public void ResetLeaderboard() => LeaderboardStore.Clear();

    [ContextMenu("Add Test Time (random)")]
    private void AddTestTime() => LeaderboardStore.Submit(UnityEngine.Random.Range(30f, 180f), false);

    private void OnValidate() { if (Application.isPlaying && lines.Count > 0) Refresh(); }

    private void OnDrawGizmos()
    {
        // Marks the hologram's spot in the Scene view (the text only appears in Play mode).
        Gizmos.color = new Color(titleColor.r, titleColor.g, titleColor.b, 0.6f);
        float height = LineOffset(entryCount) + lineHeight * 0.5f;
        Gizmos.DrawWireCube(transform.position + Vector3.down * (height * 0.5f - lineHeight * titleScale * 0.5f),
                            new Vector3(lineHeight * 6f, height + lineHeight * 0.5f, 0.05f));
    }

    // Saves runs to PlayerPrefs (kept on disk between sessions) and listens for finished runs.
    private static class LeaderboardStore
    {
        private const string Key = "ParkourIslands.Leaderboard.Times";
        private const int MaxSaved = 20;
        private static readonly List<double> times = new List<double>();
        private static bool loaded, hooked;
        public static event Action Changed;
        public static IReadOnlyList<double> Times { get { EnsureLoaded(); return times; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { times.Clear(); loaded = false; hooked = false; Changed = null; }

        private static void EnsureLoaded()
        {
            if (!hooked) { RunTimer.RunFinished -= OnRunFinished; RunTimer.RunFinished += OnRunFinished; hooked = true; }
            if (loaded) return;
            loaded = true;
            times.Clear();
            string saved = PlayerPrefs.GetString(Key, "");
            foreach (string part in saved.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value > 0d)
                    times.Add(value);
            times.Sort();
        }

        private static void OnRunFinished(double seconds) => Submit(seconds, true);

        public static void Submit(double seconds, bool announce)
        {
            EnsureLoaded();
            if (seconds <= 0d) return;
            times.Add(seconds);
            times.Sort();
            int rank = times.IndexOf(seconds) + 1;
            if (times.Count > MaxSaved) times.RemoveRange(MaxSaved, times.Count - MaxSaved);
            Save();
            if (announce && rank <= MaxSaved)
            {
                Leaderboard board = UnityEngine.Object.FindFirstObjectByType<Leaderboard>();
                if (board != null && board.announceNewRecords && rank <= board.entryCount)
                    WaterAnnouncements.Post(rank == 1 ? "New best time! #1 on the leaderboard"
                                                      : "New leaderboard time! #" + rank, 5f);
            }
            Changed?.Invoke();
        }

        public static void Clear()
        {
            times.Clear();
            loaded = true;
            Save();
            Changed?.Invoke();
        }

        private static void Save()
        {
            var parts = new string[times.Count];
            for (int i = 0; i < times.Count; i++) parts[i] = times[i].ToString("R", CultureInfo.InvariantCulture);
            PlayerPrefs.SetString(Key, string.Join(";", parts));
            PlayerPrefs.Save(); // Written to disk right away, so it survives quitting or a crash.
        }
    }
}
