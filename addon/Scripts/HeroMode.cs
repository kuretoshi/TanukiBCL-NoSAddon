using System;
using System.Linq;
using HarmonyLib;
using Nebula.Configuration;
using Nebula.Modules;
using Nebula.Roles.Assignment;
using Nebula.Utilities;
using Virial;
using Virial.Assignable;
using Virial.Attributes;
using Virial.Configuration;
using Virial.DI;
using Virial.Events.Game;
using Virial.Events.Game.Minimap;
using Virial.Events.Player;
using Virial.Events.Role;
using Virial.Game;
using Virial.Runtime;
using Virial.Text;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostLoadAddons)]
public sealed class HeroMode : AbstractModuleContainer, IGameModeModule, IGameOperator
{
    private static GameModeDefinition definition = null!;
    private static FloatConfiguration superCooldown = null!, evilCooldown = null!;
    private static GameEnd superWin = null!, evilWin = null!, draw = null!;
    private static CommunicableTextTag victoryReason = null!;
    private bool started;
    internal static HeroMode? Current => NebulaAPI.CurrentGame?.GameMode as HeroMode;
    internal static IntegerConfiguration TaskInterval = null!;
    internal static BoolConfiguration Overwrite = null!;
    internal static IntegerConfiguration BoostSeconds = null!, SlowSeconds = null!, StopSeconds = null!, MappingSeconds = null!;
    internal static FloatConfiguration PerkRange = null!;
    internal readonly HeroPerks Perks = new();
    internal readonly HeroSpawn Spawn = new();
    private readonly HeroTasks tasks = new();
    private ProgressTracker? tracker;
    private readonly HeroAttacks attacks = new();
    private (byte attacker, byte target)? resolving;
    private static readonly RemoteProcess<(Player attacker, Player target, int sequence)> AttackRpc =
        new("TanukiHeroAttackV1", (m, _) =>
        {
            if (AmongUsClient.Instance.AmHost && NebulaAPI.CurrentGame is { GameMode: HeroMode mode } game)
                mode.ReceiveAttack(game, m.attacker, m.target, m.sequence);
        });
    private static readonly RemoteProcess<(Player first, Player second)> ClashRpc =
        new("TanukiHeroClashV1", (m, _) =>
        {
            if (NebulaAPI.CurrentGame?.GameMode is not HeroMode { started: true } ||
                (!m.first.AmOwner && !m.second.AmOwner)) return;
            m.first.VanillaPlayer?.ShowFailedMurder();
            m.second.VanillaPlayer?.ShowFailedMurder();
        });

    static HeroMode() { }
    private HeroScore? counter;
    private (HeroKind team, int allies, int enemies)? displayed;

    // Abilities and the assignment table can be created before the intro
    // installs Game.GameMode. Use the synchronized lobby selection there.
    internal static bool IsSelected => definition != null && GeneralConfigurations.CurrentGameMode == definition;
    internal static float Cooldown(HeroKind kind) => kind == HeroKind.Super ? superCooldown : evilCooldown;
    internal static HeroKind? KindOf(Player player) => player.Role?.Role == SuperHero.MyRole ? HeroKind.Super :
        player.Role?.Role == EvilHero.MyRole ? HeroKind.Evil : null;

    public bool AllowSpecialGameEnd => true;
    public bool AllowPerks => false;
    public bool CanGetTitle => false;

