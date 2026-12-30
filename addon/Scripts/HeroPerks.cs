using System;
using System.Collections.Generic;
using System.Linq;
using Nebula.Modules;
using Nebula.Roles;
using Nebula.Utilities;
using Virial;
using Virial.Game;
using Time = UnityEngine.Time;
using Vector2 = UnityEngine.Vector2;

namespace TanukiBCL.Roles;

internal sealed class HeroPerks
{
    private static WrapSpriteLoader Icon(string name) => VoiceRoleIcons.Cached("RoleIcons/Hero" + name + ".png", 1.46f);

    private static readonly WrapSpriteLoader[] icons = {
        Icon("SpeedUp"), Icon("Shield"), Icon("Warp"), Icon("SpeedDown"), Icon("KillStop"),
        Icon("Sonar"), Icon("Laser"), Icon("Mapping")
    };
    internal static UnityEngine.Sprite SpriteFor(HeroPerk perk) => icons[(int)perk].GetSprite();
    internal static readonly PerkDefinition[] Definitions = {
        new("tanukiHeroSpeedUp", null, icons[0], new UnityEngine.Color32(76, 245, 160, 255), null),
        new("tanukiHeroShield", null, icons[1], new UnityEngine.Color32(75, 194, 251, 255), null),
        new("tanukiHeroWarp", null, icons[2], new UnityEngine.Color32(192, 115, 255, 255), null),
        new("tanukiHeroSpeedDown", null, icons[3], new UnityEngine.Color32(255, 169, 63, 255), null),
        new("tanukiHeroKillStop", null, icons[4], new UnityEngine.Color32(255, 74, 97, 255), null),
        new("tanukiHeroSonar", null, icons[5], new UnityEngine.Color32(95, 230, 170, 255), null),
        new("tanukiHeroLaser", null, icons[6], new UnityEngine.Color32(255, 90, 51, 255), null),
        new("tanukiHeroMapping", null, icons[7], new UnityEngine.Color32(255, 211, 80, 255), null)
    };

    private sealed class State
    {
        internal readonly HeroPerkSlot Slot = new();
        internal double Boost, Slow, Stop, Mapping;
    }
    private readonly Dictionary<byte, State> states = new();
    private State For(byte id)
    {
        if (!states.TryGetValue(id, out var state)) states[id] = state = new State();
        return state;
    }
    private const string BoostTag = "TanukiHero:boost", SlowTag = "TanukiHero:slow";
    private static double Now => Time.unscaledTimeAsDouble;
    private SimpleLifespan? lease;
    private PerkInstance? button;
    private readonly PerkCountdowns timers = new();
    internal readonly HeroMapping Mapping = new();
    private bool? enabled;
    private double refreshTarget;
    private bool hasTarget;
    private static readonly RemoteProcess<(Player owner, byte perk, int token, bool timed)> GrantRpc =
        new("TanukiHeroPerkGrantV2", (m, _) => HeroMode.Current?.Perks.Grant(m.owner, (HeroPerk)m.perk, m.token, m.timed));
    private static readonly RemoteProcess<(Player owner, byte perk, int token)> RequestRpc =
        new("TanukiHeroPerkRequestV1", (m, _) =>
        {
            if (AmongUsClient.Instance.AmHost) HeroMode.Current?.Perks.TryUse(m.owner, (HeroPerk)m.perk, m.token);
        });
    private static readonly RemoteProcess<(Player owner, byte perk, int token, byte target, float x, float y)> UsedRpc =
        new("TanukiHeroPerkUsedV1", (m, _) =>
            HeroMode.Current?.Perks.Apply(m.owner, (HeroPerk)m.perk, m.token, m.target, new Vector2(m.x, m.y)));

    static HeroPerks() { }
    internal static void Initialize() { }
    private static string Text(string key) => NebulaAPI.Language.Translate("tanuki.heroMode." + key);
    private static int Remaining(double until) => (int)Math.Ceiling(Math.Max(0, until - Now));
    internal bool KillStopped(byte id) => For(id).Stop > Now;

    internal void Completed(Player player)
    {
        var state = For(player.PlayerId);
        int done = player.Tasks.TotalCompleted;
        if (state.Slot.Complete(done, HeroMode.TaskInterval, HeroMode.Overwrite)) GrantRandom(player);
    }

