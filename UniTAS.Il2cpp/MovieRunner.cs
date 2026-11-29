using System;
using System.IO;
using BepInEx.Logging;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shirakami.SceneManagement;


namespace UniTAS.Il2cpp;

public class MovieRunner
{
    private readonly ManualLogSource _log;
    private readonly InputInjector _input;

    private Script _script;
    private DynValue _co;
    private int _frame;
    private string _lastScene;
    private string _waitScene;
    private int _waitStart;

    // original settings, restored when the movie ends
    private float _origCapture;
    private int _origVsync;
    private int _origTarget;
    private bool _restartPending;

    public bool Running { get; private set; }
    private readonly System.Collections.Generic.HashSet<string> _keep = new();
    private int _dumpAt = -1;
    private string _restartScene;
    private string _lastMap;
    private string _waitMap;
    private int _waitMapStart;
    private int _waitMapLimit = 3600;

    public MovieRunner(ManualLogSource log, InputInjector input)
    {
        _log = log;
        _input = input;
    }

    public bool Start(string path)
    {
        if (!File.Exists(path)) return false;
        if (Running) Stop();

        _script = new Script(CoreModules.Preset_SoftSandbox);

        var key = new Table(_script);
        key["hold"] = DynValue.NewCallback((ctx, args) =>
        {
            var name = args[0].CastToString();
            if (_input.TryParse(name, out var k))
            {
                _input.Hold(k);
                _log.LogInfo($"[movie] frame {_frame}: hold {name}");
            }
            else _log.LogWarning($"[movie] unknown key '{name}'");
            return DynValue.Nil;
        });
        key["release"] = DynValue.NewCallback((ctx, args) =>
        {
            var name = args[0].CastToString();
            if (_input.TryParse(name, out var k))
            {
                _input.Release(k);
                _log.LogInfo($"[movie] frame {_frame}: release {name}");
            }
            return DynValue.Nil;
        });

        var movie = new Table(_script);
        // yields the coroutine: the movie continues on the next frame
        movie["frame_advance"] = DynValue.NewCallback((ctx, args) => DynValue.NewYieldReq(new DynValue[0]));
        // movie.scene() -> name of the active scene
        movie["scene"] = DynValue.NewCallback((ctx, args) =>
            DynValue.NewString(SceneManager.GetActiveScene().name));

        // movie.log("text") -> writes to the BepInEx log
        movie["log"] = DynValue.NewCallback((ctx, args) =>
        {
            _log.LogInfo($"[script] frame {_frame}: {args[0].CastToString()}");
            return DynValue.Nil;
        });
        movie["chat_open"] = DynValue.NewCallback((ctx, args) =>
            DynValue.NewBoolean(IsChatOpen()));
        movie["map"] = DynValue.NewCallback((ctx, args) =>
            DynValue.NewString(CurrentMapId() ?? ""));
        // movie.dump("label") -> one line with the game state, to compare runs
        movie["dump"] = DynValue.NewCallback((ctx, args) =>
        {
            DumpGameState(args.Count > 0 ? args[0].CastToString() : "");
            return DynValue.Nil;
        });
        movie["wait_scene"] = DynValue.NewCallback((ctx, args) =>
        {
            _waitScene = args[0].CastToString();
            _waitStart = _frame;
            _log.LogInfo($"[movie] frame {_frame}: waiting for scene '{_waitScene}'");
            return DynValue.NewYieldReq(new DynValue[0]);
        });
                movie["wait_map"] = DynValue.NewCallback((ctx, args) =>
        {
            _waitMap = args[0].CastToString();
            _waitMapStart = _frame;
            _waitMapLimit = (args.Count > 1 && args[1].Type == DataType.Number) ? (int)args[1].Number : 3600;
            _log.LogInfo($"[movie] frame {_frame}: waiting for map '{_waitMap}'");
            return DynValue.NewYieldReq(new DynValue[0]);
        });
        movie["restart"] = DynValue.NewCallback((ctx, args) =>
        {
            _keep.Clear();
            _restartScene = null;
            if (args.Count > 0 && args[0].Type == DataType.String)
            {
                _restartScene = args[0].String;
                _keep.Add("*");
            }
            else if (args.Count > 0 && args[0].Type == DataType.Table)
                foreach (var v in args[0].Table.Values)
                    _keep.Add(v.CastToString());
            _restartPending = true;
            return DynValue.NewYieldReq(new DynValue[0]);
        });
        _script.Globals["key"] = key;
        _script.Globals["movie"] = movie;

        var fn = _script.LoadString(File.ReadAllText(path), null, Path.GetFileName(path));
        _co = _script.CreateCoroutine(fn);

        _origCapture = Time.captureDeltaTime;
        _origVsync = QualitySettings.vSyncCount;
        _origTarget = Application.targetFrameRate;

        _frame = 0;
        _waitScene = null;
        _waitMap = null;
        _restartPending = false;
        _dumpAt = -1;
        _lastMap = null;
        _lastScene = null;
        Running = true;
        _log.LogInfo($"[movie] started: {path}");
        return true;
    }

