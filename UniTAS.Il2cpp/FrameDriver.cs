using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace UniTAS.Il2cpp;

public class FrameDriver : MonoBehaviour
{
    public static ManualLogSource Log;

    private int _frame;
    private bool _started;
    private InputInjector _input;
    private MovieRunner _movie;

    public FrameDriver(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        _frame++;

        if (_input == null)
        {
            _input = new InputInjector(Log);
            _movie = new MovieRunner(Log, _input);
        }

        // wait for the game to finish loading, then play config\movie.lua once
        if (!_started && _frame == 300)
        {
            _started = true;
            var path = Path.Combine(Paths.ConfigPath, "movie.lua");
            if (!_movie.Start(path)) Log.LogInfo($"[movie] no script at {path}");
        }

        _movie.Tick();
    }
}