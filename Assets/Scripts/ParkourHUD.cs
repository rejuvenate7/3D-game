using UnityEngine;

// Minimal HUD: a health bar in the top left and the current run's time in the top right.
// The timer shows 00:00.00 until a run starts. Pop-up messages (waves,
// "Press E" prompts, leaderboard) still appear in the middle near the top.
[RequireComponent(typeof(PlayerMovement))]
public class ParkourHUD : MonoBehaviour
{
    [Header("Health bar (top left)")]
    [Tooltip("Size multiplier for the health bar.")]
    [Range(0.25f, 4f)] public float healthBarScale = 1f;
    [Tooltip("Gap from the screen edges, in pixels (scaled with the bar).")]
    [Min(0f)] public float healthBarMargin = 16f;

    [Header("Run timer (top right)")]
    [Tooltip("Size multiplier for the timer text.")]
    [Range(0.25f, 4f)] public float timerScale = 1f;
    [Min(0f)] public float timerMargin = 16f;
    public Color timerColor = Color.white;

    private PlayerMovement player;
    private GUIStyle announcementStyle;
    private GUIStyle timerStyle;
    private PlayerHealth health;
    private RunTimer timer;
    private static readonly Color Shadow = new Color(0f, 0f, 0f, 0.75f);

    private void Awake()
    {
        player = GetComponent<PlayerMovement>();
        health = GetComponent<PlayerHealth>();
        timer = GetComponent<RunTimer>();
    }

    private void OnGUI()
    {
        // Hidden while the player is frozen (for example on the title screen).
        if (player == null || !player.isActiveAndEnabled) return;
        DrawHealthBar();
        DrawRunTimer();
        DrawWaterAnnouncements();
    }

    private void DrawHealthBar()
    {
        if (health == null) health = GetComponent<PlayerHealth>();
        if (health == null) return;
        // Base size is relative to the screen height so it looks the same at any resolution.
        float unit = Screen.height / 1080f * healthBarScale;
        float width = 320f * unit, height = 26f * unit, border = Mathf.Max(1f, 3f * unit);
        float margin = healthBarMargin * unit;
        Rect outer = new Rect(margin, margin, width, height);
        Color previous = GUI.color;
        // Dark frame, empty track, then the fill (red when low, green when full).
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(outer, Texture2D.whiteTexture);
        Rect inner = new Rect(outer.x + border, outer.y + border, outer.width - border * 2f, outer.height - border * 2f);
        GUI.color = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        GUI.DrawTexture(inner, Texture2D.whiteTexture);
        GUI.color = Color.Lerp(new Color(0.9f, 0.15f, 0.15f), new Color(0.2f, 0.85f, 0.3f), health.Fraction);
        GUI.DrawTexture(new Rect(inner.x, inner.y, inner.width * health.Fraction, inner.height), Texture2D.whiteTexture);
        // Soft highlight on the top half for a bit of depth.
        GUI.color = new Color(1f, 1f, 1f, 0.12f);
        GUI.DrawTexture(new Rect(inner.x, inner.y, inner.width * health.Fraction, inner.height * 0.45f), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private void DrawRunTimer()
    {
        if (timer == null) timer = GetComponent<RunTimer>();
        // Always shown while playing (hidden on the title screen). Reads 00:00.00 at spawn until the run starts.
        if (timer == null) return;
        if (timerStyle == null)
            timerStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontStyle = FontStyle.Bold, wordWrap = false };
        float unit = Screen.height / 1080f * timerScale;
        timerStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(44f * unit));
        float margin = timerMargin * unit;
        string text = RunTimer.Format(timer.IsRunning ? timer.ElapsedSeconds : 0d);
        float shadow = Mathf.Max(1f, 2.5f * unit);
        // Fixed-width layout like a digital clock: every digit gets the same slot width,
        // so the timer never shifts as the numbers change. Laid out from the right edge.
        timerStyle.alignment = TextAnchor.UpperCenter;
        float digitWidth = 0f;
        for (char c = '0'; c <= '9'; c++)
            digitWidth = Mathf.Max(digitWidth, timerStyle.CalcSize(new GUIContent(c.ToString())).x);
        float lineHeight = timerStyle.fontSize * 1.5f;
        float x = Screen.width - margin;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            string character = text[i].ToString();
            float slot = char.IsDigit(text[i]) ? digitWidth : timerStyle.CalcSize(new GUIContent(character)).x;
            x -= slot;
            Rect cell = new Rect(x, margin, slot, lineHeight);
            timerStyle.normal.textColor = Shadow;
            GUI.Label(new Rect(cell.x + shadow, cell.y + shadow, cell.width, cell.height), character, timerStyle);
            timerStyle.normal.textColor = timerColor;
            GUI.Label(cell, character, timerStyle);
        }
    }

    private void DrawWaterAnnouncements()
    {
        WaterAnnouncements.Prune();
        if (announcementStyle == null)
            announcementStyle = new GUIStyle(GUI.skin.label) {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                wordWrap = true
            };
        announcementStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height / 32f), 18, 36);
        var messages = WaterAnnouncements.Messages;
        Color original = GUI.color;
        float width = Mathf.Min(Screen.width - 24f, 1000f);
        float y = Mathf.Max(245f, Screen.height * 0.14f);
        for (int i = 0; i < messages.Count; i++)
        {
            string text = messages[i].text;
            float height = Mathf.Max(48f, announcementStyle.CalcHeight(new GUIContent(text), width));
            Rect rect = new Rect((Screen.width - width) * 0.5f, y, width, height);
            float alpha = Mathf.Clamp01((messages[i].expiresAt - Time.unscaledTime) / 0.5f);
            announcementStyle.normal.textColor = Color.black;
            GUI.color = new Color(1f, 1f, 1f, original.a * alpha * 0.9f);
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, announcementStyle);
            announcementStyle.normal.textColor = new Color(0.12f, 0.55f, 1f, 1f);
            GUI.color = new Color(1f, 1f, 1f, original.a * alpha);
            GUI.Label(rect, text, announcementStyle);
            y += height;
        }
        GUI.color = original;
    }
}