    private static bool IsChatOpen()
    {
        try
        {
            var w = GameScene.Instance?.messageWindowManager;
            return w != null && w.IsOpen;
        }
        catch { return false; }
    }
    private void DumpGameState(string label)
    {
        string mapId = "-", pos = "-", dir = "-", world = "-", steps = "-", play = "-";

        try
        {
            var s = GameScene.Instance;
            if (s != null && s.CurrentMap != null)
            {
                var map = s.CurrentMap;
                if (map.MapData != null) mapId = map.MapData.Id;
                var p = map.Player;
                if (p != null)
                {
                    pos = $"{p.Position.x},{p.Position.y}";
                    dir = p.Direction.ToString();
                    try
                    {
                        var w = p.transform.position;   // sub-tile position while walking
                        world = $"{w.x:F4},{w.y:F4}";
                    }
                    catch { }
                }
            }
        }
        catch (Exception e) { mapId = "err:" + e.Message; }

        try
        {
            var pd = Blue.Data.UserData.GetPlayerData();
            steps = pd.Steps.Value.Get().ToString();
            play = pd.PlayTime.Value.Get().ToString();
        }
        catch { }

        _log.LogInfo($"[state] {label} | map={mapId} pos={pos} dir={dir} world={world} steps={steps} play={play}");
    }
    private static string CurrentMapId()
    {
        try
        {
            var s = GameScene.Instance;
            if (s == null || s.CurrentMap == null || s.CurrentMap.MapData == null) return null;
            return s.CurrentMap.MapData.Id;
        }
        catch { return null; }
    }

    private static bool InTransition()
    {
        try { var s = GameScene.Instance; return s != null && s.IsMapTransition; }
        catch { return false; }
    }

    private void LogMapChange()
    {
        var id = CurrentMapId();
        if (id == null || id == _lastMap) return;
        _lastMap = id;
        _log.LogInfo($"[movie] frame {_frame}: map = '{id}'");
    }

    private void DumpState()
    {
        _log.LogInfo($"[dump] sceneCount={SceneManager.sceneCount}, timeScale={Time.timeScale}");
        for (var i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            _log.LogInfo($"[dump] scene[{i}] '{s.name}' loaded={s.isLoaded}");
            foreach (var go in s.GetRootGameObjects())
            {
                var sb = new System.Text.StringBuilder();
                foreach (var c in go.GetComponents<Component>())
                    if (c != null) sb.Append(c.ToString()).Append(" | ");
                _log.LogInfo($"[dump]   '{go.name}' active={go.activeSelf} [{sb}]");
            }
        }
    }

    private void ResetSceneController()
    {
        try
        {
            SceneController.IsFirstSceneBooted = false;
            SceneController.CurrentSceneName = null;

            var ctx = SceneController.sceneManagementContext;
            ctx.Scenes.Clear();
            ctx.LatestSceneNames.Clear();
            ctx.SceneContexts.Clear();
            ctx.SceneLoadProgress.Clear();

            SceneController.loadingTaskKeyNameDictionary.Clear();

            var ex = SceneController.taskExecutor;
            ex.tasks.Clear();
            ex.runningTasks.Clear();

            _log.LogInfo("[movie] SceneController state reset");
        }
        catch (Exception e)
        {
            _log.LogWarning($"[movie] SceneController reset failed: {e}");
        }
    }

