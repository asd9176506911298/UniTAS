using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace UniTAS.Il2cpp;

[BepInPlugin("unitas.il2cpp", "UniTAS IL2CPP", "0.0.3")]
public class Plugin : BasePlugin
{
    public override void Load()
    {
        Log.LogInfo("UniTAS IL2CPP plugin loaded");
        Log.LogInfo($"Unity version: {Application.unityVersion}");

        FrameDriver.MoviesDir = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "movies");
        FrameDriver.Selected = Config.Bind("Movie", "Selected", "movie.lua",
            "Movie file inside config\\movies (PageUp/PageDown to change)");
        FrameDriver.AutoStart = Config.Bind("Movie", "AutoStart", false,
            "Play the selected movie once at startup, without restarting the game");

        FrameDriver.Log = Log;
        ClassInjector.RegisterTypeInIl2Cpp<FrameDriver>();

        var go = new GameObject("UniTAS_FrameDriver");
        go.hideFlags = HideFlags.HideAndDontSave;
        Object.DontDestroyOnLoad(go);
        go.AddComponent<FrameDriver>();
    }
}