    internal void GrantRandom(Player player, bool timed = false)
    {
        if (!AmongUsClient.Instance.AmHost || player.IsDead || player.IsDisconnected || !HeroMode.KindOf(player).HasValue) return;
        var state = For(player.PlayerId);
        if (state.Slot.Held.HasValue && !HeroMode.Overwrite) return;
        var hero = player.Role.GetAbility<HeroAbility>();
        var perk = state.Slot.Draw(Random.Shared, hero?.PerkSonar?.Scanning == true, hero?.PerkLaser?.Busy == true,
            state.Boost > Now, HeroMode.Current!.Spawn.CanWarp, state.Mapping > Now);
        // Task and timed rewards share one sequence, independent of task count.
        GrantRpc.Invoke((player, (byte)perk, state.Slot.Token + 1, timed));
    }

    internal string Status(byte id)
    {
        var slot = For(id).Slot;
        if (slot.Held.HasValue && !HeroMode.Overwrite) return string.Format(Text("held"), Definitions[(int)slot.Held.Value].DisplayName);
        return string.Format(Text("progress"), slot.Progress, (int)HeroMode.TaskInterval);
    }

    private void Grant(Player owner, HeroPerk perk, int token, bool timed)
    {
        if (owner.IsDead || owner.IsDisconnected || !For(owner.PlayerId).Slot.Grant(perk, token, HeroMode.Overwrite, timed) || !owner.AmOwner) return;
        ReleaseButton();
        var life = lease = new SimpleLifespan();
        button = Definitions[(int)perk].Instantiate(life);
        if (perk != HeroPerk.Shield)
            button?.SetAction(() =>
            {
                if (!life.IsDeadObject && owner.CanMove && CanUse(owner, perk, token))
                    RequestRpc.Invoke((owner, (byte)perk, token));
            });
        button?.PlayFlashOnce();
    }

    private static bool Targeted(HeroPerk perk) => perk is HeroPerk.SpeedDown or HeroPerk.KillStop;
    private byte? Target(Player owner, HeroPerk perk)
    {
        var pos = owner.UnityTruePosition;
        return HeroModeRules.Nearby(Random.Shared, HeroMode.KindOf(owner), HeroMode.PerkRange, perk == HeroPerk.KillStop,
            NebulaAPI.CurrentGame!.GetAllPlayers().Where(p => !p.IsDead && !p.IsDisconnected)
                .Select(p => (p.PlayerId, HeroMode.KindOf(p), Vector2.Distance(p.UnityTruePosition, pos),
                    perk == HeroPerk.KillStop ? KillStopped(p.PlayerId) : For(p.PlayerId).Slow > Now)));
    }

    private bool CanUse(Player owner, HeroPerk perk, int token)
    {
        var state = For(owner.PlayerId);
        if (state.Slot.Held != perk || state.Slot.Token != token || owner.IsDead || owner.IsDisconnected ||
            owner.Role.GetAbility<HeroAbility>() is not { SpeechEligible: true } hero || hero.PerkLaser?.Busy == true ||
            HeroSpeechHost.IsPresent(IntroCutscene.Instance)) return false;
        return perk switch
        {
            HeroPerk.SpeedUp => hero.Transformed && state.Boost <= Now,
            HeroPerk.Shield => false,
            HeroPerk.Sonar => hero.PerkSonar?.Scanning == false,
            HeroPerk.Mapping => state.Mapping <= Now,
            HeroPerk.Warp => !owner.IsTeleporting && HeroMode.Current!.Spawn.CanWarp,
            _ => true
        };
    }

    private void TryUse(Player owner, HeroPerk perk, int token)
    {
        if (!CanUse(owner, perk, token)) return;
        byte target = owner.PlayerId;
        Vector2 destination = default;
        if (Targeted(perk))
        {
            if (Target(owner, perk) is not byte id) return;
            target = id;
        }
        if (perk == HeroPerk.Warp)
        {
            if (HeroMode.Current!.Spawn.Destination(owner) is not Vector2 point) return;
            destination = point;
        }
        UsedRpc.Invoke((owner, (byte)perk, token, target, destination.x, destination.y));
    }

