using System.Collections.Generic;
using UnityEngine;

public static class WaterAnnouncements
{
    public struct Message
    {
        public string text;
        public float expiresAt;
    }
    private static readonly List<Message> messages = new List<Message>();
    public static IReadOnlyList<Message> Messages => messages;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearOnLoad() { messages.Clear(); }

    public static void Post(string text, float seconds = 4f)
    {
        Prune();
        if (messages.Count >= 3) messages.RemoveAt(0);
        messages.Add(new Message { text = text, expiresAt = Time.unscaledTime + Mathf.Max(0.1f, seconds) });
    }
    public static void Prune()
    {
        for (int i = messages.Count - 1; i >= 0; i--)
            if (Time.unscaledTime >= messages[i].expiresAt) messages.RemoveAt(i);
    }
    public static void Clear() { messages.Clear(); }
}
