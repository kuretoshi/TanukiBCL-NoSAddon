using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Nebula;
using Nebula.Game;
using UnityEngine;
using Virial.Events.Player;
using Virial.Game;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace TanukiBCL.Roles;

internal sealed class NGWordTasks
{
    private BurgerMinigame? prefab;
    private BurgerMinigame? openBurger;
    private readonly NGTaskTimer timer = new();
    internal (NGReward kind, int seconds) Countdown => (timer.Kind, Mathf.CeilToInt(timer.Remaining));
    internal NGWordRadio Radio { get; } = new();

    internal static void Initialize()
    {
        NGWordRadio.Initialize();
        var harmony = new Harmony("tanuki.bcl.roles.ngTasks");
        // Feed NoS's own progress bar without replacing its visibility, comms or animation logic.
        harmony.Patch(AccessTools.Method(typeof(Nebula.Roles.Crewmate.CrewmateGameRule), "GetCurrentTaskState"),
            prefix: new HarmonyMethod(typeof(NGWordTasks), nameof(LocalTaskProgress)));
        harmony.Patch(AccessTools.Method(typeof(global::Console), nameof(global::Console.Use)),
            prefix: new HarmonyMethod(typeof(NGWordTasks), nameof(UseConsole)));
        harmony.Patch(AccessTools.Method(typeof(NormalPlayerTask), nameof(NormalPlayerTask.NextStep)),
            prefix: new HarmonyMethod(typeof(NGWordTasks), nameof(BeforeStep)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(PlayerControl), nameof(PlayerControl.CanMove)),
            postfix: new HarmonyMethod(typeof(NGWordTasks), nameof(CanMove)));
    }

    private static bool LocalTaskProgress(ref int quota, ref int completed)
    {
        if (NGWordMode.Current is not { } mode || Virial.NebulaAPI.CurrentGame?.LocalPlayer is not { } player)
            return true;
        (quota, completed) = mode.LocalProgress(player);
        return false;
    }

    internal bool LoadMap()
    {
        var kitchen = VanillaAsset.MapAsset[4];
        if (kitchen == null) return false;
        foreach (var task in kitchen.GetAllTasks())
            if (task.TaskType == TaskTypes.MakeBurger)
            {
                prefab = task.MinigamePrefab?.TryCast<BurgerMinigame>();
                break;
            }
        return prefab != null;
    }

    internal void AddLong(Player player)
    {
        // GainExtraTasks rebuilds the entire playable list and resets current
        // progress. Append one entry instead, following NoS's task initialization.
        var pc = player.VanillaPlayer;
        var existing = new HashSet<TaskTypes>();
        foreach (var task in pc.myTasks)
            if (!task.IsComplete) existing.Add(task.TaskType);
        var all = ShipStatus.Instance.LongTasks.ToArray();
        var choices = all.Where(t => !existing.Contains(t.TaskType)).ToArray();
        if (choices.Length == 0) choices = all;
        var source = choices[Random.Shared.Next(choices.Length)];
        var list = pc.Data.Tasks;
        uint id = (uint)list.Count;
        var entry = new NetworkedPlayerInfo.TaskInfo((byte)source.Index, id) { Id = id };
        list.Add(entry);
        var extra = Object.Instantiate(source, pc.transform);
        extra.Id = id;
        extra.Owner = pc;
        extra.Initialize();
        GameOperatorManager.Instance?.Run(new PlayerGetTaskLocalEvent(player, extra));
        pc.myTasks.Add(extra);
        // NoS subtracts the signed exemption from CurrentTasks, TotalTasks and
        // Quota and syncs all three without changing either completed count.
        player.Tasks.ExemptTasks(-1);
        NGWordMode.Current?.Notify(NGWordPerks.Text("taskAdded"));
    }

    private static bool LongTask(NormalPlayerTask? task) =>
        task != null && task.Owner == PlayerControl.LocalPlayer && task.Length == NormalPlayerTask.TaskLength.Long &&
        !task.IsComplete && !PlayerTask.TaskIsEmergency(task);

