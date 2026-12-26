using System;
using System.Linq;
using Nebula.Configuration;
using Nebula.Roles.Assignment;
using Virial;
using Virial.Attributes;
using Virial.Configuration;
using Virial.DI;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Events.Role;
using Virial.Game;
using Virial.Runtime;
using Virial.Text;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostLoadAddons)]
public sealed class NGWordMode : AbstractModuleContainer, IGameModeModule, IGameOperator
{
    private static GameModeDefinition definition = null!;
    private static IntegerConfiguration longTasks = null!;
    private static BoolConfiguration playerInput = null!;
    private static GameEnd taskWin = null!, survivorWin = null!, draw = null!;
    private static CommunicableTextTag taskReason = null!, survivorReason = null!;
    private readonly NGWordProgress progress = new();
    private bool started, meeting;
    private byte? winner;
    internal NGWordPerks Perks { get; } = new();
    private (Player player, int task)? requestedMeeting;
    private string notice = "";
    private float noticeUntil;

    internal static bool IsSelected => definition != null && GeneralConfigurations.CurrentGameMode == definition;
    internal static bool PlayerInput => playerInput;
    internal static NGWordMode? Current => NebulaAPI.CurrentGame?.GameMode as NGWordMode;
    internal string HudMessage => notice.Length > 0 && UnityEngine.Time.unscaledTime < noticeUntil ? notice : Perks.HeldText;
    internal void Notify(string message)
    {
        notice = message;
        noticeUntil = UnityEngine.Time.unscaledTime + 3f;
    }
    internal bool InMeeting => meeting || HeroSpeechHost.IsPresent(MeetingHud.Instance);
    internal bool CanUse(NGReward kind)
    {
        if (!started || winner.HasValue || NGWordSubmission.Waiting ||
            HeroSpeechHost.IsPresent(IntroCutscene.Instance) || HeroSpeechHost.IsPresent(ExileController.Instance)) return false;
        var hud = MeetingHud.Instance;
        bool visible = HeroSpeechHost.IsPresent(hud);
        bool open = visible && hud.state is MeetingHud.MeetingStates.Discussion
            or MeetingHud.MeetingStates.NotVoted or MeetingHud.MeetingStates.Voted;
        return NGWordModeRules.CanUse(kind, meeting || visible, open);
    }