    private void DoRestart()
    {
        _log.LogInfo($"[movie] frame {_frame}: soft restart");
        _input.ReleaseAll();

        // DontDestroyOnLoad objects live in a hidden scene; a temp object lets us reach it
        var tmp = new GameObject("UniTAS_tmp");
        UnityEngine.Object.DontDestroyOnLoad(tmp);
        foreach (var go in tmp.scene.GetRootGameObjects())
        {
            var n = go.name;
            if (n == "UniTAS_FrameDriver" || n == "UniTAS_tmp" || n == "SteamManager") continue;
            if (_keep.Contains("*") || _keep.Contains(n)) { _log.LogInfo($"[movie]   keep DDOL: {n}"); continue; }
            _log.LogInfo($"[movie]   destroy DDOL: {n}");
            UnityEngine.Object.Destroy(go);
        }
        UnityEngine.Object.Destroy(tmp);

        Time.timeScale = 1f;
        _lastScene = null;
        _lastMap = null;
        _dumpAt = _frame + 120;
        if (_restartScene == null) ResetSceneController();
        if (_restartScene != null) SceneManager.LoadScene(_restartScene);
        else SceneManager.LoadScene(0);
    }
    
    // call once per frame
    public void Tick()
    {
        if (!Running) return;

        LogSceneChange();
        LogMapChange();

        if (_dumpAt > 0 && _frame >= _dumpAt)
        {
            _dumpAt = -1;
            DumpState();
        }

        if (_waitScene != null)
        {
            if (SceneManager.GetActiveScene().name == _waitScene)
            {
                _log.LogInfo($"[movie] frame {_frame}: scene '{_waitScene}' ready (waited {_frame - _waitStart} frames)");
                _waitScene = null;
            }
            else if (_frame - _waitStart > 3600)
            {
                _log.LogError($"[movie] timeout waiting for scene '{_waitScene}'");
                Stop();
                return;
            }
            else
            {
                _frame++;
                _input.Flush();
                return;
            }
        }

        if (_waitMap != null)
        {
            if (CurrentMapId() == _waitMap && !InTransition())
            {
                _log.LogInfo($"[movie] frame {_frame}: map '{_waitMap}' ready (waited {_frame - _waitMapStart} frames)");
                _waitMap = null;
            }
            else if (_frame - _waitMapStart > _waitMapLimit)
            {
                _log.LogError($"[movie] timeout waiting for map '{_waitMap}'");
                Stop();
                return;
            }
            else
            {
                _frame++;
                _input.Flush();
                return;
            }
        }

        try
        {
            _co.Coroutine.Resume();
        }
        catch (Exception e)
        {
            _log.LogError($"[movie] script error: {e.Message}");
            Stop();
            return;
        }

        if (_frame == 0) ApplyConfig(); // config table is defined by the first resume
        _frame++;

        if (_restartPending)
        {
            _restartPending = false;
            DoRestart();
        }

        _input.Flush();

        if (_co.Coroutine.State == CoroutineState.Dead) Stop();
    }

    private void LogSceneChange()
    {
        var scene = SceneManager.GetActiveScene().name;
        if (scene == _lastScene) return;
        _lastScene = scene;
        _log.LogInfo($"[movie] frame {_frame}: active scene = '{scene}'");
    }

    private void ApplyConfig()
    {
        var fps = 60.0;
        var fast = true;
        var cfg = _script.Globals.Get("MOVIE_CONFIG");
        if (cfg.Type == DataType.Table)
        {
            var f = cfg.Table.Get("fps");
            if (f.Type == DataType.Number) fps = f.Number;

            var fa = cfg.Table.Get("fast");
            if (fa.Type == DataType.Boolean) fast = fa.Boolean;
        }

        Time.captureDeltaTime = (float)(1.0 / fps);
        QualitySettings.vSyncCount = 0;
        // fast: as fast as possible. not fast: keep real time in step with game time
        Application.targetFrameRate = fast ? -1 : (int)Math.Round(fps);
        _log.LogInfo($"[movie] fps={fps}, fast={fast}");
    }

    public void Abort()
    {
        if (!Running) return;
        _log.LogInfo("[movie] aborted by user");
        Stop();
    }

    // one-key restart: stop current movie, soft restart the game, play the movie from the top
    public bool RestartAndPlay(string path)
    {
        if (Running) Stop();
        _keep.Clear();
        _keep.Add("*");
        _restartScene = null;
        DoRestart();
        return Start(path);
    }

    private void Stop()
    {
        _input.ReleaseAll();
        _input.Flush();

        Time.captureDeltaTime = _origCapture;
        QualitySettings.vSyncCount = _origVsync;
        Application.targetFrameRate = _origTarget;

        Running = false;
        _log.LogInfo($"[movie] ended after {_frame} frames, settings restored " +
                     $"(capture={_origCapture}, vsync={_origVsync}, target={_origTarget})");
    }
}