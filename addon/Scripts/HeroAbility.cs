using System;
using System.Diagnostics;
using Nebula.Modules;
using Nebula.Modules.ScriptComponents;
using Nebula.Utilities;
using Virial;
using Virial.Assignable;
using Virial.Attributes;
using Virial.Components;
using Virial.Compat;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Game;
using Virial.Text;

namespace TanukiBCL.Roles;

public sealed class HeroAbility : AbstractPlayerAbility, IPlayerAbility
{
    private static readonly RemoteProcess<(Player player, int sequence)> TransformRpc = new("TanukiHeroTransformV1",
        (message, _) => message.player.Role.GetAbility<HeroAbility>()?.Transform(message.sequence));
    private static readonly RemoteProcess<(Player player, int sequence, string word, string reading, string costume)> LegacyArmRpc = new("TanukiHeroSpeechArmV3",
        (message, _) => message.player.Role.GetAbility<HeroAbility>()?.BeginWait(message.sequence, message.word, message.reading, message.costume));
    private static readonly RemoteProcess<(Player player, int sequence, string word, string reading, string skin, string hat, string visor)> PartsArmRpc = new("TanukiHeroSpeechArmV4",
        (message, _) => message.player.Role.GetAbility<HeroAbility>()?.BeginWait(message.sequence, message.word, message.reading, message.skin, message.hat, message.visor));
    // Keep a flat five-field tuple; eight-field ValueTuple nests Rest in NoS's serializer.
    private static readonly RemoteProcess<(Player player, int sequence, string word, string reading, string appearance)> ArmRpc = new("TanukiHeroSpeechArmV5",
        (message, _) => {
            var ability = message.player.Role.GetAbility<HeroAbility>();
            if (ability != null) ability.BeginWait(message.sequence, message.word, message.reading, HeroCostumeSelection.Decode(ability.kind, message.appearance));
        });
    // A player may reach sudden death without ever having armed the voice button.
    private static readonly RemoteProcess<(Player player, string appearance)> MatchCostumeRpc =
        new("TanukiHeroMatchCostumeV1", (m, _) =>
        {
            var ability = m.player.Role.GetAbility<HeroAbility>();
            if (ability != null && ability.heroMode && ability.armedSequence == 0 && !ability.state.Active)
                ability.armedCostume = HeroCostumeSelection.Decode(ability.kind, m.appearance);
        });
    private static int nextSequence;
    public static void EnsureRpcRegistered() { }
    private readonly HeroKind kind;
    private readonly HeroRoleSettings settings;
    private readonly bool heroMode;
    private string[] speechWords = new[] { "変身" };
    private HeroCostumeSelection armedCostume = null!;
    private readonly HeroTransformState state = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private HeroVisual? visual;
    // The victim is already marked dead in PlayerMurderedEvent. The costume
    // stays attached until the subsequent PlayerDieEvent calls Finish().
    internal bool WearingCostume => visual != null;
    private ModAbilityButton? transformButton, killButton;
    private IVisualTimer? normalCooldown, retryCooldown;
    private int armedSequence;
    private long speechExpiry;
    private const string HiddenNameTag = "tanuki.bcl.hero.transformedName";
    private bool nameHidden;
    private double Now => clock.Elapsed.TotalSeconds;
    private bool Alive => !MyPlayer.IsDead && !MyPlayer.IsDisconnected;
    private bool Eligible => Alive && !HeroSpeechHost.IsPresent(MeetingHud.Instance) && !HeroSpeechHost.IsPresent(ExileController.Instance) &&
        AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started;
    internal bool Transformed => state.Active && Eligible && (state.Forced || state.Remaining(Now) > 0);
    private int attackSequence;
    internal Sonarman.Ability? PerkSonar { get; }
    internal MegaphoneBazooka.Ability? PerkLaser { get; }
    private bool ShowKill => Eligible && HeroTransformState.AllowsKill(kind, Transformed, settings.CanKillBeforeTransform, heroMode);
    internal bool CanUseKill => ShowKill && (!heroMode || (PerkLaser?.Busy != true &&
        HeroMode.Current?.Perks.KillStopped(MyPlayer.PlayerId) != true));
    bool IPlayerAbility.BlockUsingUtility => PerkLaser?.Busy == true;
    public bool SpeechEligible => Eligible;
    public object SpeechJob => new { playerId = MyPlayer.PlayerId, kind = "hero", request = state.Waiting ? armedSequence : 0,
        expires = state.Waiting ? speechExpiry : 0, words = speechWords };
    bool IPlayerAbility.HideKillButton => true;
    bool IPlayerAbility.BlockCallingEmergencyMeeting => heroMode;
    bool IPlayerAbility.BlockSabotage => HeroTransformState.BlocksSabotage(kind, heroMode);
    bool IPlayerAbility.HasReportButton => !heroMode;
    bool IPlayerAbility.CanReport => !heroMode;

