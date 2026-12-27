using System;
using System.Collections.Generic;
using Nebula.Modules;
using Virial;
using Virial.Game;

namespace TanukiBCL.Roles;

internal sealed class NGWordRadio
{
    private static int nextRequest = 1500000000;
    private static NGWordRadio? Current => NGWordMode.Current?.Tasks.Radio;
    private static double Now => UnityEngine.Time.unscaledTimeAsDouble;
    private static readonly RemoteProcess<(Player player, int request, int index)> PromptRpc =
        new("TanukiNGRadioPromptV1", (m, _) => Current?.requests.Receive(m.player.PlayerId, m.request, m.index, Now));
    private static readonly RemoteProcess<(Player player, int request)> HitRpc =
        new("TanukiNGRadioHitV1", (m, _) => Current?.Hit(m.player, m.request));

    private readonly Dictionary<uint, NGRadioProgress> progress = new();
    private readonly NGRadioRequests requests = new();
    private NormalPlayerTask? localTask;
    private NGRadioProgress? current;
    private NGWordRadioScreen? screen;
    private double refreshAt;
    internal bool IsOpen => screen?.IsOpen == true;
    private static bool Running => NGWordMode.Current is { InMeeting: false } mode && mode.InUsablePhase(NGReward.Radio);
    internal static string Text(string key) => NebulaAPI.Language.Translate("tanuki.ngMode.radio." + key);

    static NGWordRadio() { }
    internal static void Initialize() { }

    // The existing voice authentication protocol uses the phrase channel.
    // The separate "ng" job must remain live throughout the task.
    internal object? SpeechJob(byte id)
    {
        if (!requests.TryGet(id, Now, out int request, out int index) || !Running) return null;
        return new { playerId = id, kind = "hero", request,
            expires = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 4000,
            words = NGRadioProgress.Catalog[index].Words };
    }

    internal void Recognise(Player player, int request)
    {
        if (Running && requests.TryGet(player.PlayerId, Now, out int expected, out _) && expected == request)
            HitRpc.Invoke((player, request));
    }

    internal string TaskLabel(uint id) => string.Format(Text("task"),
        progress.TryGetValue(id, out var state) ? state.Completed : 0, NGWordMode.RadioWords);

    internal void Open(NormalPlayerTask task, int remaining)
    {
        if (!Running || IsOpen || task.IsComplete) return;
        Pause();
        if (!progress.TryGetValue(task.Id, out var state))
            progress[task.Id] = state = new NGRadioProgress(NGWordMode.RadioWords, Random.Shared);
        if (state.Finished) return;
        localTask = task;
        current = state;
        screen = new NGWordRadioScreen(state, () => HeroSpeechHost.ReadyFor(task.Owner.PlayerId), Pause, remaining);
        BeginWord();
    }

    private void BeginWord()
    {
        if (current?.Begin(++nextRequest) == true) Publish();
    }

    private void Publish()
    {
        if (current == null || current.Request == 0 || NebulaAPI.CurrentGame?.LocalPlayer is not { } player) return;
        refreshAt = Now + 2;
        PromptRpc.Invoke((player, current.Request, current.Current));
    }

    private void Hit(Player player, int request)
    {
        requests.Receive(player.PlayerId, request, -1, Now);
        if (!player.AmOwner || player.IsDead || player.IsDisconnected || !Running || !IsOpen ||
            localTask == null || localTask.IsComplete || current == null || !current.Accept(request)) return;
        if (!current.Finished)
        {
            BeginWord();
            return;
        }
        // Only the last accepted word advances the native task. Intermediate
        // pages must never grant a perk or modify the original task's steps.
        var finished = localTask;
        Pause();
        NGWordTasks.CompleteLong(finished);
    }

    internal void Update(bool paused, int remaining)
    {
        if (screen == null) return;
        if (paused || !Running || !IsOpen || localTask == null || localTask.IsComplete ||
            !PlayerControl.LocalPlayer.myTasks.Contains(localTask))
        {
            Pause();
            return;
        }
        screen.Update(remaining);
        if (Now >= refreshAt) Publish();
    }

    internal void Pause()
    {
        if (current is { Request: > 0 } state && NebulaAPI.CurrentGame?.LocalPlayer is { } player)
            PromptRpc.Invoke((player, state.Request, -1));
        current?.Pause();
        current = null;
        localTask = null;
        screen?.Dispose();
        screen = null;
    }

    internal void Reset()
    {
        Pause();
        progress.Clear();
    }
}
