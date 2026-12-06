using UnityEngine;

// Title screen inside the game scene (no separate scene needed).
// While the menu is open the player is frozen, the HUD is hidden and the player's own
// camera slowly orbits a location you choose. PLAY fades into the game at the normal
// spawn point; EXIT closes the game.
//
// Setup: create an empty GameObject in SampleScene, add this component, and move the
// object to the spot the camera should orbit (or assign Orbit Center).
[DefaultExecutionOrder(-500)]
[DisallowMultipleComponent]
public class TitleScreen : MonoBehaviour
{
    [Header("General")]
    public string gameTitle = "Parkour Islands";
    [Tooltip("Show the title screen when the scene starts. Turn off to skip it while testing.")]
    public bool showOnStart = true;
    [Tooltip("Empty finds the Player automatically.")]
    public PlayerMovement player;

    [Header("Background camera orbit")]
    [Tooltip("The point the camera circles around. Empty uses this object's position.")]
    public Transform orbitCenter;
    [Min(1f)] public float orbitDistance = 45f;
    public float orbitHeight = 20f;
    [Tooltip("Degrees per second. Negative orbits the other way.")]
    public float orbitSpeed = 6f;
    [Tooltip("Aim this far above the orbit center.")]
    public float lookHeightOffset = 0f;
    [Tooltip("Starting angle around the center, in degrees.")]
    public float startAngle = 0f;

    [Header("Look")]
    public Color titleColor = new Color(0.12f, 0.55f, 1f, 1f); // Same blue as the wave popups.
    public Color buttonColor = new Color(0.04f, 0.12f, 0.24f, 0.82f);
    public Color buttonHoverColor = new Color(0.12f, 0.55f, 1f, 0.95f);
    [Min(0.05f)] public float fadeSeconds = 0.35f;

    private enum State { Menu, FadingOut, FadingIn, Done }
    private State state = State.Done;
    private Camera playerCamera;
    private float angle, fade;
    private GUIStyle titleStyle, buttonStyle, subtitleStyle;
    private Texture2D normalTexture, hoverTexture, activeTexture, gradientTexture;
    private static readonly Color Shadow = new Color(0f, 0f, 0f, 0.85f);

    private void Awake()
    {
        if (player == null) player = FindFirstObjectByType<PlayerMovement>();
        if (player == null) { Debug.LogError("TitleScreen: no PlayerMovement found in the scene.", this); enabled = false; return; }
        playerCamera = player.GetComponentInChildren<Camera>();
        if (!showOnStart) return;
        // Freeze the player before its Start can lock the cursor. ParkourHUD hides itself while the player is disabled.
        player.enabled = false;
        angle = startAngle;
        state = State.Menu;
    }