    // The map shortcut bypasses the sabotage button's permission check.
    // Select the task map before NoS dispatches Show, so it toggles only once.
    private static void SelectHeroTaskMap(ref MapOptions __0)
    {
        if (__0.Mode != MapOptions.Modes.Sabotage ||
            NebulaAPI.CurrentGame is not { LocalPlayer: { } local } game ||
            !HeroTransformState.BlocksSabotage(KindOf(local), game.GameMode is HeroMode)) return;

        __0 = new MapOptions { Mode = MapOptions.Modes.Normal };
    }

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        HeroSpawn.Initialize();
        HeroTasks.Initialize();
        HeroPerks.Initialize();
        new Harmony("tanuki.bcl.roles.heroMap").Patch(
            AccessTools.Method(typeof(MapBehaviour), nameof(MapBehaviour.Show)),
            prefix: new HarmonyMethod(typeof(HeroMode), nameof(SelectHeroTaskMap)) { priority = Priority.First });
        // FreePlayRoleAllocator supplies one editable slot per player, then
        // broadcasts the edited table and starts the game in a single RPC.
        definition = preprocessor.RegisterGameMode("gamemode.tanukiHero", 2, typeof(HeroMode),
            () => new FreePlayRoleAllocator(), withRoleSettings: false);
        preprocessor.DIManager.RegisterContainer(() => new HeroMode().Register(NebulaAPI.CurrentGame!));
        preprocessor.DIManager.RegisterModule<Game>(() => new HeroModeSetup());
        preprocessor.SchedulePreprocess(PreprocessPhase.PostRoles, () =>
        {
            var config = NebulaAPI.Configurations;
            superCooldown = config.Configuration("options.tanukiHeroMode.superCooldown", (0f, 120f, 5f), 10f, FloatConfigurationDecorator.Second);
            evilCooldown = config.Configuration("options.tanukiHeroMode.evilCooldown", (0f, 120f, 5f), 10f, FloatConfigurationDecorator.Second);
            TaskInterval = config.Configuration("options.tanukiHeroMode.tasksPerPerk", (1, 10), 3);
            Overwrite = config.Configuration("options.tanukiHeroMode.overwrite", true);
            BoostSeconds = config.Configuration("options.tanukiHeroMode.boost", (1, 30), 10);
            SlowSeconds = config.Configuration("options.tanukiHeroMode.slow", (1, 30), 8);
            StopSeconds = config.Configuration("options.tanukiHeroMode.stop", (1, 30), 5);
            MappingSeconds = config.Configuration("options.tanukiHeroMode.mapping", (1, 30), 10);
            PerkRange = config.Configuration("options.tanukiHeroMode.range", (1f, 10f, .5f), 3f);
            config.Holder("options.tanukiHeroMode", new[] { ConfigurationTab.Settings }, new[] { definition })
                .AppendConfiguration(SoloTestLobby.Option(definition, "options.tanukiHeroMode.dummies"))
                .AppendConfiguration(superCooldown).AppendConfiguration(evilCooldown)
                .AppendConfiguration(TaskInterval).AppendConfiguration(Overwrite)
                .AppendConfiguration(BoostSeconds).AppendConfiguration(SlowSeconds)
                .AppendConfiguration(StopSeconds).AppendConfiguration(MappingSeconds)
                .AppendConfiguration(PerkRange).AddTags(AddonRoleTag.Tag);
            superWin = preprocessor.CreateEnd("tanukiSuperHero", ((DefinedRole)SuperHero.MyRole).Color);
            evilWin = preprocessor.CreateEnd("tanukiEvilHero", ((DefinedRole)EvilHero.MyRole).Color);
            draw = preprocessor.CreateEnd("tanukiHeroDraw", Virial.Color.White);
            victoryReason = preprocessor.RegisterCommunicableText("end.detail.tanukiHeroMode.win");
        });
    }

    private void OnStart(GameStartEvent ev)
    {
        if (started) return;
        started = true;
        Spawn.Start(ev.Game);
        tasks.Start(ev.Game.LocalPlayer);
        UpdateCounter(ev.Game);
    }

    private void OnTask(PlayerTaskCompleteEvent ev)
    {
        if (!started || ev.IsVirtualTask || ev.Player.IsDead || ev.Player.IsDisconnected) return;
        if (ev.Player.AmOwner) tasks.Completed();
        Perks.Completed(ev.Player);
    }

    private void TaskText(PlayerTaskTextLocalEvent ev)
    {
        if (started && !ev.Player.IsDead) ev.AppendText(Perks.Status(ev.Player.PlayerId));
    }

    private void OnMapOpen(AbstractMapOpenEvent ev) => Perks.Mapping.TaskMapOpen = ev is MapOpenNormalEvent;
    private void OnMapClose(MapCloseEvent ev) => Perks.Mapping.TaskMapOpen = false;

    private void UpdatePerks(GameUpdateEvent ev)
    {
        if (!started) return;
        tasks.Update(ev.Game.LocalPlayer);
        Perks.Update(ev.Game);
    }

    // Hide only the tracker (not its sibling task list) after NoS applies
    // its standard visibility policy, even when the HUD has been recreated.
    [EventPriority(EventPriority.Low)]
    private void HideTaskBar(GameHudUpdateEvent ev)
    {
        if (!started) return;
        if (tracker == null) tracker = HudManager.Instance?.TaskStuff?.GetComponentInChildren<ProgressTracker>(true);
        if (tracker != null && tracker.gameObject.activeSelf) tracker.gameObject.SetActive(false);
    }

    private void OnEnd(GameEndEvent ev) => ClearCounter();
    void IGameOperator.OnReleased() => ClearCounter();

    private void ClearCounter()
    {
        started = false;
        attacks.Clear();
        Perks.Close();
        tracker = null;
        counter?.Close();
        counter = null;
        displayed = null;
    }

    private void OnRosterChange(PlayerDieOrDisconnectEvent ev)
    {
        if (NebulaAPI.CurrentGame is { } game) UpdateCounter(game);
    }

    // Recount from synchronized player state on every client. The periodic
    // refresh also handles late state changes and a recreated HUD.
    private void OnRefresh(GameInfrequentUpdateEvent ev) => UpdateCounter(ev.Game);

    private void UpdateCounter(Game game)
    {
        if (!started || KindOf(game.LocalPlayer) is not HeroKind team) return;
        var alive = new HeroSurvivors();
        foreach (var player in game.GetAllPlayers())
            alive.Count(KindOf(player), player.IsDead, player.IsDisconnected);
        var (allies, enemies) = alive.RemainingFor(team);
        if (counter?.IsIntact != true || displayed?.team != team)
        {
            counter?.Close();
            var hud = HudManager.Instance;
            if (hud == null) return;
            counter = new HeroScore(hud.transform, team);
        }
        else if (displayed == (team, allies, enemies)) return;
        counter.Set(allies, enemies);
        displayed = (team, allies, enemies);
    }

    internal static void RequestAttack(Player attacker, Player target, int sequence) =>
        AttackRpc.Invoke((attacker, target, sequence));

    internal static bool IsResolving(Player attacker, Player target) =>
        NebulaAPI.CurrentGame?.GameMode is HeroMode mode && mode.resolving == (attacker.PlayerId, target.PlayerId);

    private static bool CanFight(Player a, Player b) => !a.IsDead && !a.IsDisconnected && !b.IsDead && !b.IsDisconnected &&
        HeroModeRules.Opponents(KindOf(a), KindOf(b));

    private void ReceiveAttack(Game game, Player attacker, Player target, int sequence)
    {
        if (!started) return;
        double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
        ResolveAttacks(game, now);
        if (!CanFight(attacker, target) || attacker.Role.GetAbility<HeroAbility>()?.CanUseKill != true) return;
        if (attacks.TryClash(attacker.PlayerId, target.PlayerId, sequence, now))
            ClashRpc.Invoke((attacker, target));
    }

    private void ResolveAttacks(Game game, double now)
    {
        while (attacks.TakeExpired(now, out var strike))
        {
            if (game.GetPlayer(strike.attacker) is not { } attacker || game.GetPlayer(strike.target) is not { } target ||
                !CanFight(attacker, target)) continue;
            // Transformation was checked when the host received this press. Keep a
            // valid last-frame hit even if the transformation expired while waiting.
            resolving = strike;
            try
            {
                attacker.MurderPlayer(target, KindOf(attacker) == HeroKind.Super ?
                    AddonDeathStates.SuperHero : AddonDeathStates.EvilHero, null, KillParameter.NormalKill);
            }
            finally { resolving = null; }
        }
    }

    [OnlyHost]
    private void CheckEnd(GameUpdateEvent ev)
    {
        if (!started) return;
        ResolveAttacks(ev.Game, UnityEngine.Time.realtimeSinceStartupAsDouble);
        var alive = new HeroSurvivors();
        foreach (var player in ev.Game.GetAllPlayers())
        {
            alive.Count(KindOf(player), player.IsDead, player.IsDisconnected);
            if (alive.Result == HeroModeResult.Playing) return;
        }
        var end = alive.Result switch
        {
            HeroModeResult.SuperWin => superWin,
            HeroModeResult.EvilWin => evilWin,
            _ => draw
        };
        ev.Game.TriggerGameEnd(end, GameEndReason.Situation);
    }

    private void CheckWin(PlayerCheckWinEvent ev)
    {
        if (ev.Player.IsDisconnected) return;
        var team = KindOf(ev.Player);
        if (ev.SetWinIf((ev.GameEnd == superWin && team == HeroKind.Super) ||
                        (ev.GameEnd == evilWin && team == HeroKind.Evil)))
            ev.Recorder.AddReason(ev.Player.PlayerId, victoryReason);
    }

    private void OnName(PlayerDecorateNameEvent ev)
    {
        if (KindOf(ev.Player).HasValue) ev.Color = ev.Player.Role.Role.Color;
    }

    private void OnVent(PlayerUpdateVentStateLocalEvent ev) => ev.CanUseVent = false;
}