    internal bool TryShield(Player defender)
    {
        var slot = For(defender.PlayerId).Slot;
        if (!AmongUsClient.Instance.AmHost || slot.Held != HeroPerk.Shield) return false;
        UsedRpc.Invoke((defender, (byte)HeroPerk.Shield, slot.Token, defender.PlayerId, 0, 0));
        return true;
    }

    private void Apply(Player owner, HeroPerk perk, int token, byte targetId, Vector2 destination)
    {
        if (!For(owner.PlayerId).Slot.Spend(perk, token)) return;
        if (owner.AmOwner)
        {
            ReleaseButton();
            if (Constants.ShouldPlaySfx()) Nebula.VanillaAsset.PlaySelectSE();
        }
        if (NebulaAPI.CurrentGame?.GetPlayer(targetId) is not { } target || target.IsDead || target.IsDisconnected) return;
        var state = For(targetId);
        switch (perk)
        {
            case HeroPerk.SpeedUp:
                if (owner.Role.GetAbility<HeroAbility>()?.Transformed != true) break;
                state.Boost = Now + (int)HeroMode.BoostSeconds;
                if (owner.AmOwner) owner.GainSpeedAttribute(1.5f, (int)HeroMode.BoostSeconds, false, 0, BoostTag);
                break;
            case HeroPerk.SpeedDown:
                state.Slow = Now + (int)HeroMode.SlowSeconds;
                if (target.AmOwner) target.GainSpeedAttribute(.6f, (int)HeroMode.SlowSeconds, false, 0, SlowTag);
                break;
            case HeroPerk.KillStop:
                state.Stop = Now + (int)HeroMode.StopSeconds;
                break;
            case HeroPerk.Warp:
                if (owner.AmOwner) HeroSpawn.Move(owner, destination);
                break;
            case HeroPerk.Sonar:
                owner.Role.GetAbility<HeroAbility>()?.PerkSonar?.Start(token);
                break;
            case HeroPerk.Laser:
                owner.Role.GetAbility<HeroAbility>()?.PerkLaser?.StartPerk(token);
                break;
            case HeroPerk.Mapping:
                For(owner.PlayerId).Mapping = Now + (int)HeroMode.MappingSeconds;
                break;
            // NoS displays the automatic shield through KillResult.ObviousGuard.
        }
    }

    internal void EndBoost(Player player)
    {
        if (!states.TryGetValue(player.PlayerId, out var state) || state.Boost == 0) return;
        if (player.AmOwner && state.Boost > Now) player.RemoveAttributeByTag(BoostTag);
        state.Boost = 0;
    }

    internal void Update(Game game)
    {
        var player = game.LocalPlayer;
        if (player.IsDead || player.IsDisconnected) { ReleaseButton(); timers.Close(); Mapping.Close(); return; }
        var state = For(player.PlayerId);
        var hero = player.Role.GetAbility<HeroAbility>();
        if (button != null && state.Slot.Held is HeroPerk kind)
        {
            // The HUD only needs to know whether an opponent is in range. The
            // host still selects the actual target at the instant the perk fires.
            if (Targeted(kind) && Now >= refreshTarget)
            {
                refreshTarget = Now + .1;
                hasTarget = Target(player, kind).HasValue;
            }
            bool active = kind == HeroPerk.Shield ? hero?.Transformed == true :
                player.CanMove && CanUse(player, kind, state.Slot.Token) && (!Targeted(kind) || hasTarget);
            if (enabled != active)
            {
                enabled = active;
                button.SetDisplayColor(active ? UnityEngine.Color.white : UnityEngine.Color.gray);
            }
        }
        int mapping = Remaining(state.Mapping);
        Mapping.Update(game, mapping > 0);
        timers.UpdateHero(Remaining(state.Boost), Remaining(state.Slow), Remaining(state.Stop),
            hero?.PerkSonar?.SecondsLeft ?? 0, hero?.PerkLaser?.SecondsLeft ?? 0, mapping);
    }

    private void ReleaseButton()
    {
        lease?.Release();
        lease = null;
        button = null;
        enabled = null;
        refreshTarget = 0;
    }

    internal void Close()
    {
        ReleaseButton();
        timers.Close();
        Mapping.Close();
        states.Clear();
    }
}
