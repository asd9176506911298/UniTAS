using System;
using System.Diagnostics;
using BepInEx.Logging;
using UnityEngine;

namespace UniTAS.Il2cpp;

// IL2CPP injected MonoBehaviour: needs the IntPtr constructor.
public class FrameDriver : MonoBehaviour
{
    public static ManualLogSource Log;

    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private int _frame;
    private long _lastMs;
    private int _framesSinceLog;

    public FrameDriver(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        _frame++;
        _framesSinceLog++;

        if (_frame == 1)
        {
            Log.LogInfo($"FrameDriver running. targetFrameRate={Application.targetFrameRate}, " +
                        $"vSync={QualitySettings.vSyncCount}, timeScale={Time.timeScale}, " +
                        $"captureDeltaTime={Time.captureDeltaTime}");
        }

        switch (_frame)
        {
            case 600:
                Time.captureDeltaTime = 1f / 60f;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
                StartPhase("A normal: vSync0 + target 60");
                break;
            case 1200:
                EndPhase();
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                StartPhase("B fast: vSync0 + target -1");
                break;
            case 1800:
                EndPhase();
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = -1;
                StartPhase("C restore: vSync1 + target -1");
                break;
            case 2400:
                EndPhase();
                break;
        }
    }

    private string _phase;

    private void StartPhase(string name)
    {
        _phase = name;
        _lastMs = _sw.ElapsedMilliseconds;
        _framesSinceLog = 0;
        Log.LogInfo($"phase start: {name}");
    }

    private void EndPhase()
    {
        var realSec = (_sw.ElapsedMilliseconds - _lastMs) / 1000.0;
        var gameSec = _framesSinceLog / 60.0;
        Log.LogInfo($"phase end [{_phase}]: {_framesSinceLog} frames, {realSec:F2}s real, " +
                    $"{_framesSinceLog / realSec:F1} fps => speed x{gameSec / realSec:F2}");
    }
}