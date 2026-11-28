using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace UniTAS.Il2cpp;

public class FrameDriver : MonoBehaviour
{
    public static ManualLogSource Log;

    private int _frame;

    public FrameDriver(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        _frame++;
        if (_frame < 1490 || _frame > 2030) return;
        try { Probe(); }
        catch (Exception e) { Log.LogError($"[f{_frame}] probe failed: {e}"); }
    }

    private void Probe()
    {
        var kb = Keyboard.current;
        if (kb == null) { Log.LogWarning($"[f{_frame}] Keyboard.current is null"); return; }

        if (_frame == 1490)
        {
            Log.LogInfo($"before: focused={Application.isFocused} kb.enabled={kb.enabled} " +
                        $"bg={InputSystem.settings.backgroundBehavior}");

            // keep receiving input even when the game window is not focused
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            if (!kb.enabled) InputSystem.EnableDevice(kb);

            Log.LogInfo($"after:  kb.enabled={kb.enabled} bg={InputSystem.settings.backgroundBehavior}");
        }

        if (_frame >= 1495)
            Log.LogInfo($"[f{_frame}] Enter isPressed={kb.enterKey.isPressed} " +
                        $"wasPressedThisFrame={kb.enterKey.wasPressedThisFrame}");

        if (_frame == 2000)
        {
            var down = new KeyboardState();
            down.Press(Key.Enter);
            InputSystem.QueueStateEvent(kb, down, -1.0);
            Log.LogInfo($"[f{_frame}] queued Enter down");
        }
        else if (_frame == 2010)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(), -1.0);
            Log.LogInfo($"[f{_frame}] queued Enter up");
        }
    }
}