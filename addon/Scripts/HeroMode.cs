using System;
using System.Linq;
using Nebula.Configuration;
using Nebula.Roles.Assignment;
using Nebula.Utilities;
using Virial;
using Virial.Assignable;
using Virial.Attributes;
using Virial.Configuration;
using Virial.DI;
using Virial.Events.Game;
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
    private TMPro.TextMeshPro? counter;
    private (HeroKind team, int allies, int enemies)? displayed;

    // Abilities and the assignment table can be created before the intro
    // installs Game.GameMode. Use the synchronized lobby selection there.
    internal static bool IsSelected => GeneralConfigurations.CurrentGameMode == definition;
    internal static float Cooldown(HeroKind kind) => kind == HeroKind.Super ? superCooldown : evilCooldown;
    internal static HeroKind? KindOf(Player player) => player.Role?.Role == SuperHero.MyRole ? HeroKind.Super :
        player.Role?.Role == EvilHero.MyRole ? HeroKind.Evil : null;

    public bool AllowSpecialGameEnd => true;
    public bool AllowPerks => false;
    public bool CanGetTitle => false;

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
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
            config.Holder("options.tanukiHeroMode", new[] { ConfigurationTab.Settings }, new[] { definition })
                .AppendConfiguration(SoloTestLobby.Option(definition, "options.tanukiHeroMode.dummies"))
                .AppendConfiguration(superCooldown).AppendConfiguration(evilCooldown).AddTags(AddonRoleTag.Tag);
            superWin = preprocessor.CreateEnd("tanukiSuperHero", ((DefinedRole)SuperHero.MyRole).Color);
            evilWin = preprocessor.CreateEnd("tanukiEvilHero", ((DefinedRole)EvilHero.MyRole).Color);
            draw = preprocessor.CreateEnd("tanukiHeroDraw", Virial.Color.White);
            victoryReason = preprocessor.RegisterCommunicableText("end.detail.tanukiHeroMode.win");
        });
    }

    private void OnStart(GameStartEvent ev)
    {
        started = true;
        UpdateCounter(ev.Game);
    }

    private void OnEnd(GameEndEvent ev) => ClearCounter();
    void IGameOperator.OnReleased() => ClearCounter();

    private void ClearCounter()
    {
        started = false;
        if (counter != null) UnityEngine.Object.Destroy(counter.gameObject);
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
        if (counter != null && displayed == (team, allies, enemies)) return;
        if (counter == null)
        {
            var hud = HudManager.Instance;
            var template = hud?.KillButton?.cooldownTimerText;
            if (hud == null || template == null) return;
            counter = UnityEngine.Object.Instantiate(template, hud.transform);
            counter.name = "TanukiHeroSurvivors";
            counter.transform.localScale = UnityEngine.Vector3.one;
            counter.gameObject.SetAsUIAspectContent(AspectPosition.EdgeAlignments.Top, new UnityEngine.Vector3(0, .45f, -30f));
            counter.GetComponent<AspectPosition>().updateAlways = true;
            counter.rectTransform.sizeDelta = new UnityEngine.Vector2(5f, .45f);
            counter.enableAutoSizing = false;
            counter.fontSize = 1.6f;
            counter.enableWordWrapping = false;
            counter.alignment = TMPro.TextAlignmentOptions.Center;
            counter.color = UnityEngine.Color.white;
            counter.richText = true;
            counter.overrideColorTags = false;
            counter.enabled = true;
            counter.gameObject.SetActive(true);
        }
        const string blue = "#66C9FF", red = "#FF7575";
        var (allyColor, enemyColor) = team == HeroKind.Super ? (blue, red) : (red, blue);
        string friends = string.Format(NebulaAPI.Language.Translate("tanuki.heroMode.allies"), allies);
        string foes = string.Format(NebulaAPI.Language.Translate("tanuki.heroMode.enemies"), enemies);
        counter.text = $"<color={allyColor}>{friends}</color>   |   <color={enemyColor}>{foes}</color>";
        displayed = (team, allies, enemies);
    }

    [OnlyHost]
    private void CheckEnd(GameUpdateEvent ev)
    {
        if (!started) return;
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
