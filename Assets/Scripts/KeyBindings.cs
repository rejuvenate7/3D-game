using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// Every rebindable control in one place. Saved to PlayerPrefs, so bindings survive restarting the game.
// Scripts ask KeyBindings.IsPressed / WasPressed(GameAction.X) instead of checking fixed keys.
public enum GameAction
{
    MoveForward,
    MoveBack,
    MoveLeft,
    MoveRight,
    Jump,
    Slide,
    Interact,      // Grapple, cannons, gates, snake path...
    FreeCam,       // Toggle free fly camera
    FreeCamBoost,  // Fly faster while in free cam
}

public static class KeyBindings
{
    private const string PrefPrefix = "ParkourIslands.Key.";
    private static readonly GameAction[] all = (GameAction[])Enum.GetValues(typeof(GameAction));
    private static Key[] keys;
    public static event Action Changed;

    public static GameAction[] Actions => all;

    public static Key Default(GameAction action) => action switch
    {
        GameAction.MoveForward => Key.W,
        GameAction.MoveBack => Key.S,
        GameAction.MoveLeft => Key.A,
        GameAction.MoveRight => Key.D,
        GameAction.Jump => Key.Space,
        GameAction.Slide => Key.C,
        GameAction.Interact => Key.E,
        GameAction.FreeCam => Key.Digit0,
        GameAction.FreeCamBoost => Key.LeftShift,
        _ => Key.None,
    };

    public static string Label(GameAction action) => action switch
    {
        GameAction.MoveForward => "Move Forward",
        GameAction.MoveBack => "Move Back",
        GameAction.MoveLeft => "Move Left",
        GameAction.MoveRight => "Move Right",
        GameAction.Jump => "Jump / Wall Run",
        GameAction.Slide => "Slide",
        GameAction.Interact => "Grapple / Interact",
        GameAction.FreeCam => "Toggle Free Cam",
        GameAction.FreeCamBoost => "Free Cam Boost",
        _ => action.ToString(),
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { keys = null; Changed = null; }

    private static void EnsureLoaded()
    {
        if (keys != null) return;
        keys = new Key[all.Length];
        foreach (GameAction action in all)
        {
            int saved = PlayerPrefs.GetInt(PrefPrefix + action, (int)Default(action));
            keys[(int)action] = Enum.IsDefined(typeof(Key), saved) && saved != (int)Key.None ? (Key)saved : Default(action);
        }
    }

    public static Key Get(GameAction action) { EnsureLoaded(); return keys[(int)action]; }

    // Binds a key. If another action already uses it, the two swap keys so nothing is left unbound.
    public static void Set(GameAction action, Key key)
    {
        EnsureLoaded();
        if (key == Key.None || key == Key.Escape) return;
        Key previous = keys[(int)action];
        foreach (GameAction other in all)
            if (other != action && keys[(int)other] == key) keys[(int)other] = previous;
        keys[(int)action] = key;
        Save();
    }

    public static void ResetToDefaults()
    {
        EnsureLoaded();
        foreach (GameAction action in all) keys[(int)action] = Default(action);
        Save();
    }

    private static void Save()
    {
        foreach (GameAction action in all) PlayerPrefs.SetInt(PrefPrefix + action, (int)keys[(int)action]);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    private static KeyControl Control(GameAction action)
    {
        Keyboard keyboard = Keyboard.current;
        Key key = Get(action);
        if (keyboard == null || key == Key.None) return null;
        try { return keyboard[key]; } catch { return null; }
    }

    public static bool IsPressed(GameAction action) { KeyControl c = Control(action); return c != null && c.isPressed; }
    public static bool WasPressed(GameAction action) { KeyControl c = Control(action); return c != null && c.wasPressedThisFrame; }

    // Friendly key name for menus and prompts ("Space", "Left Shift", "E", "0"...).
    public static string KeyName(Key key)
    {
        switch (key)
        {
            case Key.Space: return "Space";
            case Key.LeftShift: return "Left Shift";
            case Key.RightShift: return "Right Shift";
            case Key.LeftCtrl: return "Left Ctrl";
            case Key.RightCtrl: return "Right Ctrl";
            case Key.LeftAlt: return "Left Alt";
            case Key.RightAlt: return "Right Alt";
            case Key.Enter: return "Enter";
            case Key.Tab: return "Tab";
            case Key.Backspace: return "Backspace";
            case Key.CapsLock: return "Caps Lock";
            case Key.UpArrow: return "Up Arrow";
            case Key.DownArrow: return "Down Arrow";
            case Key.LeftArrow: return "Left Arrow";
            case Key.RightArrow: return "Right Arrow";
        }
        string name = key.ToString();
        if (name.StartsWith("Digit")) return name.Substring(5);
        if (name.StartsWith("Numpad")) return "Num " + name.Substring(6);
        return name;
    }
    public static string KeyName(GameAction action) => KeyName(Get(action));

    // Turns "Press E to ..." into "Press <current interact key> to ...".
    public static string Prompt(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return text.Replace("Press E ", "Press " + KeyName(GameAction.Interact) + " ");
    }
}
