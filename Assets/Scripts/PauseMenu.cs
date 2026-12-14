using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// Esc menu: pauses the whole game (time, physics, timers, audio) and offers
// RESUME, CROSSHAIR (live sliders with preview), CONTROLS (click a control, press a key to rebind) and EXIT.
// Crosshair settings and key bindings are saved and come back after restarting the game.
//
// No setup needed: it adds itself to the scene automatically.
[DefaultExecutionOrder(-400)]
[DisallowMultipleComponent]
public class PauseMenu : MonoBehaviour
{
    public static bool IsPaused { get; private set; }

    [Header("Look")]
    public Color accentColor = new Color(0.12f, 0.55f, 1f, 1f); // Same blue as the title and wave popups.
    public Color panelColor = new Color(0.03f, 0.08f, 0.16f, 0.88f);

    private enum Page { Main, Crosshair, Controls }
    private Page page;
    private PlayerMovement player;
    private ParkourHUD hud;
    private float previousTimeScale = 1f;
    private bool waitingForKey;
    private GameAction rebindingAction;
    private int relockFrames; // Keep re-locking the cursor for a few frames after resuming.

    // Styles / textures (built on first OnGUI).
    private GUIStyle titleStyle, buttonStyle, labelStyle, valueStyle, hintStyle, keyStyle, keyWaitingStyle,
                     toggleOnStyle, toggleOffStyle, sliderStyle, thumbStyle, swatchStyle, panelStyle;
    private Texture2D buttonTex, buttonHoverTex, buttonActiveTex, panelTex, trackTex, thumbTex, thumbHoverTex,
                      keyWaitingTex, toggleOnTex, swatchFrameTex;
    private static readonly Color Shadow = new Color(0f, 0f, 0f, 0.8f);
    private static readonly Color[] Swatches =
    {
        Color.white, new Color(0.12f, 0.75f, 1f), new Color(0.2f, 1f, 0.35f), new Color(1f, 0.25f, 0.25f),
        new Color(1f, 0.9f, 0.2f), new Color(0f, 1f, 1f), new Color(1f, 0.3f, 1f), new Color(1f, 0.55f, 0.1f),
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<PauseMenu>() != null) return;
        if (FindFirstObjectByType<PlayerMovement>() == null) return; // Only in scenes with a player.
        new GameObject("Pause Menu").AddComponent<PauseMenu>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { IsPaused = false; }

    private void FindPlayer()
    {
        if (player == null) player = FindFirstObjectByType<PlayerMovement>();
        if (hud == null && player != null) hud = player.GetComponent<ParkourHUD>();
    }

