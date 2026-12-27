using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Nebula.Game;
using Virial.Events.Player;
using Virial.Game;
using Object = UnityEngine.Object;
using PlayerModInfo = Nebula.Player.PlayerModInfo;

namespace TanukiBCL.Roles;

internal sealed class HeroTasks
{
    private NormalPlayerTask[] pool = Array.Empty<NormalPlayerTask>();
    private int[] types = Array.Empty<int>();
    private int pending;

    internal static void Initialize()
    {
        // NoS appends the cumulative task count after rendering the role name.
        // The endless queue still needs its real task totals for perk awards.
        new Harmony("tanuki.bcl.roles.heroTasks").Patch(
            AccessTools.PropertyGetter(typeof(PlayerModInfo), nameof(PlayerModInfo.HasTaskProgress)),
            postfix: new HarmonyMethod(typeof(HeroTasks), nameof(HideRoleTaskCount)));
    }

    private static void HideRoleTaskCount(PlayerModInfo __instance, ref bool __result)
    {
        if (__instance.Role is HeroTaskRole) __result = false;
    }

    public void Start(Player player)
    {
        pool = ShipStatus.Instance.ShortTasks.ToArray();
        types = pool.Select(t => (int)t.TaskType).ToArray();
        int count = Math.Min(HeroModeRules.VisibleTasks, types.Distinct().Count());
        player.Tasks.ReplaceTasks(0, count, 0);
    }

    public void Completed() => pending++;

    public void Update(Player player)
    {
        // Keep the completed object alive until the minigame has closed.
        if (pending <= 0 || player.IsDead || player.IsDisconnected || Minigame.Instance != null) return;
        var pc = player.VanillaPlayer;
        var active = new HashSet<int>();
        int slot = -1;
        NormalPlayerTask? old = null;
        for (int i = 0; i < pc.myTasks.Count; ++i)
        {
            var task = pc.myTasks[i].TryCast<NormalPlayerTask>();
            if (task == null || PlayerTask.TaskIsEmergency(task) || task.Length != NormalPlayerTask.TaskLength.Short) continue;
            if (task.IsComplete && old == null) { old = task; slot = i; }
            else active.Add((int)task.TaskType);
        }
        if (old == null || old.Id >= pc.Data.Tasks.Count) return;
        int index = HeroModeRules.NextShort(Random.Shared, types, active, (int)old.TaskType);
        if (index < 0) return;
        // Recycle this task ID and network entry. The other four tasks (including
        // intermediate steps) stay intact, and both task lists remain bounded.
        var source = pool[index];
        var next = Object.Instantiate(source, pc.transform);
        next.Id = old.Id;
        next.Owner = pc;
        pc.Data.Tasks[(int)old.Id] = new NetworkedPlayerInfo.TaskInfo((byte)source.Index, old.Id) { Id = old.Id };
        next.Initialize();
        GameOperatorManager.Instance?.Run(new PlayerGetTaskLocalEvent(player, next));
        pc.myTasks[slot] = next;
        Object.Destroy(old.gameObject);
        --pending;
        player.Tasks.ExemptTasks(-1);
    }
}