    public HeroAbility(Player player, HeroKind kind, HeroRoleSettings settings) : base(player)
    {
        this.kind = kind; this.settings = settings; armedCostume = HeroCostumeSelection.Default(kind);
        heroMode = HeroMode.IsSelected;
        if (heroMode)
        {
            PerkSonar = new Sonarman.Ability(player, true).Register(this);
            PerkLaser = new MegaphoneBazooka.Ability(player, true).Register(this);
        }
        if (!AmOwner) return;
        var icon = kind == HeroKind.Super ? HeroVisual.SuperTransformIcon : HeroVisual.EvilTransformIcon;
        float cooldown = heroMode ? HeroMode.Cooldown(kind) : settings.Cooldown;
        transformButton = NebulaAPI.Modules.AbilityButton(this, player, VirtualKeyInput.FixedAbility, cooldown,
            "tanukiHero.transform", icon,
            _ => Eligible && player.CanMove && !state.Waiting && !state.Active && HeroSpeechHost.ReadyFor(player.PlayerId),
            _ => Alive && !state.Forced);
        transformButton.OnClick = _ => Arm();
        normalCooldown = transformButton.CoolDownTimer;
        // A separate timer keeps failure at one second even when the normal cooldown is zero.
        retryCooldown = NebulaAPI.Modules.Timer(this, 1f);
        transformButton.EffectTimer = new HeroTransformTimer(() => state.Remaining(Now), () => state.Duration, () => state.Waiting || state.Active);
        transformButton.StartCoolDown();
        killButton = NebulaAPI.Modules.KillButton(this, player, true, VirtualKeyInput.Kill, settings.KillCooldown,
            kind == HeroKind.Super ? "tanukiHero.justice" : "kill", ModAbilityButton.LabelType.Impostor, null, Kill,
            CanTarget,
            _ => CanUseKill && player.CanMove, _ => ShowKill);
    }
    private void Arm()
    {
        if (!Eligible || !MyPlayer.CanMove || !HeroSpeechHost.ReadyFor(MyPlayer.PlayerId) || state.Waiting || state.Active) return;
        var words = HeroPhraseSettings.WordsFor(kind);
        var appearance = HeroCostumeWardrobe.Selected(kind);
        ArmRpc.Invoke((MyPlayer, ++nextSequence, words[0], words.Length > 1 ? words[1] : "", appearance.Encode()));
    }
    private void BeginWait(int sequence, string word, string reading, string costumeId, string hatId = "", string visorId = "")
        => BeginWait(sequence, word, reading, HeroCostumeSelection.FromWire(kind, costumeId, hatId, visorId));
    private void BeginWait(int sequence, string word, string reading, HeroCostumeSelection selection)
    {
        if (!Eligible || sequence <= armedSequence) return;
        if (!HeroTransformPhrase.TryCreate(word, reading, out var words)) return;
        if (!state.Arm(Now, settings.WaitSeconds)) return;
        speechWords = words;
        // Capture the owner's choice with this request. A host recognising Web/mobile
        // speech must never substitute the host's own wardrobe preference.
        armedCostume = selection;
        armedSequence = sequence;
        speechExpiry = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (long)(state.Duration * 1000);
        if (AmOwner)
        {
            transformButton!.CoolDownTimer = normalCooldown;
            transformButton.StartEffect();
        }
    }
    public void RecogniseSpeech(int sequence)
    {
        if (!Eligible || !state.CanHearTrigger(Now) || sequence != armedSequence ||
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() >= speechExpiry) return;
        TransformRpc.Invoke((MyPlayer, sequence));
    }
    private void PublishTransformation() =>
        HeroTransformBroadcast.Set(MyPlayer.PlayerId, kind, !heroMode && settings.Lowpass);

