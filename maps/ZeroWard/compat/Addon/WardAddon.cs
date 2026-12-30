using AUMapRuntime;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ZeroWard.Compat;

// Called on Unity's main thread by the NoS add-on preprocessor.
public static class WardAddon
{
    private static bool initialized;

    public static void Initialize()
    {
        if (initialized) return;
        var log = BepInEx.Logging.Logger.CreateLogSource("TanukiBCL.ZeroWard");
        AUMapRuntime.Log.Source = log;
        MapLibrary.Refresh();
        ClassInjector.RegisterTypeInIl2Cpp<Runner>();
        ClassInjector.RegisterTypeInIl2Cpp<MinigameImages>();
        new Harmony("tanuki.zeroward.runtime").PatchAll(typeof(WardAddon).Assembly);
        ZeroWardPlugin.Install(log);
        // NoS loads Libraries after startup, so the first Awake can be over
        // before our Harmony patches run. Future clients use the normal patch.
        var client = AmongUsClient.Instance;
        if (client != null) MapRegistry.Register(client);
        var obj = new GameObject("TanukiBCL.ZeroWard");
        Object.DontDestroyOnLoad(obj);
        obj.AddComponent<Runner>();
        initialized = true;
        log.LogInfo("Ward Zero initialized from NoS add-on.");
    }
}
