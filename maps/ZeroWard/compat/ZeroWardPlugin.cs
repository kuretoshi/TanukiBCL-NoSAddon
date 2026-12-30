using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
#if !WARD_ADDON
using BepInEx;
using BepInEx.Unity.IL2CPP;
#endif
using HarmonyLib;
using UnityEngine;

namespace ZeroWard.Compat;

#if WARD_ADDON
public sealed partial class ZeroWardPlugin
#else
[BepInPlugin(Id, "Zero Ward / NoS", "0.3.2")]
[BepInProcess("Among Us.exe")]
[BepInDependency(AUMapRuntime.Plugin.Id)]
public sealed partial class ZeroWardPlugin : BasePlugin
#endif
{
    private const string Id = "tanuki.zeroward.compat";
    private const string Ward = "tanuki.hero.zeroWard";
    private const byte CustomId = 6;
    private static readonly Harmony Patches = new(Id);
    private static readonly Type Selection = Runtime("MapSelection");
    private static readonly PropertyInfo Package = AccessTools.Property(Selection, "Package");
    private static readonly PropertyInfo PackageName = AccessTools.Property(Runtime("MapPackage"), "Name");
    private static readonly FieldInfo Have = AccessTools.Field(Selection, "_have");
    private static readonly PropertyInfo Sha = AccessTools.Property(Selection, "Sha");
    private static readonly FieldInfo Sprite = AccessTools.Field(Runtime("MinimapLoader"), "Sprite");
    private static ManualLogSource logger;
    private static ShipStatus wardShip;
    private static bool installed;
    private static bool heroInstalled;
    private static bool constructing;

    private static Type Runtime(string name) =>
        typeof(AUMapRuntime.Runner).Assembly.GetType("AUMapRuntime." + name, true);

    private static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetType(name)).FirstOrDefault(t => t != null);

    internal static bool Active => wardShip != null && ShipStatus.Instance != null &&
        wardShip.Pointer == ShipStatus.Instance.Pointer;

    private static bool IsWard(object package) => package != null && (string)PackageName.GetValue(package) == Ward;
    private static bool IsWardPackage() => IsWard(Package.GetValue(null));

    private static HarmonyMethod Hook(string name, int order = Priority.Normal) =>
        new(typeof(ZeroWardPlugin), name) { priority = order };

#if !WARD_ADDON
    public override void Load() => Install(Log);
#endif

    internal static void Install(ManualLogSource source)
    {
        logger = source;
        LobbySelection.Install();
        PickerArt.Install();
        Patches.Patch(AccessTools.Method(Selection, "Missing"), postfix: Hook(nameof(ExcludeDummies)));
        Patches.Patch(AccessTools.Method(Runtime("MapRegistry"), "IsSelected"),
            postfix: Hook(nameof(KeepSelection)));
        Patches.Patch(AccessTools.Method(typeof(ShipStatus), nameof(ShipStatus.Awake)),
            prefix: Hook(nameof(BeforeAwake), Priority.First),
            postfix: Hook(nameof(AfterAwake), Priority.Last));
        Patches.Patch(AccessTools.Method(typeof(MapBehaviour), nameof(MapBehaviour.Show)),
            postfix: Hook(nameof(RestoreMap), Priority.Last));
        Patches.Patch(AccessTools.Method(typeof(ShipStatus), nameof(ShipStatus.OnDestroy)),
            prefix: Hook(nameof(ReleaseScenery)));
        logger.LogInfo("Ward Zero compatibility loaded");
    }

    // Run only for this package. Compare client IDs and the selected ZIP hash,
    // never remove a human by a possibly shared display name.
    private static void ExcludeDummies(ref List<string> __result)
    {
        if (__result.Count == 0 || !IsWardPackage() ||
            Have.GetValue(null) is not Dictionary<int, string> received) return;
        var client = AmongUsClient.Instance;
        if (client == null || !client.AmHost) return;
        var expected = (string)Sha.GetValue(null);
        var missing = new List<string>();
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p == null || p.OwnerId == client.ClientId || p.isDummy) continue;
            if (received.TryGetValue(p.OwnerId, out var hash) && hash == expected) continue;
            missing.Add(p.Data != null ? p.Data.PlayerName : p.OwnerId.ToString());
        }
        logger.LogInfo($"Package check: {__result.Count - missing.Count} dummy entries, {missing.Count} clients missing");
        __result = missing;
    }

    // NoS and the add-on are loaded after BepInEx. Resolve only once a Ward
    // ship is selected, before NoS runs its Skeld-specific modifications.
    private static void InstallNoS(Type shipPatch)
    {
        if (!installed)
        {
            installed = true;
            foreach (string name in new[] { "ModifyEarliest", "ModifyEarlier", "Modify" })
                Patches.Patch(AccessTools.Method(shipPatch, name), prefix: Hook(nameof(UseBaseGeometry)));
            Type adjuster = shipPatch.Assembly.GetType("Nebula.Modules.PositionAdjuster", true);
            Patches.Patch(AccessTools.Method(adjuster, "OnUpdate"), prefix: Hook(nameof(UseBaseNavigation)));
        }
        if (!heroInstalled && Find("TanukiBCL.Roles.HeroMode") is Type hero)
        {
            heroInstalled = true;
            HeroIntegration.Install(Patches, hero.Assembly);
            logger.LogInfo("Hero integration installed");
        }
    }

    private static void BeforeAwake(ShipStatus __instance)
    {
        constructing = false;
        wardShip = null;
        // Opening the map picker alone can preselect a package. Require the
        // live option as well, so an ordinary Skeld never turns into Ward Zero.
        if (GameOptionsManager.Instance?.CurrentGameOptions?.MapId != CustomId ||
            !IsWardPackage() || Find("Nebula.Patches.Old.ShipStatusPatch") is not Type shipPatch) return;
        wardShip = __instance;
        constructing = true;
        logger.LogInfo("Ward Zero selected before ShipStatus.Awake");
        try { InstallNoS(shipPatch); }
        catch (Exception ex) { logger.LogError(ex); }
    }

    private static bool UseBaseGeometry(ShipStatus __0) =>
        wardShip == null || wardShip.Pointer != __0.Pointer;
    private static bool UseBaseNavigation() => !Active;

    // NoS infers ID 0 from the Skeld prefab. Keep ID 0 for its six-slot
    // lookup tables, and retain the actual selection for this Awake only.
    private static void KeepSelection(ref bool __result)
    {
        if (constructing) __result = true;
    }

    private static void AfterAwake(ShipStatus __instance)
    {
        if (!constructing) return;
        constructing = false;
        var root = __instance.transform.Find("AUMapRuntime_Map");
        if (root == null)
        {
            wardShip = null;
            logger.LogError("Ward Zero was selected but its geometry was not built.");
            return;
        }
        logger.LogInfo($"Ward Zero built: {__instance.AllConsoles.Length} consoles, {__instance.ShortTasks.Length} short tasks");
        WardScenery.Apply(__instance, root, logger);
    }

    private static void ReleaseScenery(ShipStatus __instance) => WardScenery.Release(__instance);

    private static void RestoreMap(MapBehaviour __instance)
    {
        if (!Active || __instance.ColorControl == null || Sprite.GetValue(null) is not Sprite map) return;
        var renderer = __instance.ColorControl.GetComponent<SpriteRenderer>();
        if (renderer != null) renderer.sprite = map;
    }
}