    private void Transform(int sequence)
    {
        if (!Eligible || sequence != armedSequence || !state.CanHearTrigger(Now) ||
            !state.Transform(sequence, Now, settings.Seconds)) return;
        PublishTransformation();
        if (AmOwner && !heroMode && settings.HideName)
        {
            nameHidden = true;
            MyPlayer.GainAttribute(PlayerAttributes.HiddenName, (float)state.Duration, false, 0, HiddenNameTag);
        }
        ShowTransformation();
    }
    internal void ForceTransformation()
    {
        if (!heroMode || !Alive || state.Forced) return;
        state.Force();
        PublishTransformation();
        if (AmOwner) transformButton?.InterruptEffect();
        // Extend an existing transformation without replaying its sound or flash.
        if (visual == null) ShowTransformation();
    }
    private void ShowTransformation()
    {
        visual?.Dispose();
        try { visual = HeroVisual.WithParts(MyPlayer, kind, armedCostume); }
        catch (Exception ex)
        {
            NebulaAPI.Logging.NebulaLogger("TanukiHero").Error(ex.ToString());
            // Missing artwork must not prevent fighting in sudden death.
            if (!state.Forced) Finish(true);
            return;
        }
        if (AmOwner && !state.Forced) transformButton?.StartEffect();
    }
    private bool CanTarget(Player target) => heroMode
        ? HeroModeRules.Opponents(kind, HeroMode.KindOf(target))
        : kind == HeroKind.Super || !target.IsImpostor;
    private void Kill(Player target, ModAbilityButton button)
    {
        if (!CanUseKill || target.IsDead || target.IsDisconnected || target.PlayerId == MyPlayer.PlayerId) return;
        if (!CanTarget(target)) return;
        if (heroMode)
            HeroMode.RequestAttack(MyPlayer, target, ++attackSequence);
        else if (HeroTransformState.Misfires(kind, target.Role.Role.Category == RoleCategory.CrewmateRole))
            MyPlayer.Suicide(PlayerStates.Misfired, null, KillParameter.NormalKill);
        else
            MyPlayer.MurderPlayer(target, kind == HeroKind.Super ? AddonDeathStates.SuperHero : AddonDeathStates.EvilHero,
                null, TanukiKillOverlay.Punch);
        button.StartCoolDown();
    }
    [OnlyMyPlayer]
    private void CheckKill(PlayerCheckKilledEvent ev)
    {
        HeroKind? killer = HeroMode.KindOf(ev.Killer);
        if (heroMode)
        {
            // The native meteor checks the victim's own position. Its hit is
            // environmental damage, independent of team, kill stop and shield.
            if (ev.PlayerState == PlayerStates.Meteor && HeroMode.Current?.StormActive == true)
            {
                ev.Result = KillResult.Kill;
                return;
            }
            var attacker = ev.Killer.Role.GetAbility<HeroAbility>();
            bool valid = ev.PlayerState == AddonDeathStates.MegaphoneLaser
                ? attacker?.PerkLaser?.Firing == true
                : HeroMode.IsResolving(ev.Killer, MyPlayer) || attacker?.CanUseKill == true;
            if (!HeroModeRules.Opponents(kind, killer) || !valid ||
                (Transformed && ev.Result == KillResult.Kill && HeroMode.Current?.Perks.TryShield(MyPlayer) == true))
                ev.Result = KillResult.ObviousGuard;
            return;
        }
        if (HeroTransformState.BlocksKill(kind, Transformed, ev.Killer.PlayerId == MyPlayer.PlayerId, killer))
            ev.Result = KillResult.ObviousGuard;
    }
    private void Update(GameUpdateEvent ev)
    {
        double now = Now;
        bool eligible = Eligible;
        bool failed = state.IsSpeechTimeout(now, eligible);
        if (state.Update(now, eligible)) Finish(failed);
        if (Transformed) PublishTransformation();
        visual?.Update();
        if (!AmOwner) return;
        transformButton?.SetLabel(state.Active ? "tanukiHero.active" : state.Waiting ? "tanukiHero.speak" :
            HeroSpeechHost.ReadyFor(MyPlayer.PlayerId) ? "tanukiHero.transform" : "tanukiHero.disconnected");
        if (state.Waiting && transformButton is ModAbilityButtonImpl button)
            button.SetRawLabel(NebulaAPI.Language.Translate("button.label.tanukiHero.speakWord").Replace("%WORD%", speechWords[0]));
    }
    private void LateUpdate(GameLateUpdateEvent ev) => visual?.LateUpdate();
    // NoS may shorten all ability timers at game start using a standard-mode
    // option. Apply the full Hero Mode setting after the button's own listener.
    [Local, EventPriority(EventPriority.Low)]
    private void OnStart(GameStartEvent ev)
    {
        if (!heroMode) return;
        transformButton?.StartCoolDown();
        MatchCostumeRpc.Invoke((MyPlayer, HeroCostumeWardrobe.Selected(kind).Encode()));
    }
    private void Finish(bool failed = false)
    {
        if (heroMode) HeroMode.Current?.Perks.EndBoost(MyPlayer);
        RestoreName();
        HeroTransformBroadcast.Remove(MyPlayer.PlayerId);
        state.Clear();
        visual?.Dispose(); visual = null;
        if (!AmOwner) return;
        transformButton?.InterruptEffect();
        if (transformButton != null) transformButton.CoolDownTimer = failed ? retryCooldown : normalCooldown;
        transformButton?.StartCoolDown();
    }
    private void OnMeeting(MeetingStartEvent ev)
    {
        if (AmOwner && transformButton != null) transformButton.CoolDownTimer = normalCooldown;
        if (state.Active || state.Waiting) Finish();
    }
    [OnlyMyPlayer]
    private void OnDeath(PlayerDieEvent ev) { Finish(); }
    private void OnGameEnd(GameEndEvent ev) { Finish(); }
    private void RestoreName()
    {
        if (!AmOwner || !nameHidden) return;
        nameHidden = false;
        MyPlayer.RemoveAttributeByTag(HiddenNameTag);
    }
    void IGameOperator.OnReleased()
    {
        RestoreName();
        HeroTransformBroadcast.Remove(MyPlayer.PlayerId);
        state.Clear();
        visual?.Dispose(); visual = null;
    }
}
