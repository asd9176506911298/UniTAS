using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine.InputSystem;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using System.Text.RegularExpressions;

namespace UniTAS.Il2cpp;

public class FrameDriver : MonoBehaviour
{
    public static ManualLogSource Log;
    public static string MoviesDir;
    public static ConfigEntry<string> Selected;
    public static ConfigEntry<bool> AutoStart;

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

        HandleHotkeys();

        // optional: play the selected movie once at startup (no restart)
        if (!_started && _frame == 300)
        {
            _started = true;
            if (AutoStart.Value) PlaySelected();
        }

        _movie.Tick();
    }

    private void HandleHotkeys()
    {
        var kb = Keyboard.current;
        if (kb == null || _movie == null) return;

        if (kb.pageDownKey.wasPressedThisFrame) CycleMovie(+1);
        if (kb.pageUpKey.wasPressedThisFrame) CycleMovie(-1);
        if (kb.f11Key.wasPressedThisFrame) _movie.Abort();
        if (kb.f10Key.wasPressedThisFrame) PlaySelected();
    }

    private static string[] ListMovies()
    {
        Directory.CreateDirectory(MoviesDir);
        return Directory.GetFiles(MoviesDir, "*.lua")
            .Select(p => Path.GetFileName(p)).OrderBy(n => n).ToArray();
    }

    private void CycleMovie(int dir)
    {
        var files = ListMovies();
        if (files.Length == 0) { Log.LogWarning($"[movie] no .lua files in {MoviesDir}"); return; }
        var i = Array.IndexOf(files, Selected.Value);
        i = i < 0 ? 0 : (i + dir + files.Length) % files.Length;
        Selected.Value = files[i];
        Log.LogInfo($"[movie] selected: {files[i]} ({i + 1}/{files.Length})");
    }

    private void PlaySelected()
    {
        var path = Path.Combine(MoviesDir, Selected.Value);
        if (!File.Exists(path)) { Log.LogWarning($"[movie] file not found: {path}"); return; }
        if (WantsRestart(path)) _movie.RestartAndPlay(path);
        else _movie.Start(path);
    }

    // MOVIE_CONFIG.restart = true/false in the movie file (default true)
    private static bool WantsRestart(string path)
    {
        try
        {
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw;
                int c = line.IndexOf("--");
                if (c >= 0) line = line.Substring(0, c);          // ignore comments
                var m = Regex.Match(line, @"\brestart\s*=\s*(true|false)");
                if (m.Success) return m.Groups[1].Value == "true";
            }
        }
        catch { }
        return true;
    }
}