// These events run before the mode container's listeners are active. Register
// at lobby creation and check the selected mode at the time of each event.
internal sealed class HeroModeSetup : AbstractModule<Game>, IGameOperator
{
    protected override void OnInjected(Game game) => this.Register(game);

    [OnlyHost]
    private void Assign(PreFixAssignmentEvent ev)
    {
        if (!HeroMode.IsSelected) return;
        var players = ev.RoleTable.GetAllPlayers().Select(entry => entry.playerId);
        foreach (var (id, kind) in HeroModeRules.Assign(players, Random.Shared))
        {
            DefinedRole role = kind == HeroKind.Super ? SuperHero.MyRole : EvilHero.MyRole;
            ev.RoleTable.EditRole(id, _ => (role, null));
        }
    }

    private void OnIntro(GameShowIntroLocalEvent ev)
    {
        if (!HeroMode.IsSelected) return;
        ev.RevealType = TeamRevealType.Teams;
        ev.TeamName = ev.RoleName;
        ev.TeamColor = ev.RoleColor;
        ev.RoleBlurb = NebulaAPI.Language.Translate("tanuki.heroMode.intro");
    }

    private void OnTasks(PlayerTasksTrySetLocalEvent ev)
    {
        if (HeroMode.IsSelected) ev.Tasks.Clear();
    }
}
