using System.Collections.Generic;
using HarmonyLib;
using Nebula.Game;
using Nebula.Modules;
using UnityEngine;
using Virial;
using Virial.Attributes;
using Virial.DI;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Game;
using Virial.Runtime;
using Virial.Text;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostRoles)]
public sealed class TopGame : AbstractModule<Game>, IGameOperator
{
    private static GameEnd victory = null!;
    private static CommunicableTextTag reason = null!, flung = null!;
    internal static bool WasFlung(Player player) => player.PlayerState == flung;

    // Only the top's physics authority observes contacts. Send one cue per impact,
    // then mix it at each listener using the position at the instant of contact.
    private static readonly RemoteProcess<(Player top, int revision, int cue, float x, float y)> Wall =
        new("TanukiTopWallV1", (m, _) =>
        {
            if (!Playing || Current is not { } game || !game.Tops.TryGetValue(m.top.PlayerId, out var top) ||
                top.Round?.HearWall(m.revision, m.cue, Now) != true || PlayerControl.LocalPlayer == null) return;
            float distance = Vector2.Distance(PlayerControl.LocalPlayer.GetTruePosition(), new Vector2(m.x, m.y));
            TopAudio.Wall(ref game.rings, distance);
        });

    internal static void Ring(Player top, int revision, int cue)
    {
        var position = top.UnityTruePosition;
        Wall.Invoke((top, revision, cue, position.x, position.y));
    }

    // NoS synchronizes the death. This message only carries the host's impact geometry.
    private static readonly RemoteProcess<(Player target, float x, float y, float dx, float dy)> Flight =
        new("TanukiTopFlightV2", (m, _) =>
        {
            if (!Playing || !m.target.IsDead || !WasFlung(m.target) || Current is not { } game ||
                !game.witnessed.Remove(m.target.PlayerId)) return;
            if (TopFlight.Create(m.target, new(m.x, m.y), new(m.dx, m.dy)) is { } view)
            {
                game.flights.Add(view);
                TopAudio.Impact(ref game.hits);
            }
        });

