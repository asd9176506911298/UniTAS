using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace UniTAS.Il2cpp;

// Keeps a set of held keys and sends the full keyboard state when it changes.
public class InputInjector
{
    private readonly ManualLogSource _log;
    private readonly HashSet<Key> _held = new();
    private bool _dirty;

    private static readonly Dictionary<string, Key> Alias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Left"] = Key.LeftArrow, ["Right"] = Key.RightArrow,
        ["Up"] = Key.UpArrow, ["Down"] = Key.DownArrow,
        ["Return"] = Key.Enter, ["Esc"] = Key.Escape,
        ["Shift"] = Key.LeftShift, ["Ctrl"] = Key.LeftCtrl, ["Alt"] = Key.LeftAlt,
    };

    public InputInjector(ManualLogSource log) => _log = log;

    public bool TryParse(string name, out Key key)
    {
        if (Alias.TryGetValue(name, out key)) return true;
        return Enum.TryParse(name, true, out key) && key != Key.None;
    }

    public void Hold(Key key) { if (_held.Add(key)) _dirty = true; }
    public void Release(Key key) { if (_held.Remove(key)) _dirty = true; }
    public void ReleaseAll() { if (_held.Count > 0) { _held.Clear(); _dirty = true; } }

    // call once per frame, after the script ran. The game sees it on the next frame.
    public void Flush()
    {
        if (!_dirty) return;
        _dirty = false;

        var kb = Keyboard.current;
        if (kb == null) { _log.LogWarning("Keyboard.current is null, input dropped"); return; }

        // keep receiving input even when the game window is not focused
        if (InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus)
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        if (!kb.enabled) InputSystem.EnableDevice(kb);

        // note: the array constructor is broken in interop, use Press on a default struct
        var state = new KeyboardState();
        foreach (var k in _held) state.Press(k);
        InputSystem.QueueStateEvent(kb, state, -1.0);
    }
}