    public bool AllowSpecialGameEnd => true;
    // Disable the shared plant supplier. The mode grants its own perks directly.
    public bool AllowPerks => false;
    public bool CanGetTitle => false;

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        NGWordPerks.Initialize();
        // NoS's free-play allocator assigns Crewmate to both player lists, then
        // broadcasts all roles and the modifiers added by PreFixAssignment.
        definition = preprocessor.RegisterGameMode("gamemode.tanukiNGWord", 2, typeof(NGWordMode),
            () => new FreePlayRoleAllocator(), withRoleSettings: false);
        preprocessor.DIManager.RegisterContainer(() => new NGWordMode().Register(NebulaAPI.CurrentGame!));
        preprocessor.DIManager.RegisterModule<Game>(() => new NGWordModeSetup());
        preprocessor.SchedulePreprocess(PreprocessPhase.PostRoles, () =>
        {
            var config = NebulaAPI.Configurations;
            longTasks = config.Configuration("options.tanukiNGMode.longTasks", (1, 10), 5);
            playerInput = config.Configuration("options.tanukiNGMode.playerInput", false);
            config.Holder("options.tanukiNGMode", new[] { ConfigurationTab.Settings }, new[] { definition })
                .AppendConfiguration(longTasks).AppendConfiguration(playerInput)
                .AppendConfiguration(NGWordSettings.Option()).AddTags(AddonRoleTag.Tag);
            taskWin = preprocessor.CreateEnd("tanukiNGTasks", new Virial.Color(91, 219, 206));
            survivorWin = preprocessor.CreateEnd("tanukiNGSurvivor", new Virial.Color(245, 140, 70));
            draw = preprocessor.CreateEnd("tanukiNGDraw", Virial.Color.White);
            taskReason = preprocessor.RegisterCommunicableText("end.detail.tanukiNGMode.tasks");
            survivorReason = preprocessor.RegisterCommunicableText("end.detail.tanukiNGMode.survivor");
        });
    }

    private void OnStart(GameStartEvent ev)
    {
        if (started) return;
        started = true;
        // ReplaceTasks updates the playable list and synchronizes the same quota
        // to the host. Do this once, after the initial vanilla task assignment.
        int available = ShipStatus.Instance.LongTasks.ToArray().Select(t => t.TaskType).Distinct().Count();
        int count = NGWordModeRules.TaskCount((int)longTasks, available);
        ev.Game.LocalPlayer.Tasks.ReplaceTasks(0, 0, count);

        // Input collection can be cancelled by host migration during the intro.
        if (!AmongUsClient.Instance.AmHost || !PlayerInput) return;
        var missing = ev.Game.GetAllPlayers().Where(p => !p.IsDead && !p.IsDisconnected &&
            !p.TryGetModifier<NGWord.Instance>(out _)).ToArray();
        if (missing.Length == 0) return;
        var words = NGWordSettings.LoadForTimeout().OrderBy(_ => Guid.NewGuid()).ToArray();
        for (int i = 0; i < missing.Length; i++)
            missing[i].AddModifier(NGWord.MyRole, words[i % words.Length].Encode(Random.Shared.Next(1, int.MaxValue)));
    }

    private void UpdatePerks(GameUpdateEvent ev)
    {
        if (started) Perks.Update(ev.Game.LocalPlayer);
    }

    private void OnEnd(GameEndEvent ev)
    {
        started = false;
        Perks.Close();
    }

    [OnlyHost]
    private void OnTask(PlayerTaskCompleteEvent ev)
    {
        var player = ev.Player;
        if (!started || winner.HasValue || !progress.Complete(player.PlayerId, player.Tasks.CurrentCompleted,
            player.Tasks.CurrentTasks, ev.IsVirtualTask, player.IsDead, player.IsDisconnected)) return;
        bool canHint = player.TryGetModifier<NGWord.Instance>(out var word) && word.Assignment.CanHint;
        NGWordPerks.Grant(player, NGWordModeRules.Draw(Random.Shared, canHint), player.Tasks.CurrentCompleted);
    }

    [OnlyHost]
    private void CheckEnd(GameUpdateEvent ev)
    {
        if (!started) return;
        if (progress.Finisher is byte id)
        {
            winner = id;
            ev.Game.TriggerGameEnd(taskWin, GameEndReason.Task);
            return;
        }
        var survivors = new NGWordSurvivors();
        foreach (var player in ev.Game.GetAllPlayers())
            survivors.Count(player.PlayerId, player.IsDead, player.IsDisconnected, player.PlayerState == AddonDeathStates.NGWord);
        winner = survivors.Winner;
        if (winner.HasValue || survivors.Draw)
            ev.Game.TriggerGameEnd(winner.HasValue ? survivorWin : draw, GameEndReason.Situation);
    }

    private void CheckWin(PlayerCheckWinEvent ev)
    {
        if (ev.GameEnd != taskWin && ev.GameEnd != survivorWin) return;
        if (ev.SetWinIf(ev.Player.PlayerId == winner && !ev.Player.IsDisconnected))
            ev.Recorder.AddReason(ev.Player.PlayerId, ev.GameEnd == taskWin ? taskReason : survivorReason);
    }

    // Voting finishes the discussion. It cannot eliminate an opponent.
    private void NoExile(MeetingFixExiledHostEvent ev) => ev.SetExiledPlayers(null);
    private void OnMeeting(MeetingStartEvent ev) => meeting = true;
    private void OnMeetingEnd(MeetingEndEvent ev) { meeting = false; Perks.CloseMeeting(); }

    internal void RequestMeeting(Player player, int task)
    {
        if (requestedMeeting != null) return;
        requestedMeeting = (player, task);
        // NoS runs the host's local acceptance event during the request. A
        // rejected call must leave the charge available for a later attempt.
        try
        {
            player.RequestEmergencyMeeting(canInvokeInSabo: true, consumeEmergencyButton: false,
                showReporterBody: true, ignoreReporterDeath: false);
        }
        finally { requestedMeeting = null; }
    }

    private void OnAccepted(MeetingRequestAcceptedHostEvent ev)
    {
        meeting = true;
        if (requestedMeeting is { } pending && ev.Reported == null && ev.Reporter == pending.player)
            Perks.AcceptMeeting(pending.player, pending.task);
    }
}

// Both events can precede registration of the game mode's own listeners.
internal sealed class NGWordModeSetup : AbstractModule<Game>, IGameOperator
{
    protected override void OnInjected(Game game) => this.Register(game);

    [OnlyHost]
    private void Assign(PreFixAssignmentEvent ev)
    {
        if (NGWordMode.IsSelected && !NGWordMode.PlayerInput)
            NGWord.Assign(ev.RoleTable, NGWordSettings.LoadForTimeout());
    }

    private void Intro(GameShowIntroLocalEvent ev)
    {
        if (!NGWordMode.IsSelected) return;
        ev.TeamName = NebulaAPI.Language.Translate("gamemode.tanukiNGWord");
        ev.RoleBlurb = NebulaAPI.Language.Translate("tanuki.ngMode.intro");
    }
}