    private static TopGame? Current => NebulaAPI.CurrentGame?.GetModule<TopGame>();
    internal readonly Dictionary<byte, SpinningTop.Ability> Tops = new();
    private readonly HashSet<byte> witnessed = new();
    private readonly List<TopFlight> flights = new();
    private AudioSource? hits, rings;
    private uint winners;
    internal static double Now => Time.timeAsDouble;
    internal static bool Playing => AmongUsClient.Instance != null &&
        AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started &&
        !HeroSpeechHost.IsPresent(MeetingHud.Instance) && !HeroSpeechHost.IsPresent(ExileController.Instance) &&
        !HeroSpeechHost.IsPresent(IntroCutscene.Instance);
    internal static bool Controls(Player p) => p.AmOwner || (AmongUsClient.Instance.AmHost && SoloTestLobby.IsDummy(p));
    internal static bool OnGround(Player p) => !p.IsDead && !p.IsDisconnected && !p.WillDie &&
        !p.IsDived && !p.IsBlown && !p.IsTeleporting && !p.VanillaPlayer.inVent &&
        !p.VanillaPlayer.onLadder && !p.VanillaPlayer.inMovingPlat &&
        NebulaAPI.CurrentGame?.GetModule<KiteGame>()?.Round.Held(p.PlayerId) != true;

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        victory = preprocessor.CreateEnd("tanukiTop", TopMaker.MyTeam.Color);
        reason = preprocessor.RegisterCommunicableText("end.detail.tanukiTop.win");
        flung = preprocessor.RegisterCommunicableText("state.tanukiTop");
        // NoS records a local death under this key even for a bodyless kill.
        NebulaAPI.CreateStatsEntry("stats.death." + flung.TranslationKey, GameStatsCategory.Death,
            displayTitle: new Nebula.Utilities.TranslateTextComponent(flung.TranslationKey));
        preprocessor.DIManager.RegisterModule<Game>(() => new TopGame());
        var harmony = new Harmony("tanuki.bcl.roles.top");
        harmony.Patch(AccessTools.PropertyGetter(typeof(PlayerControl), nameof(PlayerControl.CanMove)),
            postfix: new HarmonyMethod(typeof(TopGame), nameof(CheckMovement)));
        harmony.Patch(AccessTools.Method(typeof(PlayerPhysics), nameof(PlayerPhysics.FixedUpdate)),
            postfix: new HarmonyMethod(typeof(TopGame), nameof(ApplyVelocity)));
    }

    protected override void OnInjected(Game game) => this.Register(game);

    private static void CheckMovement(PlayerControl __instance, ref bool __result)
    {
        if (__result && Current is { } game && game.Tops.TryGetValue(__instance.PlayerId, out var top) && top.Locked)
            __result = false;
    }

    // Only the authority for the spinning top writes its velocity.
    private static void ApplyVelocity(PlayerPhysics __instance)
    {
        var game = Current;
        if (game == null || game.Tops.Count == 0) return;
        var pc = __instance.myPlayer;
        if (pc == null || !(__instance.AmOwner || (pc.isDummy && AmongUsClient.Instance.AmHost))) return;
        if (game.Tops.TryGetValue(pc.PlayerId, out var top)) top.Steer(__instance);
    }

    internal void CheckContacts(Player top, TopRound round)
    {
        if (!AmongUsClient.Instance.AmHost || !Playing) return;
        var origin = top.UnityTruePosition;
        foreach (var other in MyContainer.GetAllPlayers())
        {
            if (!round.Owns(top.PlayerId) || top.IsDead || top.WillDie || round.Meeting) break;
            byte id = other.PlayerId;
            if (round.Owns(id) || other.IsDisconnected || other.IsDead) continue;
            var offset = other.UnityTruePosition - origin;
            bool inRange = offset.sqrMagnitude <= .72f * .72f;
            bool close = inRange && OnGround(other) &&
                !(Tops.TryGetValue(id, out var passenger) && passenger.Locked) &&
                !PhysicsHelpers.AnythingBetween(origin, other.UnityTruePosition, Constants.ShipAndObjectsMask, false);
            // A blocked sight line alone is not separation from the launch point.
            if (id == round.Maker && inRange && !close) continue;
            if (!round.Contact(id, close, Now)) continue;
            var dir = offset.sqrMagnitude > .001f ? offset.normalized :
                (top.VanillaPlayer.cosmetics.FlipX ? Vector2.left : Vector2.right);
            var point = other.Position;
            int revision = round.Revision;
            using var batch = WinCheckBlocker.CreateSection("TanukiTopImpact");
            top.MurderPlayer(other, flung, flung, KillParameter.WithAssigningGhostRole | KillParameter.WithoutSelfSE,
                KillCondition.NormalKill,
                result =>
                {
                    if (result != KillResult.Kill) return;
                    round.ConfirmKill(revision, id);
                    if (id != round.Maker && !round.ReturnAfterSpin) CheckVictory(round);
                    Flight.Invoke((other, point.x, point.y, dir.x, dir.y));
                });
        }
    }

    // NoS hides ghosts on the next visibility update, which may run before the
    // flight message arrives. Remember who was visible at the actual hit.
    private void OnMurdered(PlayerMurderedEvent ev)
    {
        var victim = ev.Dead;
        witnessed.Remove(victim.PlayerId);
        // The victim gets the native kill overlay, never a second flight or hit sound.
        if (!victim.AmOwner && WasFlung(victim) && (MyContainer.LocalPlayer.IsDead || !victim.IsInvisible))
            witnessed.Add(victim.PlayerId);
    }

    private void Animate(GameLateUpdateEvent ev)
    {
        for (int i = flights.Count - 1; i >= 0; i--)
        {
            if (flights[i].Draw()) continue;
            flights[i].Dispose();
            flights.RemoveAt(i);
        }
    }

    private void ClearFlights()
    {
        if (rings != null)
        {
            rings.Stop();
            UnityEngine.Object.Destroy(rings.gameObject);
            rings = null;
        }
        if (hits != null)
        {
            hits.Stop();
            UnityEngine.Object.Destroy(hits.gameObject);
            hits = null;
        }
        witnessed.Clear();
        foreach (var flight in flights) flight.Dispose();
        flights.Clear();
    }
    private void OnMeeting(MeetingPreStartEvent ev) => ClearFlights();
    // A winning hit can end the round in the same frame. Let it fly during the fade.
    void IGameOperator.OnReleased() => ClearFlights();

    internal void CheckVictory(TopRound round)
    {
        if (!AmongUsClient.Instance.AmHost || MyContainer.GameMode?.AllowSpecialGameEnd != true) return;
        uint survivors = 0;
        foreach (var p in MyContainer.GetAllPlayers())
            if (!p.IsDead && !p.IsDisconnected) survivors |= 1u << p.PlayerId;
        if (!round.Wins(survivors)) return;
        winners = survivors;
        MyContainer.TriggerGameEnd(victory, GameEndReason.Situation);
    }

    private void CheckWin(PlayerCheckWinEvent ev)
    {
        if (ev.SetWinIf(ev.GameEnd == victory && (winners & (1u << ev.Player.PlayerId)) != 0))
            ev.Recorder.AddReason(ev.Player.PlayerId, reason);
    }

    private void BlockOtherWins(PlayerBlockWinEvent ev) =>
        ev.SetBlockedIf(ev.GameEnd == victory && (winners & (1u << ev.Player.PlayerId)) == 0);

    [EventPriority(EventPriority.VeryLow)]
    private void PreventExtraWin(PlayerCheckExtraWinEvent ev)
    {
        if (ev.GameEnd == victory) ev.SetWin(false);
    }
}
