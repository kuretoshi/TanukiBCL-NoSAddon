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
    private static IntegerConfiguration longTasks = null!, burgerSeconds = null!;
    private static IntegerConfiguration radioSeconds = null!, radioWords = null!, okSeconds = null!;
    internal static int OkSeconds => (int)okSeconds;
    internal static int RadioWords => (int)radioWords;
    private static BoolConfiguration playerInput = null!;
    private static GameEnd taskWin = null!, survivorWin = null!, sabotageWin = null!, okWin = null!, draw = null!;
    private static CommunicableTextTag taskReason = null!, survivorReason = null!, sabotageReason = null!, okReason = null!;
    private readonly NGWordProgress progress = new();
    private bool started, meeting;
    private byte? winner;
    internal NGWordPerks Perks { get; } = new();
    internal NGWordSabotage Sabotage { get; } = new();
    internal NGWordTasks Tasks { get; } = new();
    private readonly PerkCountdowns countdowns = new();
    private NGReward[] buttons = Array.Empty<NGReward>();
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
    internal bool CanUse(NGReward kind) => InUsablePhase(kind) &&
        (!NGWordModeRules.IsSabotage(kind) || Sabotage.CanCall(kind));

    internal bool InUsablePhase(NGReward kind)
    {
        if (!started || winner.HasValue || progress.Finisher.HasValue || NGWordSubmission.Waiting ||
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
        NGWordTasks.Initialize();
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
            burgerSeconds = config.Configuration("options.tanukiNGMode.burgerSeconds", (5, 120), 30);
            radioSeconds = config.Configuration("options.tanukiNGMode.radioSeconds", (5, 180), 60);
            radioWords = config.Configuration("options.tanukiNGMode.radioWords", (10, 20), 10);
            okSeconds = config.Configuration("options.tanukiNGMode.okSeconds", (5, 60), 10);
            playerInput = config.Configuration("options.tanukiNGMode.playerInput", false);
            config.Holder("options.tanukiNGMode", new[] { ConfigurationTab.Settings }, new[] { definition })
                .AppendConfiguration(SoloTestLobby.Option(definition, "options.tanukiNGMode.dummies"))
                .AppendConfiguration(longTasks).AppendConfiguration(burgerSeconds)
                .AppendConfiguration(radioSeconds).AppendConfiguration(radioWords)
                .AppendConfiguration(okSeconds).AppendConfiguration(playerInput)
                .AppendConfiguration(NGWordSettings.Option()).AddTags(AddonRoleTag.Tag);
            taskWin = preprocessor.CreateEnd("tanukiNGTasks", new Virial.Color(91, 219, 206));
            survivorWin = preprocessor.CreateEnd("tanukiNGSurvivor", new Virial.Color(245, 140, 70));
            sabotageWin = preprocessor.CreateEnd("tanukiNGSabotage", new Virial.Color(255, 95, 63));
            okWin = preprocessor.CreateEnd("tanukiNGOkWord", new Virial.Color(71, 236, 132));
            draw = preprocessor.CreateEnd("tanukiNGDraw", Virial.Color.White);
            taskReason = preprocessor.RegisterCommunicableText("end.detail.tanukiNGMode.tasks");
            survivorReason = preprocessor.RegisterCommunicableText("end.detail.tanukiNGMode.survivor");
            sabotageReason = preprocessor.RegisterCommunicableText("end.detail.tanukiNGMode.sabotage");
            okReason = preprocessor.RegisterCommunicableText("end.detail.tanukiNGMode.okWord");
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
        // Dummies have no local task controller to report their quota. Give
        // them the same starting count for the host's perk target selection.
        if (AmongUsClient.Instance.AmHost)
            foreach (var player in ev.Game.GetAllPlayers())
                if (SoloTestLobby.IsDummy(player)) progress.SetDummyTasks(player.PlayerId, count);
        buttons = Sabotage.LoadMap(Tasks.LoadMap());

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
        if (!started) return;
        var player = ev.Game.LocalPlayer;
        bool paused = InMeeting || HeroSpeechHost.IsPresent(ExileController.Instance);
        Tasks.Update(player, ev.DeltaTime, paused);
        Perks.Update(player);
        if (player.IsDead || player.IsDisconnected || winner.HasValue) { countdowns.Close(); return; }
        int ok = player.TryGetModifier<NGWord.Instance>(out var word)
            ? word.Assignment.OkSecondsLeft(UnityEngine.Time.unscaledTimeAsDouble) : 0;
        countdowns.Update(ok, Tasks.Countdown, paused, Sabotage.Countdown);
    }

    private void TaskText(PlayerTaskTextLocalEvent ev)
    {
        if (Tasks.TaskText() is string text) ev.ReplaceBody(text);
    }

    private static int ReportedTasks(Player player) => SoloTestLobby.IsDummy(player) ? 0 : player.Tasks.CurrentTasks;

    internal (int total, int completed) LocalProgress(Player player) =>
        progress.Personal(player.PlayerId, player.Tasks.CurrentTasks, player.Tasks.CurrentCompleted);

    internal byte? PickTarget(Player caller, NGReward kind) => NGWordModeRules.Target(Random.Shared,
        caller.PlayerId, kind == NGReward.AddTask, NebulaAPI.CurrentGame!.GetAllPlayers().Select(p =>
            (p.PlayerId, progress.Total(p.PlayerId, ReportedTasks(p)) - p.Tasks.CurrentCompleted, p.IsDead, p.IsDisconnected)));

    internal void ApplyTarget(Player target, NGReward kind)
    {
        if (kind == NGReward.AddTask)
        {
            progress.AddTask(target.PlayerId, ReportedTasks(target));
            if (target.AmOwner) Tasks.AddLong(target);
        }
        else if (target.AmOwner) Tasks.Begin(kind, kind == NGReward.Radio ? (int)radioSeconds : (int)burgerSeconds);
    }

    private void OnEnd(GameEndEvent ev)
    {
        started = false;
        Tasks.Close();
        Perks.Close();
        countdowns.Close();
    }

    void IGameOperator.OnReleased() => countdowns.Close();

    [OnlyHost]
    private void OnTask(PlayerTaskCompleteEvent ev)
    {
        var player = ev.Player;
        if (!started || winner.HasValue || !progress.Complete(player.PlayerId, player.Tasks.CurrentCompleted,
            player.Tasks.CurrentTasks, ev.IsVirtualTask, player.IsDead, player.IsDisconnected, Sabotage.CommsActive)) return;
        bool canHint = player.TryGetModifier<NGWord.Instance>(out var word) && word.Assignment.CanHint;
        NGWordPerks.Grant(player, NGWordModeRules.Draw(Random.Shared, buttons, canHint), player.Tasks.CurrentCompleted);
    }

    // Only the host decides which side of the deadline a recognition landed on.
    internal bool ConfirmElimination(Player player, NGWordAssignment word, int request)
    {
        if (!AmongUsClient.Instance.AmHost || !started || winner.HasValue || progress.Finisher.HasValue ||
            player.IsDead || player.IsDisconnected || NGWordSubmission.Waiting) return false;
        var hit = word.ResolveHit(request, UnityEngine.Time.unscaledTimeAsDouble);
        if (hit == NGWordHit.Eliminate) return true;
        if (hit == NGWordHit.Win)
        {
            winner = player.PlayerId;
            NebulaAPI.CurrentGame!.TriggerGameEnd(okWin, GameEndReason.Situation);
        }
        return false;
    }

    private void CheckEnd(GameUpdateEvent ev)
    {
        if (!started || winner.HasValue) return;
        var saboteur = Sabotage.Update(InMeeting);
        if (!AmongUsClient.Instance.AmHost) return;
        if (progress.Finisher is byte id)
        {
            winner = id;
            ev.Game.TriggerGameEnd(taskWin, GameEndReason.Task);
            return;
        }
        if (saboteur is byte caller && ev.Game.GetPlayer(caller) is { IsDisconnected: false })
        {
            winner = caller;
            ev.Game.TriggerGameEnd(sabotageWin, GameEndReason.Sabotage);
            return;
        }
        var survivors = new NGWordSurvivors();
        foreach (var player in ev.Game.GetAllPlayers())
            survivors.Count(player.PlayerId, player.IsDead, player.IsDisconnected,
                player.PlayerState == AddonDeathStates.NGWord, SoloTestLobby.IsDummy(player));
        winner = survivors.Winner;
        if (winner.HasValue || survivors.Draw)
            ev.Game.TriggerGameEnd(winner.HasValue ? survivorWin : draw, GameEndReason.Situation);
    }

    private void CheckWin(PlayerCheckWinEvent ev)
    {
        if (ev.GameEnd != taskWin && ev.GameEnd != survivorWin && ev.GameEnd != sabotageWin && ev.GameEnd != okWin) return;
        if (ev.SetWinIf(ev.Player.PlayerId == winner && !ev.Player.IsDisconnected))
            ev.Recorder.AddReason(ev.Player.PlayerId, ev.GameEnd == taskWin ? taskReason :
                ev.GameEnd == sabotageWin ? sabotageReason : ev.GameEnd == okWin ? okReason : survivorReason);
    }

    // Voting finishes the discussion. It cannot eliminate an opponent.
    private void NoExile(MeetingFixExiledHostEvent ev) => ev.SetExiledPlayers(null);
    private void OnMeeting(MeetingStartEvent ev)
    {
        meeting = true;
        Tasks.Radio.Pause();
    }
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