    private static void CanMove(PlayerControl __instance, ref bool __result)
    {
        if (__instance == PlayerControl.LocalPlayer && NGWordMode.Current?.Tasks.Radio.IsOpen == true) __result = false;
    }

    private string TimeLabel => NGWordPerks.Text(timer.Kind == NGReward.Radio ? "radioTime" : "burgerTime");

    internal void Begin(NGReward kind, int seconds)
    {
        if (kind == NGReward.Burger && prefab == null) return;
        if (timer.Active && kind != timer.Kind) Close();
        else if (!timer.Active && Minigame.Instance != null && LongTask(Minigame.Instance.MyNormTask))
            Minigame.Instance.ForceClose();
        timer.Start(kind, seconds);
        NGWordMode.Current?.Notify(NGWordPerks.Text(kind == NGReward.Radio ? "radioStarted" : "burgerStarted"));
    }

    internal void Update(Player player, float seconds, bool paused)
    {
        if (!timer.Active) return;
        timer.Tick(seconds, paused);
        if (!timer.Active || player.IsDead || player.IsDisconnected) Close();
        else if (timer.Kind == NGReward.Radio) Radio.Update(paused, Mathf.CeilToInt(timer.Remaining));
    }

    internal void Close()
    {
        timer.Stop();
        Radio.Reset();
        if (openBurger != null && Minigame.Instance == openBurger && LongTask(openBurger.MyNormTask))
            openBurger.ForceClose();
        openBurger = null;
    }

    // Reuse the existing task consoles on every map. The real task keeps its
    // ID, destination and intermediate progress until the replacement is completed.
    private static bool UseConsole(global::Console __instance)
    {
        var tasks = NGWordMode.Current?.Tasks;
        if (tasks == null || !tasks.timer.Active || Minigame.Instance != null) return true;
        if (tasks.Radio.IsOpen) return false;
        var pc = PlayerControl.LocalPlayer;
        var task = __instance.FindTask(pc)?.TryCast<NormalPlayerTask>();
        if (!LongTask(task)) return true;
        __instance.CanUse(pc.Data, out bool usable, out _);
        if (!usable) return false;
        if (tasks.timer.Kind == NGReward.Radio)
        {
            tasks.Radio.Open(task!, Mathf.CeilToInt(tasks.timer.Remaining));
            return false;
        }
        if (tasks.prefab == null) return true;
        var minigame = Object.Instantiate(tasks.prefab, Camera.main.transform, false);
        tasks.openBurger = minigame;
        minigame.transform.localPosition = new Vector3(0f, 0f, -50f);
        minigame.Console = __instance;
        minigame.Begin(task!);
        return false;
    }

    private static void BeforeStep(NormalPlayerTask __instance)
    {
        var burger = NGWordMode.Current?.Tasks.openBurger;
        if (burger == null || burger != Minigame.Instance || burger.MyNormTask != __instance || !LongTask(__instance)) return;
        // One completed burger finishes one whole long task, including tasks
        // with multiple stages. Vanilla NextStep still sends the completion.
        __instance.taskStep = Math.Max(0, __instance.MaxStep - 1);
    }

    internal static void CompleteLong(NormalPlayerTask task)
    {
        if (!LongTask(task)) return;
        task.taskStep = Math.Max(0, task.MaxStep - 1);
        task.NextStep();
    }

    internal string? TaskText()
    {
        if (!timer.Active || NGWordMode.Current?.Sabotage.CommsActive == true) return null;
        var lines = new List<string> { string.Format(TimeLabel, Mathf.CeilToInt(timer.Remaining)) };
        var tr = TranslationController.Instance;
        foreach (var task in PlayerControl.LocalPlayer.myTasks)
            if (LongTask(task.TryCast<NormalPlayerTask>()))
                lines.Add(tr.GetString(task.StartAt) + "  " + (timer.Kind == NGReward.Radio
                    ? Radio.TaskLabel(task.Id) : tr.GetString(TaskTypes.MakeBurger)));
        return string.Join("\n", lines);
    }
}