    private void Update()
    {
        if (state == State.Menu || state == State.FadingOut)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        if (state == State.FadingOut)
        {
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime / fadeSeconds);
            if (fade >= 1f) BeginGame();
        }
        else if (state == State.FadingIn)
        {
            fade = Mathf.MoveTowards(fade, 0f, Time.unscaledDeltaTime / fadeSeconds);
            if (fade <= 0f) state = State.Done;
        }
    }

    private void LateUpdate()
    {
        if ((state != State.Menu && state != State.FadingOut) || playerCamera == null) return;
        // Orbit the player's own camera so all its rendering settings stay the same.
        angle += orbitSpeed * Time.unscaledDeltaTime;
        Vector3 center = orbitCenter != null ? orbitCenter.position : transform.position;
        Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, orbitHeight, -orbitDistance);
        Transform cam = playerCamera.transform;
        cam.position = center + offset;
        cam.LookAt(center + Vector3.up * lookHeightOffset);
    }

    // Kept public with the old names, so existing button hookups still work.
    public void StartGame()
    {
        if (state == State.Menu) { state = State.FadingOut; fade = 0f; }
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void BeginGame()
    {
        player.enabled = true;
        // RespawnAt puts the player at the normal spawn and resets the camera back onto the player.
        player.RespawnAt(player.StartSpawnPosition, player.StartSpawnRotation);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        state = State.FadingIn;
    }

    // ---------- Drawing ----------
    private void OnGUI()
    {
        if (state == State.Done) return;
        EnsureStyles();
        GUI.depth = -100;
        if (state == State.Menu || state == State.FadingOut) DrawMenu();
        if (fade > 0f)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, fade);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }

    private void DrawMenu()
    {
        float h = Screen.height, w = Screen.width;
        // Soft dark gradient at the bottom so the buttons stay readable over any scenery.
        GUI.DrawTexture(new Rect(0f, 0f, w, h), gradientTexture);

        // Title with a drop shadow and a gentle bob, like a floating island.
        titleStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(h / 7.5f), 40, 150);
        float bob = Mathf.Sin(Time.unscaledTime * 1.4f) * h * 0.006f;
        Rect titleRect = new Rect(0f, h * 0.17f + bob, w, titleStyle.fontSize * 1.4f);
        float shadow = Mathf.Max(3f, titleStyle.fontSize * 0.05f);
        DrawShadowed(titleRect, gameTitle, titleStyle, titleColor, shadow);

        subtitleStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(h / 38f), 14, 30);
        Rect subtitleRect = new Rect(0f, titleRect.yMax - titleStyle.fontSize * 0.1f, w, subtitleStyle.fontSize * 1.6f);
        DrawShadowed(subtitleRect, "Run. Climb. Outrun the waves.", subtitleStyle, new Color(0.85f, 0.93f, 1f, 1f), 2f);

        // Buttons.
        buttonStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(h / 24f), 18, 44);
        float bw = Mathf.Clamp(h * 0.34f, 240f, 460f);
        float bh = Mathf.Clamp(h * 0.085f, 50f, 96f);
        float gap = bh * 0.32f;
        float x = (w - bw) * 0.5f;
        float y = h * 0.56f;
        GUI.enabled = state == State.Menu;
        if (GUI.Button(new Rect(x, y, bw, bh), "PLAY", buttonStyle)) StartGame();
        if (GUI.Button(new Rect(x, y + bh + gap, bw, bh), "EXIT", buttonStyle)) QuitGame();
        GUI.enabled = true;
    }

    // Draws plain text that never reacts to the mouse (no hover highlight).
    private static void DrawShadowed(Rect rect, string text, GUIStyle style, Color color, float offset)
    {
        if (Event.current.type != EventType.Repaint) return;
        GUIContent content = new GUIContent(text);
        style.normal.textColor = Shadow;
        style.Draw(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), content, false, false, false, false);
        style.normal.textColor = color;
        style.Draw(rect, content, false, false, false, false);
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;
        titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow
        };
        subtitleStyle = new GUIStyle(titleStyle) { fontStyle = FontStyle.Italic };

        // Rounded "glass" buttons: dark navy with a blue rim, filling with the title blue on hover.
        Color rim = new Color(0.35f, 0.75f, 1f, 1f);
        normalTexture = MakeRoundedTexture(buttonColor, rim);
        hoverTexture = MakeRoundedTexture(buttonHoverColor, Color.white);
        activeTexture = MakeRoundedTexture(Color.Lerp(buttonHoverColor, Color.black, 0.35f), Color.white);
        gradientTexture = MakeGradientTexture();

        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold,
            border = new RectOffset(20, 20, 20, 20), padding = new RectOffset(10, 10, 6, 6)
        };
        buttonStyle.normal.background = normalTexture;
        buttonStyle.normal.textColor = new Color(0.8f, 0.92f, 1f, 1f);
        buttonStyle.hover.background = hoverTexture;
        buttonStyle.hover.textColor = Color.white;
        buttonStyle.active.background = activeTexture;
        buttonStyle.active.textColor = Color.white;
        buttonStyle.focused = buttonStyle.normal;
        buttonStyle.onNormal = buttonStyle.normal;
        buttonStyle.onHover = buttonStyle.hover;
        buttonStyle.onActive = buttonStyle.active;
    }

    private static Texture2D MakeRoundedTexture(Color fill, Color border)
    {
        const int size = 64, radius = 18;
        const float borderWidth = 3f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance outside the rounded rectangle (negative = inside).
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy)) - radius;
                float alpha = Mathf.Clamp01(0.5f - d);
                float rimAmount = Mathf.Clamp01(d + borderWidth + 0.5f);
                // Slight top-to-bottom sheen on the fill.
                Color body = Color.Lerp(fill, Color.Lerp(fill, Color.white, 0.18f), y / (float)size);
                Color c = Color.Lerp(body, border, rimAmount);
                c.a *= alpha;
                pixels[y * size + x] = c;
            }
        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    private static Texture2D MakeGradientTexture()
    {
        const int height = 64;
        var texture = new Texture2D(1, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        for (int y = 0; y < height; y++)
        {
            float t = y / (height - 1f); // 0 = bottom of the screen, 1 = top.
            float a = Mathf.Lerp(0.55f, 0f, Mathf.SmoothStep(0f, 1f, t * 1.6f)) + Mathf.Lerp(0f, 0.2f, Mathf.SmoothStep(0.7f, 1f, t));
            texture.SetPixel(0, y, new Color(0.01f, 0.05f, 0.12f, a));
        }
        texture.Apply();
        return texture;
    }

    private void OnDestroy()
    {
        if (normalTexture != null) Destroy(normalTexture);
        if (hoverTexture != null) Destroy(hoverTexture);
        if (activeTexture != null) Destroy(activeTexture);
        if (gradientTexture != null) Destroy(gradientTexture);
    }

    private void OnDrawGizmosSelected()
    {
        // Preview the camera's orbit path in the Scene view.
        Vector3 center = orbitCenter != null ? orbitCenter.position : transform.position;
        Gizmos.color = Color.cyan;
        Vector3 previous = center + Quaternion.Euler(0f, 0f, 0f) * new Vector3(0f, orbitHeight, -orbitDistance);
        for (int i = 1; i <= 48; i++)
        {
            Vector3 next = center + Quaternion.Euler(0f, i * 7.5f, 0f) * new Vector3(0f, orbitHeight, -orbitDistance);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
        Gizmos.DrawWireSphere(center + Vector3.up * lookHeightOffset, 1f);
        Gizmos.color = Color.yellow;
        Vector3 start = center + Quaternion.Euler(0f, startAngle, 0f) * new Vector3(0f, orbitHeight, -orbitDistance);
        Gizmos.DrawLine(start, center + Vector3.up * lookHeightOffset);
    }
}
