using System;
using System.Collections.Generic;
using UniTAS.Patcher.Interfaces.DependencyInjection;
using UniTAS.Patcher.Interfaces.Events.SoftRestart;
using UniTAS.Patcher.Services.Logging;
using UniTAS.Patcher.Services.Trackers.UpdateTrackInfo;
using Object = UnityEngine.Object;

namespace UniTAS.Patcher.Implementations.Trackers;

[Singleton]
public class ObjectTracker(ILogger logger) : IObjectTrackerUpdate, IOnPreGameRestart
{
    private readonly List<Object> _dontDestroyGameObjects = [];

    // Objects that own native/external state (e.g. Steam). Destroying them shuts that state down
    // (SteamManager.OnDestroy calls SteamAPI.Shutdown), and nothing recreates it after a soft restart.
    private static bool IsPreserved(Object obj)
    {
        return obj.name == "SteamManager";
    }

    public void OnPreGameRestart()
    {
        logger.LogDebug($"Destroying {_dontDestroyGameObjects.Count} DontDestroyOnLoad objects");

        var toDestroy = _dontDestroyGameObjects.ToArray();
        _dontDestroyGameObjects.Clear();

        foreach (var obj in toDestroy)
        {
            if (obj == null) continue;

            if (IsPreserved(obj))
            {
                logger.LogDebug($"Keeping {obj.name} (preserved)");
                _dontDestroyGameObjects.Add(obj);
                continue;
            }

            logger.LogDebug($"Destroying {obj.name}");
            try
            {
                Object.DestroyImmediate(obj);
            }
            catch (Exception e)
            {
                logger.LogWarning($"DestroyImmediate failed for {obj.name}, falling back to Destroy: {e}");
                Object.Destroy(obj);
            }
        }
    }

    public void DontDestroyOnLoadAddRoot(Object obj)
    {
        _dontDestroyGameObjects.Add(obj);
    }
}