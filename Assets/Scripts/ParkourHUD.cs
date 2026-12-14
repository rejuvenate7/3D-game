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

    [Header("Crosshair (screen centre)")]
    public bool showCrosshair = true;
    [Tooltip("Colour normally.")]
    public Color crosshairColor = Color.white;
    [Tooltip("Colour when aiming at something you can grapple (E).")]
    public Color crosshairGrappleColor = new Color(0.12f, 0.75f, 1f, 1f);
    [Range(0f, 1f)] public float crosshairOpacity = 0.9f;
    [Tooltip("Length of each arm, in pixels (at 1080p; scales with resolution).")]
    [Range(0f, 40f)] public float crosshairLength = 9f;
    [Tooltip("Thickness of each arm, in pixels.")]
    [Range(0.5f, 10f)] public float crosshairThickness = 2.5f;
    [Tooltip("Empty space between the centre and each arm, in pixels. 0 = arms touch.")]
    [Range(0f, 30f)] public float crosshairGap = 4f;
    [Tooltip("Hide the top arm for a 'T' shaped crosshair.")]
    public bool tStyle = false;
    public bool centerDot = true;
    [Range(0.5f, 10f)] public float centerDotSize = 2f;
    [Tooltip("Dark outline around the crosshair, for visibility on bright backgrounds.")]
    public bool crosshairOutline = false;
    [Range(0.5f, 4f)] public float outlineThickness = 1f;
    public Color outlineColor = new Color(0f, 0f, 0f, 0.8f);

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
        CaptureInspectorDefaults(); // The values set in the Inspector are the "Reset" defaults.
        LoadCrosshairSettings();
        player = GetComponent<PlayerMovement>();
        health = GetComponent<PlayerHealth>();
        timer = GetComponent<RunTimer>();
    }

    private void OnGUI()
    {
        // Hidden while the player is frozen (for example on the title screen).
        if (player == null || !player.isActiveAndEnabled) return;
        DrawCrosshair();
        DrawHealthBar();
        DrawRunTimer();
        DrawWaterAnnouncements();
    }

    // Customisable "+" crosshair (length, thickness, gap, T-style, centre dot, outline).
    // It turns the grapple colour when a grapple point is in reach, so you know E will attach.
    private void DrawCrosshair()
    {
        if (!showCrosshair || PauseMenu.IsPaused) return;
        DrawCrosshairAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), player.CanGrapple);
    }

    // Also used by the pause menu to show a live preview of the crosshair settings.
    public void DrawCrosshairAt(Vector2 c, bool grappleColor)
    {
        // Everything is worked out in real screen pixels and snapped to whole pixels, so the crosshair
        // is sharp and identical wherever it is drawn (game, preview) and on high-DPI / scaled displays.
        const float ppp = 1f; // In-game GUI coordinates are already screen pixels.
        float unit = Screen.height / 1080f;                       // Sizes are "pixels at 1080p".
        float arm = Px(crosshairLength * unit, 0f);
        float gap = Px(crosshairGap * unit, 0f);
        float thick = Px(crosshairThickness * unit, 1f);
        float dot = Px(centerDotSize * unit, 1f);
        // Centre on a whole pixel (consistent rounding, so two previews never differ by 1 px).
        float cx = Mathf.Floor(c.x * ppp + 0.5f), cy = Mathf.Floor(c.y * ppp + 0.5f);
        float half = Mathf.Floor(thick * 0.5f), odd = thick % 2f;
        float dotHalf = Mathf.Floor(dot * 0.5f);
        Color color = grappleColor ? crosshairGrappleColor : crosshairColor;
        color.a *= crosshairOpacity;

        var shapes = new System.Collections.Generic.List<Rect>(5); // In screen pixels.
        if (arm > 0f)
        {
            shapes.Add(new Rect(cx + half + odd + gap, cy - half, arm, thick)); // right
            shapes.Add(new Rect(cx - half - gap - arm, cy - half, arm, thick)); // left
            shapes.Add(new Rect(cx - half, cy + half + odd + gap, thick, arm)); // down
            if (!tStyle) shapes.Add(new Rect(cx - half, cy - half - gap - arm, thick, arm)); // up
        }
        if (centerDot) shapes.Add(new Rect(cx - dotHalf, cy - dotHalf, dot, dot));

        Color previous = GUI.color;
        if (crosshairOutline)
        {
            float o = Px(outlineThickness * unit, 1f);
            GUI.color = new Color(outlineColor.r, outlineColor.g, outlineColor.b, outlineColor.a * crosshairOpacity);
            foreach (Rect r in shapes) DrawPixels(new Rect(r.x - o, r.y - o, r.width + o * 2f, r.height + o * 2f), ppp);
        }
        GUI.color = color;
        foreach (Rect r in shapes) DrawPixels(r, ppp);
        GUI.color = previous;
    }

    // Rounds a size to whole screen pixels (half rounds up, never Unity's round-to-even).
    private static float Px(float value, float minimum) => Mathf.Max(minimum, Mathf.Floor(value + 0.5f));

    // Draws a rectangle given in screen pixels, converting back to GUI points.
    private static void DrawPixels(Rect pixels, float ppp) =>
        GUI.DrawTexture(new Rect(pixels.x / ppp, pixels.y / ppp, pixels.width / ppp, pixels.height / ppp), Texture2D.whiteTexture);

    // ---------- Saving crosshair settings (kept between game sessions) ----------
    private const string CrosshairPrefix = "ParkourIslands.Crosshair.";

    public void SaveCrosshairSettings()
    {
        PlayerPrefs.SetInt(CrosshairPrefix + "Saved", 1);
        PlayerPrefs.SetInt(CrosshairPrefix + "Show", showCrosshair ? 1 : 0);
        PlayerPrefs.SetString(CrosshairPrefix + "Color", ColorUtility.ToHtmlStringRGBA(crosshairColor));
        PlayerPrefs.SetString(CrosshairPrefix + "GrappleColor", ColorUtility.ToHtmlStringRGBA(crosshairGrappleColor));
        PlayerPrefs.SetFloat(CrosshairPrefix + "Opacity", crosshairOpacity);
        PlayerPrefs.SetFloat(CrosshairPrefix + "Length", crosshairLength);
        PlayerPrefs.SetFloat(CrosshairPrefix + "Thickness", crosshairThickness);
        PlayerPrefs.SetFloat(CrosshairPrefix + "Gap", crosshairGap);
        PlayerPrefs.SetInt(CrosshairPrefix + "TStyle", tStyle ? 1 : 0);
        PlayerPrefs.SetInt(CrosshairPrefix + "Dot", centerDot ? 1 : 0);
        PlayerPrefs.SetFloat(CrosshairPrefix + "DotSize", centerDotSize);
        PlayerPrefs.SetInt(CrosshairPrefix + "Outline", crosshairOutline ? 1 : 0);
        PlayerPrefs.SetFloat(CrosshairPrefix + "OutlineThickness", outlineThickness);
        PlayerPrefs.Save();
    }

    private void LoadCrosshairSettings()
    {
        if (PlayerPrefs.GetInt(CrosshairPrefix + "Saved", 0) != 1) return; // Nothing saved yet: keep Inspector values.
        showCrosshair = PlayerPrefs.GetInt(CrosshairPrefix + "Show", 1) == 1;
        if (ColorUtility.TryParseHtmlString("#" + PlayerPrefs.GetString(CrosshairPrefix + "Color", ""), out Color c)) crosshairColor = c;
        if (ColorUtility.TryParseHtmlString("#" + PlayerPrefs.GetString(CrosshairPrefix + "GrappleColor", ""), out Color g)) crosshairGrappleColor = g;
        crosshairOpacity = PlayerPrefs.GetFloat(CrosshairPrefix + "Opacity", crosshairOpacity);
        crosshairLength = PlayerPrefs.GetFloat(CrosshairPrefix + "Length", crosshairLength);
        crosshairThickness = PlayerPrefs.GetFloat(CrosshairPrefix + "Thickness", crosshairThickness);
        crosshairGap = PlayerPrefs.GetFloat(CrosshairPrefix + "Gap", crosshairGap);
        tStyle = PlayerPrefs.GetInt(CrosshairPrefix + "TStyle", 0) == 1;
        centerDot = PlayerPrefs.GetInt(CrosshairPrefix + "Dot", 1) == 1;
        centerDotSize = PlayerPrefs.GetFloat(CrosshairPrefix + "DotSize", centerDotSize);
        crosshairOutline = PlayerPrefs.GetInt(CrosshairPrefix + "Outline", 0) == 1;
        outlineThickness = PlayerPrefs.GetFloat(CrosshairPrefix + "OutlineThickness", outlineThickness);
    }

    // Defaults = whatever is set on this component in the Inspector (captured before saved settings load).
    private struct CrosshairDefaults
    {
        public bool show, tStyle, dot, outline;
        public Color color, grappleColor;
        public float opacity, length, thickness, gap, dotSize, outlineThickness;
    }
    private CrosshairDefaults defaults;

    private void CaptureInspectorDefaults()
    {
        defaults = new CrosshairDefaults
        {
            show = showCrosshair, color = crosshairColor, grappleColor = crosshairGrappleColor, opacity = crosshairOpacity,
            length = crosshairLength, thickness = crosshairThickness, gap = crosshairGap, tStyle = tStyle,
            dot = centerDot, dotSize = centerDotSize, outline = crosshairOutline, outlineThickness = outlineThickness,
        };
    }

    public void ResetCrosshairDefaults()
    {
        showCrosshair = defaults.show;
        crosshairColor = defaults.color;
        crosshairGrappleColor = defaults.grappleColor;
        crosshairOpacity = defaults.opacity;
        crosshairLength = defaults.length;
        crosshairThickness = defaults.thickness;
        crosshairGap = defaults.gap;
        tStyle = defaults.tStyle;
        centerDot = defaults.dot;
        centerDotSize = defaults.dotSize;
        crosshairOutline = defaults.outline;
        outlineThickness = defaults.outlineThickness;
        SaveCrosshairSettings();
    }

    // Right-click the component (or its ⋮ menu) to forget the player's saved crosshair,
    // so the Inspector values are used again next time you press Play.
    [ContextMenu("Clear Saved Crosshair Settings")]
    private void ClearSavedCrosshair()
    {
        foreach (string key in new[] { "Saved", "Show", "Color", "GrappleColor", "Opacity", "Length", "Thickness", "Gap",
                                       "TStyle", "Dot", "DotSize", "Outline", "OutlineThickness" })
            PlayerPrefs.DeleteKey(CrosshairPrefix + key);
        PlayerPrefs.Save();
        Debug.Log("Saved crosshair settings cleared. The Inspector values will be used.");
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
            // Drawn as plain text (not a GUI label), so hovering the mouse over it changes nothing.
            if (Event.current.type == EventType.Repaint)
            {
                GUIContent content = new GUIContent(text);
                announcementStyle.normal.textColor = Color.black;
                GUI.color = new Color(1f, 1f, 1f, original.a * alpha * 0.9f);
                announcementStyle.Draw(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), content, false, false, false, false);
                announcementStyle.normal.textColor = new Color(0.12f, 0.55f, 1f, 1f);
                GUI.color = new Color(1f, 1f, 1f, original.a * alpha);
                announcementStyle.Draw(rect, content, false, false, false, false);
            }
            y += height;
        }
        GUI.color = original;
    }
}
