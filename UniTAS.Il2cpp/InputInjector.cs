using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace UniTAS.Il2cpp;

// Keeps a set of held keys and sends the full keyboard state when it changes.
public class InputInjector
{
    private readonly ManualLogSource _log;
    private readonly HashSet<Key> _held = new();
    private bool _dirty;
    private bool _layoutLogged;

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

        QueueKeyboardState(kb);
    }

    // Raw keyboard state event. The interop KeyboardState struct is only 1 byte,
    // so we build the full state ourselves (state data = bitfield, bit = (int)Key).
    private unsafe void QueueKeyboardState(Keyboard kb)
    {
        int keysBytes;
        try { keysBytes = (int)KeyboardState.kSizeInBytes; } catch { keysBytes = 14; }
        if (keysBytes < 14) keysBytes = 14;

        const int stateDataOffset = 24;   // StateEvent.stateData
        var eventSize = stateDataOffset + keysBytes;
        var alloc = eventSize + 4;
        var mem = Marshal.AllocHGlobal(alloc);
        try
        {
            for (var i = 0; i < alloc; i++) Marshal.WriteByte(mem, i, 0);

            Marshal.WriteInt32(mem, 0, 0x53544154);               // 'STAT'
            Marshal.WriteInt16(mem, 4, (short)eventSize);         // sizeInBytes
            Marshal.WriteInt32(mem, 20, 0x4B455953);              // 'KEYS'

            foreach (var k in _held)
            {
                var bit = (int)k;   // bit 0 is Key.None, so the bit index equals the Key value
                if (bit < 0 || bit / 8 >= keysBytes) continue;
                var o = stateDataOffset + bit / 8;
                Marshal.WriteByte(mem, o, (byte)(Marshal.ReadByte(mem, o) | (1 << (bit % 8))));
            }

            var ptr = new InputEventPtr((InputEvent*)mem);
            ptr.deviceId = kb.deviceId;
            ptr.time = Time.realtimeSinceStartupAsDouble;

            if (!_layoutLogged)
            {
                _layoutLogged = true;
                _log.LogInfo($"[input] raw event check: type={ptr.type}, size={ptr.sizeInBytes}, " +
                             $"device={ptr.deviceId}, format={ptr.stateFormat}, stateSize={ptr.stateSizeInBytes}, keysBytes={keysBytes}");
                try
                {
                    _log.LogInfo($"[input] control bits (byte:bit): " +
                                 $"enter={kb.enterKey.stateBlock.byteOffset}:{kb.enterKey.stateBlock.bitOffset}, " +
                                 $"down={kb.downArrowKey.stateBlock.byteOffset}:{kb.downArrowKey.stateBlock.bitOffset}, " +
                                 $"s={kb.sKey.stateBlock.byteOffset}:{kb.sKey.stateBlock.bitOffset}");
                }
                catch (Exception e) { _log.LogWarning($"[input] could not read control bits: {e.Message}"); }
            }

            InputSystem.QueueEvent(ptr);   // copies the event into the native queue
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }
}