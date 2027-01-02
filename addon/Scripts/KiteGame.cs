using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using Nebula.Game;
using Nebula.Modules.ScriptComponents;
using Virial;
using Virial.Attributes;
using Virial.DI;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Events.VoiceChat;
using Virial.Game;
using Virial.Runtime;
using Virial.Text;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostRoles)]
public sealed class KiteGame : AbstractModule<Game>, IGameOperator
{
    private static GameEnd victory = null!;
    private static CommunicableTextTag reason = null!, lost = null!;
    internal static bool ConsumeCut(Player player) => player.PlayerState == lost &&
        NebulaAPI.CurrentGame?.GetModule<KiteGame>() is { Playing: true } game &&
        game.Round.ConsumeCut(player.PlayerId);
    private readonly Dictionary<byte, KiteVisual> attached = new();
    private readonly Dictionary<byte, (KiteSight Sight, UnityEngine.Vector3 Anchor, int Slot)> hands = new();
    private int handFrame = -1;
    private readonly List<KiteVisual> departing = new();
    internal readonly KiteRound Round = new();
    private bool ended;
    private byte? winner;
    private double nextPublish;
    internal bool Playing => !ended && !Round.Finished && !Round.InMeeting && Round.Required > 0 &&
        AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started &&
        !HeroSpeechHost.IsPresent(MeetingHud.Instance) && !HeroSpeechHost.IsPresent(ExileController.Instance) &&
        !HeroSpeechHost.IsPresent(IntroCutscene.Instance);

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        victory = preprocessor.CreateEnd("tanukiKite", ((Virial.Assignable.DefinedRole)KiteFlyer.MyRole).Color);
        reason = preprocessor.RegisterCommunicableText("end.detail.tanukiKite.win");
        lost = preprocessor.RegisterCommunicableText("state.tanukiKite");
        preprocessor.DIManager.RegisterModule<Game>(() => new KiteGame());
        var harmony = new Harmony("tanuki.bcl.roles.kite");
        harmony.Patch(AccessTools.PropertyGetter(typeof(PlayerControl), nameof(PlayerControl.CanMove)),
            postfix: new HarmonyMethod(typeof(KiteGame), nameof(CheckMovement)));
        harmony.Patch(AccessTools.Method(typeof(ReportButton), nameof(ReportButton.DoClick)),
            prefix: new HarmonyMethod(typeof(KiteGame), nameof(AllowAbility)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(MapBehaviour), nameof(MapBehaviour.Show)),
            prefix: new HarmonyMethod(typeof(KiteGame), nameof(PreventSabotage)) { priority = Priority.First });
        // Some secondary actions bypass CanMove and the button's Availability predicate.
        foreach (string name in new[] { nameof(ModAbilityButtonImpl.DoClick), nameof(ModAbilityButtonImpl.DoSubClick) })
            harmony.Patch(AccessTools.Method(typeof(ModAbilityButtonImpl), name),
                prefix: new HarmonyMethod(typeof(KiteGame), nameof(AllowAbility)));
    }

    protected override void OnInjected(Game container) => this.Register(container);
    private static bool Held(byte id) => NebulaAPI.CurrentGame?.GetModule<KiteGame>()?.Round.Held(id) == true;
    private static void CheckMovement(PlayerControl __instance, ref bool __result)
    {
        if (__result && Held(__instance.PlayerId)) __result = false;
    }
    private static bool AllowAbility() => PlayerControl.LocalPlayer == null || !Held(PlayerControl.LocalPlayer.PlayerId);
    private static void PreventSabotage(ref MapOptions __0)
    {
        if (__0.Mode == MapOptions.Modes.Sabotage && !AllowAbility())
            __0 = new MapOptions { Mode = MapOptions.Modes.Normal };
    }

    private void Start(GameStartEvent ev) =>
        KiteFlyer.Start(Round, ev.Game.GetAllPlayers().Count(p => !p.IsDisconnected));
    private void Resume(TaskPhaseStartEvent ev) => Round.Resume();
    internal void Win(Player owner)
    {
        winner = owner.PlayerId;
        MyContainer.RequestGameEnd(victory, BitMasks.AsPlayer(1u << owner.PlayerId), reason);
    }

    private void BlockOthers(PlayerBlockWinEvent ev) =>
        ev.SetBlockedIf(ev.GameEnd == victory && winner != ev.Player.PlayerId);

    [EventPriority(EventPriority.VeryLow)]
    private void PreventSharedWin(PlayerCheckExtraWinEvent ev)
    {
        if (ev.GameEnd == victory) ev.SetWin(false);
    }

    private void DisableVent(PlayerUpdateVentStateLocalEvent ev)
    {
        if (ev.Player != null && Round.Held(ev.Player.PlayerId)) ev.CannotUseVentTemporary = true;
    }

    private void HideGroundTarget(PlayerUpdateVisibilityEvent ev)
    {
        // Keep the hidden collider under the kite from taking attacks aimed at its holder.
        if (Round.Held(ev.Player.PlayerId)) ev.SetInvisible();
    }

    // NoS and the BetterCrewLink bridge otherwise use the camera target as the mic position.
    [EventPriority(EventPriority.VeryLow)]
    private void GroundMic(FixMicPositionEvent ev)
    {
        if (ev.Player.AmOwner && Round.Held(ev.Player.PlayerId)) ev.Position = ev.Player.Position;
    }

    internal void Lift(Player owner, Player target)
    {
        try { attached.Add(target.PlayerId, new KiteVisual(target)); }
        catch
        {
            Round.Remove(target.PlayerId);
            throw;
        }
        Follow(owner);
        Publish();
    }

    private Player Carrier(Player owner, byte target)
    {
        byte id = Round.CarrierOf(target);
        if (id == owner.PlayerId) return owner;
        if (MyContainer.GetPlayer(id) is { IsDead: false, IsDisconnected: false } player) return player;
        Round.CarrierLost(id);
        return owner;
    }

    internal void Follow(Player owner)
    {
        var targets = Round.Targets(owner.PlayerId);
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            byte id = targets[i];
            if (MyContainer.GetPlayer(id) is not { IsDead: false, IsDisconnected: false }) { Drop(id); continue; }
            attached[id].Follow(Carrier(owner, id));
        }
    }

    // NoS ticks before physics. Sample the displayed position after interpolation
    // so the string stays attached even between ticks and during a direction change.
    internal void Draw(Player owner)
    {
        // Each hand has its own fan of kites, even after a partial return.
        if (handFrame != UnityEngine.Time.frameCount)
        {
            hands.Clear();
            handFrame = UnityEngine.Time.frameCount;
        }
        var targets = Round.Targets(owner.PlayerId);
        for (int i = 0; i < targets.Count; i++)
        {
            byte id = targets[i];
            var carrier = Carrier(owner, id);
            if (!hands.TryGetValue(carrier.PlayerId, out var hand))
                hand = (new KiteSight(Round, MyContainer.LocalPlayer.PlayerId, carrier),
                    carrier.VanillaPlayer.transform.position, 0);
            attached[id].Draw(hand.Anchor, hand.Slot++, Round.Height(id), hand.Sight);
            hands[carrier.PlayerId] = hand;
        }
    }

    private void Drop(byte id)
    {
        if (!Round.Remove(id)) return;
        if (attached.Remove(id, out var view)) view.Dispose();
        Publish();
    }

    internal void Release(Player owner, bool lethal)
    {
        // Snapshot the local hand before detaching. Other hands stay subject to normal sight.
        var local = lethal ? Round.Targets(owner.PlayerId)
            .Where(id => Round.CarrierOf(id) == MyContainer.LocalPlayer.PlayerId).ToArray() : null;
        var targets = lethal ? Round.Cut(owner.PlayerId) : Round.Detach(owner.PlayerId);
        RemoveStrings(owner, targets, lethal, local);
    }

    private void RemoveStrings(Player? owner, byte[] targets, bool lethal, byte[]? local = null)
    {
        if (targets.Length == 0) return;
        foreach (byte id in targets)
        {
            if (!attached.Remove(id, out var view)) continue;
            if (lethal && !Round.InMeeting && local != null && view.Launch(System.Array.IndexOf(local, id), local.Length))
                departing.Add(view);
            else view.Dispose();
        }
        Publish();
        if (!lethal || owner == null || !AmongUsClient.Instance.AmHost) return;
        // Check parity only after the entire batch has died.
        using var batch = WinCheckBlocker.CreateSection("TanukiKiteRelease");
        foreach (byte id in targets)
        {
            if (MyContainer.GetPlayer(id) is not { IsDead: false, IsDisconnected: false } target) continue;
            // No body or stock kill overlay. The airborne avatar continues independently of the ghost.
            owner.MurderPlayer(target, lost, null, KillParameter.WithAssigningGhostRole, KillCondition.TargetAlive);
        }
    }

    [EventPriority(EventPriority.VeryLow)]
    private void ResolveKiteDeath(PlayerCheckKilledEvent ev)
    {
        if (ev.PlayerState == lost) ev.Result = KillResult.Kill;
    }

    private void OnDeath(PlayerDieOrDisconnectEvent ev)
    {
        Round.CarrierLost(ev.Player.PlayerId);
        Drop(ev.Player.PlayerId);
        Release(ev.Player, false);
    }

    private void BeforeMeeting(MeetingPreStartEvent ev) => Meeting();
    private void OnMeeting(MeetingStartEvent ev) => Meeting();
    private void Meeting()
    {
        var owners = Round.BeginMeeting();
        if (owners.Length == 0 && departing.Count == 0) return;
        // Freeze every group before the first death can trigger another role's death callback.
        var groups = owners.Select(id =>
        {
            var owner = MyContainer.GetPlayer(id);
            return (owner, targets: Round.Detach(id), lethal: owner is { IsDead: false, IsDisconnected: false });
        }).ToArray();
        using var batch = WinCheckBlocker.CreateSection("TanukiKiteMeeting");
        foreach (var group in groups) RemoveStrings(group.owner, group.targets, group.lethal);
        ClearDepartures();
    }

    private void Publish()
    {
        if (attached.Count == 0) { AddonLinkState.Clear("kites"); return; }
        nextPublish = UnityEngine.Time.unscaledTimeAsDouble + .25;
        AddonLinkState.Update("kites", JsonSerializer.Serialize(new { players = Round.Airborne }));
    }

    private void Update(GameUpdateEvent ev)
    {
        if (attached.Count != 0 && UnityEngine.Time.unscaledTimeAsDouble >= nextPublish) Publish();
        if (departing.Count == 0) return;
        var sight = new KiteSight(Round, MyContainer.LocalPlayer.PlayerId);
        for (int i = departing.Count - 1; i >= 0; --i)
        {
            if (departing[i].FlyAway(sight)) continue;
            departing[i].Dispose();
            departing.RemoveAt(i);
        }
    }

    private void ClearDepartures()
    {
        foreach (var view in departing) view.Dispose();
        departing.Clear();
    }

    private void End(GameEndEvent ev) => Clear();
    void IGameOperator.OnReleased() => Clear();
    private void Clear()
    {
        if (ended) return;
        ended = true;
        foreach (var pair in attached) { Round.Remove(pair.Key); pair.Value.Dispose(); }
        attached.Clear();
        ClearDepartures();
        AddonLinkState.Clear("kites");
    }
}
