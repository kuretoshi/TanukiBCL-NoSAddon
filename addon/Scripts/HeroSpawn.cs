using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Nebula.Behavior;
using Nebula.Map;
using UnityEngine;
using Virial;
using Virial.Game;
using Random = System.Random;

namespace TanukiBCL.Roles;

internal sealed class HeroSpawn
{
    private Vector2[] positions = Array.Empty<Vector2>();
    public bool CanWarp => positions.Length > 1;
    public Vector2 StormCenter() => positions[Random.Shared.Next(positions.Length)];

    internal static void Initialize()
    {
        // Skip the choice screen, including Airship's default picker. Do not
        // change the lobby's spawn options or other modes' location filters.
        new Harmony("tanuki.bcl.roles.heroSpawn").Patch(
            AccessTools.PropertyGetter(typeof(NebulaPreSpawnMinigame), nameof(NebulaPreSpawnMinigame.PreSpawnLocations)),
            prefix: new HarmonyMethod(typeof(HeroSpawn), nameof(SkipPicker)));
    }

    private static bool SkipPicker(ref NebulaPreSpawnLocation[] __result)
    {
        if (!HeroMode.IsSelected) return true;
        __result = Array.Empty<NebulaPreSpawnLocation>();
        return false;
    }

    private static Vector2[] Locations()
    {
        byte map = NebulaAPI.AmongUs.MapId;
        int source = map == 3 ? 0 : map;
        var table = NebulaPreSpawnLocation.Locations;
        var points = new List<Vector2>();
        if (source < table.Length && table[source] != null)
        {
            int mask = 1 << Nebula.NebulaAsset.GetInMapId(map);
            foreach (var location in table[source])
            {
                if ((location.InMapIdMask & mask) == 0 || location.Positions == null) continue;
                foreach (var p in location.Positions) points.Add(map == 3 ? new Vector2(-p.x, p.y) : p);
            }
        }
        // NoS has six map-data slots. A custom map can provide spawn points
        // without providing navigation data in that table.
        if (points.Count < 2 && map < 6 && MapData.GetCurrentMapData()?.MapNavData?.MainNodes is { } nodes)
            foreach (var node in nodes) points.Add(new Vector2(node.X, node.Y));
        if (points.Count == 0)
        {
            var ship = ShipStatus.Instance;
            for (int i = 0; i < 12; ++i)
            {
                float angle = i * Mathf.PI / 6;
                points.Add(ship.InitialSpawnCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ship.SpawnRadius);
            }
        }
        return points.Distinct().ToArray();
    }

    public void Start(Game game)
    {
        positions = Locations();
        if (positions.Length == 0) return;
        // Every player owns their own network transform. The host also owns
        // the solo dummies, which have no GameStart callback of their own.
        var shuffled = positions.OrderBy(_ => Random.Shared.Next()).ToArray();
        int index = 0;
        Move(game.LocalPlayer, shuffled[index++]);
        if (AmongUsClient.Instance.AmHost)
            foreach (var player in game.GetAllPlayers())
                if (SoloTestLobby.IsDummy(player)) Move(player, shuffled[index++ % shuffled.Length]);
    }

    public Vector2? Destination(Player player)
    {
        var origin = player.UnityTruePosition;
        int count = 0;
        Vector2? chosen = null;
        foreach (var point in positions)
            if (Vector2.Distance(origin, point) >= 2f && Random.Shared.Next(++count) == 0) chosen = point;
        return chosen;
    }

    public static void Move(Player player, Vector2 position) => player.VanillaPlayer.NetTransform.RpcSnapTo(position);
}
