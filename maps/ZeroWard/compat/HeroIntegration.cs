using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ZeroWard.Compat;

internal static class HeroIntegration
{
    private static Func<byte, Vector2> originalCenter = null!;
    private static Func<byte, float> originalScale = null!;

    internal static void Install(Harmony harmony, Assembly addon)
    {
        var spawn = addon.GetType("TanukiBCL.Roles.HeroSpawn", throwOnError: true)!;
        var mapping = addon.GetType("TanukiBCL.Roles.HeroMapping", throwOnError: true)!;
        harmony.Patch(AccessTools.DeclaredMethod(spawn, "Start"),
            prefix: new HarmonyMethod(typeof(HeroIntegration), nameof(Spawn)));
        harmony.Patch(AccessTools.DeclaredMethod(mapping, "Update"),
            transpiler: new HarmonyMethod(typeof(HeroIntegration), nameof(RedirectMapLookups)),
            postfix: new HarmonyMethod(typeof(HeroIntegration), nameof(AlignPins)));
    }

    // Beta 47 shuffles independently on each client. Use a shared permutation
    // of the 24 verified sites so even clients starting together get distinct
    // positions. ShipStatus is network-spawned with the same NetId on all peers.
    private static bool Spawn(ref Vector2[] ___positions)
    {
        if (!ZeroWardPlugin.Active) return true;
        var ship = ShipStatus.Instance;
        var client = AmongUsClient.Instance;
        var sites = new Vector2[24];
        for (int i = 0; i < sites.Length; i++)
        {
            // The 30-degree site northeast of the origin is behind the
            // radio mast. Move just that site onto the clear lane to its west.
            float angle = i == 22 ? -Mathf.PI / 8f : 2f * Mathf.PI * i / sites.Length;
            sites[i] = ship.InitialSpawnCenter +
                new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * ship.SpawnRadius;
        }
        var random = new System.Random(unchecked(client.GameId ^ (int)ship.NetId));
        for (int i = sites.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (sites[i], sites[j]) = (sites[j], sites[i]);
        }

        // HeroSpawn.Destination uses this same pool for its host-side distance
        // check and the existing perk RPC. Only move players we control here.
        ___positions = sites;
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player == null || (player != PlayerControl.LocalPlayer && !(client.AmHost && player.isDummy)))
                continue;
            player.NetTransform.RpcSnapTo(sites[player.PlayerId % sites.Length]);
        }
        return false;
    }

    // Redirect only these two calls inside HeroMapping.Update. Keep the addon's
    // team/visibility rules, pin artwork, lifetime and tip offset unchanged.
    private static IEnumerable<CodeInstruction> RedirectMapLookups(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        MethodInfo Replace(string name, string replacement)
        {
            var call = code.Single(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method &&
                method.DeclaringType?.FullName == "Nebula.VanillaAsset" && method.Name == name);
            var original = (MethodInfo)call.operand;
            call.operand = AccessTools.DeclaredMethod(typeof(HeroIntegration), replacement);
            return original;
        }
        originalCenter = Replace("GetMapCenter", nameof(Center)).CreateDelegate<Func<byte, Vector2>>();
        originalScale = Replace("GetMapScale", nameof(Scale)).CreateDelegate<Func<byte, float>>();
        return code;
    }

    private static Vector2 Center(byte id) => ZeroWardPlugin.Active ? Vector2.zero : originalCenter(id);
    private static float Scale(byte id) => ZeroWardPlugin.Active ? ShipStatus.Instance.MapScale : originalScale(id);

    private static void AlignPins(GameObject? ___layer)
    {
        if (!ZeroWardPlugin.Active || ___layer == null || !___layer.activeSelf) return;
        var map = MapBehaviour.Instance;
        if (map == null || map.HerePoint == null) return;

        // AUMapRuntime positions labels in HerePoint's parent space. Keep the
        // map root as the pin layer's parent, as HeroMapping checks it each frame.
        var frame = map.HerePoint.transform.parent;
        var layer = ___layer.transform;
        var root = layer.parent;
        var origin = root.InverseTransformPoint(frame.position);
        layer.localPosition = new Vector3(origin.x, origin.y, layer.localPosition.z);
        var scale = frame.lossyScale;
        var parentScale = root.lossyScale;
        float flip = Mathf.Sign(ShipStatus.Instance.transform.localScale.x);
        layer.localScale = new Vector3(scale.x / parentScale.x * flip, scale.y / parentScale.y, 1f);
    }
}