    private void Update()
    {
        FindPlayer();
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        bool escape = keyboard.escapeKey.wasPressedThisFrame;

        if (!IsPaused)
        {
            // The Unity editor frees the mouse whenever Esc is pressed, after our lock. Re-apply the
            // lock for a few frames after resuming so the game properly takes the mouse back.
            if (relockFrames > 0)
            {
                relockFrames--;
                if (Application.isFocused) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            }
            // Only while actually playing (not on the title screen).
            else if (escape && player != null && player.isActiveAndEnabled) Pause();
            return;
        }

        if (waitingForKey)
        {
            if (escape) { waitingForKey = false; return; } // Cancel rebinding.
            foreach (KeyControl key in keyboard.allKeys)
            {
                if (key == null || !key.wasPressedThisFrame || key.keyCode == Key.Escape) continue;
                KeyBindings.Set(rebindingAction, key.keyCode);
                waitingForKey = false;
                break;
            }
            return;
        }

        if (escape)
        {
            if (page != Page.Main) GoBack();
            else Resume();
        }
        // Keep the cursor free while the menu is open.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;
        page = Page.Main;
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;          // Stops movement, physics, waves, timers and animations.
        AudioListener.pause = true;   // Pauses all game sounds.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Resume()
    {
        if (!IsPaused) return;
        if (hud != null) hud.SaveCrosshairSettings();
        IsPaused = false;
        waitingForKey = false;
        Time.timeScale = previousTimeScale;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        relockFrames = 5;
    }

    private void LateUpdate()
    {
        // Same frame as resuming: lock again after the editor's own Esc handling.
        if (!IsPaused && relockFrames > 0 && Application.isFocused)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // Saves settings, then closes the game (in the editor it stops Play mode instead).
    public void ExitGame()
    {
        if (hud != null) hud.SaveCrosshairSettings();
        PlayerPrefs.Save();
        Time.timeScale = previousTimeScale;
        AudioListener.pause = false;
        IsPaused = false;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void GoBack()
    {
        if (page == Page.Crosshair && hud != null) hud.SaveCrosshairSettings();
        waitingForKey = false;
        page = Page.Main;
    }

    private void OnDisable()
    {
        if (IsPaused) { Time.timeScale = previousTimeScale; AudioListener.pause = false; IsPaused = false; }
    }

    private void OnApplicationQuit() { if (hud != null) hud.SaveCrosshairSettings(); }

    // ---------------- Drawing ----------------
    private float U => Screen.height / 1080f;

    private void OnGUI()
    {
        if (!IsPaused) return;
        EnsureStyles();
        GUI.depth = -200;
        // Dim the game behind the menu.
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0.02f, 0.06f, 0.55f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;

        ScaleStyles();
        switch (page)
        {
            case Page.Main: DrawMain(); break;
            case Page.Crosshair: DrawCrosshairPage(); break;
            case Page.Controls: DrawControlsPage(); break;
        }
    }

    private void DrawMain()
    {
        // Title + three buttons, centred as one block both horizontally and vertically.
        float w = 480f * U, bh = 78f * U, gap = 22f * U, titleH = 130f * U, titleGap = 20f * U;
        float total = titleH + titleGap + bh * 4f + gap * 3f;
        float x = (Screen.width - w) * 0.5f, top = (Screen.height - total) * 0.5f;
        DrawShadowed(new Rect(0f, top, Screen.width, titleH), "PAUSED", titleStyle, accentColor, 4f * U);
        float y = top + titleH + titleGap;
        if (GUI.Button(new Rect(x, y, w, bh), "RESUME", buttonStyle)) Resume();
        y += bh + gap;
        if (GUI.Button(new Rect(x, y, w, bh), "CROSSHAIR", buttonStyle)) page = Page.Crosshair;
        y += bh + gap;
        if (GUI.Button(new Rect(x, y, w, bh), "CONTROLS", buttonStyle)) page = Page.Controls;
        y += bh + gap;
        if (GUI.Button(new Rect(x, y, w, bh), "EXIT", buttonStyle)) ExitGame();
    }

    private void DrawCrosshairPage()
    {
        // The settings panel and the preview are centred together as one group on the screen.
        float panelW = 700f * U, panelH = 900f * U, previewSize = 300f * U, groupGap = 40f * U;
        float groupX = (Screen.width - (panelW + groupGap + previewSize)) * 0.5f;
        Rect panel = new Rect(groupX, (Screen.height - panelH) * 0.5f, panelW, panelH);
        DrawPanel(panel);
        DrawShadowed(new Rect(panel.x, panel.y + 18f * U, panel.width, 70f * U), "CROSSHAIR", titleStyle, accentColor, 3f * U);

        float pad = 36f * U, rowH = 50f * U;
        float x = panel.x + pad, w = panel.width - pad * 2f, y = panel.y + 110f * U;
        if (hud == null) { GUI.Label(new Rect(x, y, w, rowH), "No ParkourHUD found on the Player.", labelStyle); }
        else
        {
            hud.showCrosshair = ToggleRow(ref y, x, w, rowH, "Show Crosshair", hud.showCrosshair);
            hud.crosshairLength = SliderRow(ref y, x, w, rowH, "Length", hud.crosshairLength, 0f, 40f, "0.0");
            hud.crosshairThickness = SliderRow(ref y, x, w, rowH, "Thickness", hud.crosshairThickness, 0.5f, 10f, "0.0");
            hud.crosshairGap = SliderRow(ref y, x, w, rowH, "Gap", hud.crosshairGap, 0f, 30f, "0.0");
            hud.crosshairOpacity = SliderRow(ref y, x, w, rowH, "Opacity", hud.crosshairOpacity, 0f, 1f, "0.00");
            hud.tStyle = ToggleRow(ref y, x, w, rowH, "T Style", hud.tStyle);
            hud.centerDot = ToggleRow(ref y, x, w, rowH, "Center Dot", hud.centerDot);
            hud.centerDotSize = SliderRow(ref y, x, w, rowH, "Dot Size", hud.centerDotSize, 0.5f, 10f, "0.0");
            hud.crosshairOutline = ToggleRow(ref y, x, w, rowH, "Outline", hud.crosshairOutline);
            hud.outlineThickness = SliderRow(ref y, x, w, rowH, "Outline Thickness", hud.outlineThickness, 0.5f, 4f, "0.0");
            hud.crosshairColor = SwatchRow(ref y, x, w, rowH, "Color", hud.crosshairColor);
            hud.crosshairGrappleColor = SwatchRow(ref y, x, w, rowH, "Grapple Color", hud.crosshairGrappleColor);
        }

        float bw = (w - 20f * U) * 0.5f, bh = 64f * U, by = panel.yMax - bh - 28f * U;
        if (GUI.Button(new Rect(x, by, bw, bh), "RESET", buttonStyle) && hud != null) hud.ResetCrosshairDefaults();
        if (GUI.Button(new Rect(x + bw + 20f * U, by, bw, bh), "BACK", buttonStyle)) GoBack();

        // Live preview on the right: normal and grapple colour, over light and dark backgrounds.
        if (hud != null)
        {
            float size = previewSize;
            Rect preview = new Rect(panel.xMax + groupGap, Screen.height * 0.5f - size, size, size * 2f);
            DrawPanel(preview);
            Color previous = GUI.color;
            GUI.color = new Color(0.55f, 0.75f, 0.9f, 1f);
            GUI.DrawTexture(new Rect(preview.x + 16f * U, preview.y + 16f * U, size - 32f * U, size - 32f * U), Texture2D.whiteTexture);
            GUI.color = new Color(0.12f, 0.16f, 0.2f, 1f);
            GUI.DrawTexture(new Rect(preview.x + 16f * U, preview.y + size + 16f * U, size - 32f * U, size - 32f * U), Texture2D.whiteTexture);
            GUI.color = previous;
            if (hud.showCrosshair)
            {
                hud.DrawCrosshairAt(new Vector2(preview.center.x, preview.y + size * 0.5f), false);
                hud.DrawCrosshairAt(new Vector2(preview.center.x, preview.y + size * 1.5f), true);
            }
            GUI.Label(new Rect(preview.x, preview.y + size - 52f * U, size, 30f * U), "Normal", hintStyle);
            GUI.Label(new Rect(preview.x, preview.yMax - 52f * U, size, 30f * U), "Grapple in reach", hintStyle);
        }
    }

    private void DrawControlsPage()
    {
        GameAction[] actions = KeyBindings.Actions;
        float rowH = 56f * U, gap = 10f * U, pad = 40f * U;
        float headerH = 100f * U, hintH = 50f * U, footerH = 120f * U;
        float panelW = 760f * U;
        float panelH = headerH + hintH + actions.Length * (rowH + gap) + footerH;
        Rect panel = new Rect((Screen.width - panelW) * 0.5f, (Screen.height - panelH) * 0.5f, panelW, panelH);
        DrawPanel(panel);
        DrawShadowed(new Rect(panel.x, panel.y + 18f * U, panel.width, 70f * U), "CONTROLS", titleStyle, accentColor, 3f * U);
        float x = panel.x + pad, w = panel.width - pad * 2f, y = panel.y + headerH;
        GUI.Label(new Rect(x, y, w, 34f * U),
            waitingForKey ? "Press a key for \"" + KeyBindings.Label(rebindingAction) + "\"   (Esc to cancel)"
                          : "Click a control, then press the new key.", hintStyle);
        y += hintH;

        float keyW = 280f * U;
        foreach (GameAction action in actions)
        {
            GUI.Label(new Rect(x, y, w - keyW - 20f * U, rowH), KeyBindings.Label(action), labelStyle);
            bool waitingThis = waitingForKey && rebindingAction == action;
            string text = waitingThis ? "Press a key..." : KeyBindings.KeyName(action);
            if (GUI.Button(new Rect(x + w - keyW, y, keyW, rowH), text, waitingThis ? keyWaitingStyle : keyStyle) && !waitingForKey)
            {
                rebindingAction = action;
                waitingForKey = true;
            }
            y += rowH + gap;
        }

        float bw = (w - 20f * U) * 0.5f, bh = 64f * U, by = panel.yMax - bh - 28f * U;
        if (GUI.Button(new Rect(x, by, bw, bh), "RESET DEFAULTS", buttonStyle)) { waitingForKey = false; KeyBindings.ResetToDefaults(); }
        if (GUI.Button(new Rect(x + bw + 20f * U, by, bw, bh), "BACK", buttonStyle)) GoBack();
    }

    // ---------------- Row helpers ----------------
    private float SliderRow(ref float y, float x, float w, float h, string label, float value, float min, float max, string format)
    {
        float labelW = w * 0.38f, valueW = 80f * U;
        GUI.Label(new Rect(x, y, labelW, h), label, labelStyle);
        Rect slider = new Rect(x + labelW, y + (h - thumbStyle.fixedHeight) * 0.5f, w - labelW - valueW - 12f * U, thumbStyle.fixedHeight);
        value = GUI.HorizontalSlider(slider, value, min, max, sliderStyle, thumbStyle);
        GUI.Label(new Rect(x + w - valueW, y, valueW, h), value.ToString(format), valueStyle);
        y += h;
        return value;
    }

    private bool ToggleRow(ref float y, float x, float w, float h, string label, bool value)
    {
        float labelW = w * 0.38f, toggleW = 130f * U;
        GUI.Label(new Rect(x, y, labelW, h), label, labelStyle);
        if (GUI.Button(new Rect(x + labelW, y + h * 0.12f, toggleW, h * 0.76f), value ? "ON" : "OFF", value ? toggleOnStyle : toggleOffStyle))
            value = !value;
        y += h;
        return value;
    }

    private Color SwatchRow(ref float y, float x, float w, float h, string label, Color value)
    {
        float labelW = w * 0.38f;
        GUI.Label(new Rect(x, y, labelW, h), label, labelStyle);
        float size = h * 0.7f, spacing = 8f * U, sx = x + labelW;
        Color previous = GUI.color;
        foreach (Color swatch in Swatches)
        {
            Rect r = new Rect(sx, y + (h - size) * 0.5f, size, size);
            bool selected = Approximately(swatch, value);
            if (selected) { GUI.color = Color.white; GUI.DrawTexture(new Rect(r.x - 3f * U, r.y - 3f * U, r.width + 6f * U, r.height + 6f * U), swatchFrameTex); }
            GUI.color = swatch;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = previous;
            if (GUI.Button(r, GUIContent.none, swatchStyle)) value = new Color(swatch.r, swatch.g, swatch.b, value.a <= 0f ? 1f : value.a);
            sx += size + spacing;
        }
        GUI.color = previous;
        y += h;
        return value;
    }

    private static bool Approximately(Color a, Color b) =>
        Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f;

    // Draws a panel with only its corners rounded (the image is 9-sliced, not stretched).
    private void DrawPanel(Rect rect)
    {
        if (Event.current.type == EventType.Repaint) panelStyle.Draw(rect, false, false, false, false);
    }

    private static void DrawShadowed(Rect rect, string text, GUIStyle style, Color color, float offset)
    {
        if (Event.current.type != EventType.Repaint) return;
        var content = new GUIContent(text);
        style.normal.textColor = Shadow;
        style.Draw(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), content, false, false, false, false);
        style.normal.textColor = color;
        style.Draw(rect, content, false, false, false, false);
    }

    // ---------------- Styles ----------------
    private void ScaleStyles()
    {
        titleStyle.fontSize = Mathf.RoundToInt(64f * U);
        buttonStyle.fontSize = Mathf.RoundToInt(32f * U);
        labelStyle.fontSize = valueStyle.fontSize = Mathf.RoundToInt(24f * U);
        hintStyle.fontSize = Mathf.RoundToInt(20f * U);
        keyStyle.fontSize = keyWaitingStyle.fontSize = Mathf.RoundToInt(24f * U);
        toggleOnStyle.fontSize = toggleOffStyle.fontSize = Mathf.RoundToInt(22f * U);
        thumbStyle.fixedWidth = thumbStyle.fixedHeight = Mathf.Round(26f * U);
        sliderStyle.fixedHeight = thumbStyle.fixedHeight;
        int b = Mathf.Max(4, Mathf.RoundToInt(16f * U));
        buttonStyle.border = keyStyle.border = keyWaitingStyle.border = toggleOnStyle.border = toggleOffStyle.border = new RectOffset(b, b, b, b);
        // Panel texture corners are 22 px of a 64 px image; keep them that size on screen.
        int pb = 24;
        panelStyle.border = new RectOffset(pb, pb, pb, pb);
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;
        Color rim = new Color(0.35f, 0.75f, 1f, 1f);
        Color buttonFill = new Color(0.04f, 0.12f, 0.24f, 0.9f);
        buttonTex = Rounded(buttonFill, rim, 18);
        buttonHoverTex = Rounded(new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f), Color.white, 18);
        buttonActiveTex = Rounded(Color.Lerp(accentColor, Color.black, 0.35f), Color.white, 18);
        keyWaitingTex = Rounded(new Color(0.95f, 0.75f, 0.15f, 0.95f), Color.white, 18);
        toggleOnTex = Rounded(new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f), rim, 18);
        panelTex = Rounded(panelColor, new Color(rim.r, rim.g, rim.b, 0.6f), 22);
        trackTex = Track(new Color(0.15f, 0.25f, 0.38f, 1f));
        thumbTex = Rounded(accentColor, Color.white, 31);
        thumbHoverTex = Rounded(Color.Lerp(accentColor, Color.white, 0.35f), Color.white, 31);
        swatchFrameTex = Texture2D.whiteTexture;

        titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };
        buttonStyle = MakeButton(buttonTex, buttonHoverTex, buttonActiveTex, new Color(0.85f, 0.93f, 1f));
        keyStyle = MakeButton(buttonTex, buttonHoverTex, buttonActiveTex, Color.white);
        keyWaitingStyle = MakeButton(keyWaitingTex, keyWaitingTex, keyWaitingTex, new Color(0.1f, 0.08f, 0f));
        toggleOnStyle = MakeButton(toggleOnTex, buttonHoverTex, buttonActiveTex, Color.white);
        toggleOffStyle = MakeButton(buttonTex, buttonHoverTex, buttonActiveTex, new Color(0.6f, 0.7f, 0.8f));
        labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
        labelStyle.normal.textColor = labelStyle.hover.textColor = Color.white;
        valueStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Normal };
        valueStyle.normal.textColor = valueStyle.hover.textColor = new Color(0.75f, 0.88f, 1f);
        hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic, wordWrap = true };
        hintStyle.normal.textColor = hintStyle.hover.textColor = new Color(0.8f, 0.9f, 1f);
        sliderStyle = new GUIStyle(GUI.skin.horizontalSlider) { border = new RectOffset(12, 12, 0, 0), padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
        sliderStyle.normal.background = sliderStyle.hover.background = sliderStyle.active.background = sliderStyle.focused.background = trackTex;
        thumbStyle = new GUIStyle(GUI.skin.horizontalSliderThumb) { border = new RectOffset(0, 0, 0, 0), padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
        thumbStyle.normal.background = thumbStyle.focused.background = thumbTex;
        thumbStyle.hover.background = thumbStyle.active.background = thumbHoverTex;
        swatchStyle = new GUIStyle(GUIStyle.none);
        panelStyle = new GUIStyle(GUIStyle.none);
        panelStyle.normal.background = panelTex;
    }

    private static GUIStyle MakeButton(Texture2D normal, Texture2D hover, Texture2D active, Color text)
    {
        var style = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, padding = new RectOffset(10, 10, 4, 4) };
        style.normal.background = style.focused.background = normal;
        style.hover.background = hover;
        style.active.background = active;
        style.normal.textColor = style.focused.textColor = text;
        style.hover.textColor = style.active.textColor = Color.white;
        style.onNormal = style.normal; style.onHover = style.hover; style.onActive = style.active;
        return style;
    }

    // Rounded rectangle with a rim, used for buttons, panels and the slider thumb.
    private static Texture2D Rounded(Color fill, Color border, int radius)
    {
        const int size = 64;
        const float borderWidth = 3f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy)) - radius;
                float alpha = Mathf.Clamp01(0.5f - d);
                float rimAmount = Mathf.Clamp01(d + borderWidth + 0.5f);
                Color body = Color.Lerp(fill, Color.Lerp(fill, Color.white, 0.15f), y / (float)size);
                Color c = Color.Lerp(body, border, rimAmount);
                c.a *= alpha;
                pixels[y * size + x] = c;
            }
        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    // Thin rounded bar in the middle of the texture, so the slider track looks slim next to the round thumb.
    private static Texture2D Track(Color color)
    {
        const int width = 32, height = 32;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float dy = Mathf.Abs(y + 0.5f - height * 0.5f);
                float alpha = Mathf.Clamp01(4.5f - dy);
                texture.SetPixel(x, y, new Color(color.r, color.g, color.b, color.a * alpha));
            }
        texture.Apply();
        return texture;
    }

    private void OnDestroy()
    {
        foreach (Texture2D t in new[] { buttonTex, buttonHoverTex, buttonActiveTex, panelTex, trackTex, thumbTex, thumbHoverTex, keyWaitingTex, toggleOnTex })
            if (t != null) Destroy(t);
    }
}
