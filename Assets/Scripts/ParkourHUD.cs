using UnityEngine;

[RequireComponent(typeof(PlayerMovement))]
public class ParkourHUD : MonoBehaviour
{
    private PlayerMovement player;
    private GUIStyle announcementStyle;
    private void Awake() { player = GetComponent<PlayerMovement>(); }
    private void OnGUI()
    {
        if (player == null || !player.isActiveAndEnabled) return;
        Color previous = GUI.color;
        GUI.color = player.CanGrapple ? Color.cyan : Color.white;
        GUI.Label(new Rect(Screen.width * 0.5f - 4f, Screen.height * 0.5f - 10f, 20f, 25f), "+");
        GUI.color = Color.white;
        GUI.Box(new Rect(10f, 10f, 540f, 75f), "");
        GUI.Label(new Rect(20f, 15f, 520f, 25f), player.Mode + "   |   " + player.Speed.ToString("F1") + " m/s" +
                  (player.IsGrappling ? "   |   Rope: " + player.RopeLength.ToString("F1") + " m" : ""));
        GUI.Label(new Rect(20f, 38f, 520f, 25f), "WASD move | Space jump / hold to wall run | C slide");
        GUI.Label(new Rect(20f, 58f, 520f, 25f), "E attach | E / Space release | WASD swing | Esc cursor");
        GUI.color = previous;
        DrawWaterAnnouncements();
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
        float y = Mathf.Max(100f, Screen.height * 0.14f);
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
