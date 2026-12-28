using System;
using System.Linq;
using Nebula.Modules;
using Nebula.Utilities;
using Virial;
using Virial.Assignable;
using Virial.Attributes;
using Virial.Configuration;
using Virial.Events.Game;
using Virial.Events.Player;
using Virial.Game;
using UnityEngine;

namespace TanukiBCL.Roles;

public sealed class NGWord : DefinedModifierTemplate, DefinedAllocatableModifier, RoleFilter, IAnimatedRoleDocument
{
    private static readonly BoolConfiguration Enabled = NebulaAPI.Configurations.Configuration("options.role.tanukiNGWord.enabled", false);
    private static readonly BoolConfiguration Meetings = NebulaAPI.Configurations.Configuration("options.role.tanukiNGWord.meetings", true);
    private static readonly BoolConfiguration HideOwnWord = NebulaAPI.Configurations.Configuration("options.role.tanukiNGWord.hideOwnWord", false);
    private static readonly BoolConfiguration PlayerInput = NebulaAPI.Configurations.Configuration("options.role.tanukiNGWord.playerInput", false);
    private static readonly IntegerConfiguration InputTime = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiNGWord.inputTime", (0, 12), 4, null,
        count => count == 0 ? NebulaAPI.Language.Translate("options.noLimit") :
            string.Format(NebulaAPI.Language.Translate("tanuki.ngInput.seconds"), count * 15));
    public static int InputTimeSeconds => (int)InputTime * 15;
    private static readonly IntegerConfiguration AssignCount = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiNGWord.assignCount", (0, 24), 0, null,
        count => count == 0 ? NebulaAPI.Language.Translate("options.role.tanukiNGWord.everyone") : count.ToString());
    public static int AssignmentCount => NGWordMode.IsSelected ? 0 : (int)AssignCount;
    private static int TargetCount(int available) => AssignmentCount == 0 ? available : Math.Min(AssignmentCount, available);
    public static bool UsesPlayerInput => NGWordMode.IsSelected ? NGWordMode.PlayerInput : Enabled && PlayerInput && !HeroMode.IsSelected;
    public static readonly NGWord MyRole = new();
    private static object? assignedGame;
    private NGWord() : base("tanukiNGWord", new Virial.Color(245, 140, 70), new IConfiguration[] { Enabled, Meetings, HideOwnWord, PlayerInput, InputTime, AssignCount })
    {
        ConfigurationHolder!.Illustration = VoiceRoleIcons.NGWord;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
        ConfigurationHolder.AppendConfiguration(NGWordSettings.Option());
        ConfigurationHolder.SetDisplayState(() => Enabled ? ConfigurationHolderState.Activated : ConfigurationHolderState.Inactivated);
        NebulaAPI.Logging.NebulaLogger("TanukiSpeech").Message("NG all-player option=" + (bool)Enabled + "; config=" + DataSaver.DataSaverFolderPath);
    }
    Virial.Media.Image? DefinedAssignable.IconImage => ModifierIcons.NGWord;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.ForbiddenWord();
    bool ISpawnable.IsSpawnable => Enabled;
    string ICodeName.CodeName => "TNG";
    RoleFilter HasRoleFilter.RoleFilter => this;
    bool AssignableFilter<DefinedRole>.Test(DefinedRole role) => role.ModifierFilter?.Test(this) ?? false;
    void AssignableFilter<DefinedRole>.ToggleAndShare(DefinedRole role) => role.ModifierFilter?.ToggleAndShare(this);
    void AssignableFilter<DefinedRole>.SetAndShare(DefinedRole role, bool value) => role.ModifierFilter?.SetAndShare(this, value);
    int HasAssignmentRoutine.AssignPriority => 10;
    // Assignment is global below (or in NGWordSubmission), never by category.
    // The generic category allocator's unused neutral=0 falsely excluded Jackal
    // and Sidekick in the role dictionary. Do not register those options here.
    void IAssignToCategorizedRole.GetAssignProperties(RoleCategory category, out int assign100, out int assignRandom, out int assignChance)
    { assign100 = assignRandom = assignChance = 0; }
    void HasAssignmentRoutine.TryAssign(IRoleTable table)
    {
        if (!Enabled || PlayerInput || NGWordMode.IsSelected || HeroMode.IsSelected) return;
        Assign(table, LoadWords());
    }
    internal static void Assign(IRoleTable table, NGWordEntry[] words)
    {
        var entries = words.OrderBy(_ => Guid.NewGuid()).ToArray();
        int index = 0;
        var roster = table.GetAllPlayers().ToArray();
        foreach (var player in roster.OrderBy(_ => Guid.NewGuid()).Take(TargetCount(roster.Length)))
        {
            var word = entries[index++ % entries.Length];
            table.SetModifier(player.playerId, MyRole, word.Encode(System.Random.Shared.Next(1, int.MaxValue)));
        }
    }
    // NoS freeplay bypasses modifier allocation. Apply the all-player option
    // once after intro there as well, without restoring removed modifiers.
    public static void EnsureAllPlayersAssigned()
    {
        var game = NebulaAPI.CurrentGame;
        if (!Enabled || PlayerInput || game == null || !AmongUsClient.Instance.AmHost || ReferenceEquals(game, assignedGame) || HeroMode.IsSelected || NGWordMode.IsSelected) return;
        if (PlayerControl.LocalPlayer == null || !PlayerControl.LocalPlayer.CanMove) return;
        var roster = game.GetAllPlayers().Where(p => !p.IsDisconnected && !p.IsDead).ToArray();
        if (roster.Length == 0) return;
        assignedGame = game;
        int existing = roster.Count(p => p.TryGetModifier<Instance>(out _));
        var players = roster.Where(p => !p.TryGetModifier<Instance>(out _)).OrderBy(_ => Guid.NewGuid())
            .Take(Math.Max(0, TargetCount(roster.Length) - existing)).ToArray();
        if (players.Length == 0) return;
        var entries = LoadWords().OrderBy(_ => Guid.NewGuid()).ToArray();
        for (int i = 0; i < players.Length; i++)
            players[i].AddModifier(MyRole, entries[i % entries.Length].Encode(System.Random.Shared.Next(1, int.MaxValue)));
    }
    public static string EnsureTemplate() => NGWordSettings.Files.EnsureDefault();
    private static NGWordEntry[] LoadWords() => NGWordSettings.Files.Load();
    RuntimeModifier RuntimeAssignableGenerator<RuntimeModifier>.CreateInstance(Player player, int[] args) => new Instance(player, args);
    private static readonly RemoteProcess<(Player player, int request)> EliminateRpc = new("TanukiNGModeEliminateV1", (data, _) =>
    {
        if (NGWordMode.Current != null && data.player.TryGetModifier<Instance>(out var instance))
            instance.Die(data.request);
    });
    private static readonly RemoteProcess<(Player player, int request)> HitRpc = new("TanukiNGWordHitV1", (data, _) =>
    {
        if (!data.player.TryGetModifier<Instance>(out var instance)) return;
        if (NGWordMode.Current is not { } mode) instance.Die(data.request);
        else if (mode.ConfirmElimination(data.player, instance.Assignment, data.request))
            EliminateRpc.Invoke(data);
    });
    private sealed record WordExtraDeadInfo(string Word) : Player.ExtraDeadInfo(AddonDeathStates.NGWord)
    {
        public override string ToStateText() => string.Format(NebulaAPI.Language.Translate("role.tanukiNGWord.deathWord"), Word);
    }
    public sealed class Instance : RuntimeAssignableTemplate, RuntimeModifier
    {
        DefinedModifier RuntimeModifier.Modifier => MyRole;
        internal NGWordAssignment Assignment { get; }
        private NGWordEntry? entry => Assignment.Entry;
        private int request => Assignment.Request;
        private readonly bool mode;
        private string? authorName;
        private bool used { get => Assignment.Used; set => Assignment.Used = value; }
        private TMPro.TextMeshPro? text;
        private bool meetingText;
        private readonly NGWordNameLabel nameLabel = new();
        public Instance(Player player, int[] args) : base(player)
        { Assignment = new(args); mode = NGWordMode.IsSelected; }
        void RuntimeAssignable.OnActivated()
        {
            RefreshAuthor();
        }
        internal void RefreshAuthor()
        {
            authorName = entry?.AuthorId is byte id ? NebulaAPI.CurrentGame?.GetPlayer(id)?.Name : null;
        }
        void RuntimeAssignable.DecorateNameConstantly(ref string name, bool canSeeAllInfo, bool inEndScene)
        {
            if (AmOwner || canSeeAllInfo || inEndScene) name += ModifierIcons.Tag(MyRole);
            // NoS builds the result role history with inEndScene=true, including
            // living players and former modifier instances. Never reveal it in play.
            if (inEndScene && entry != null)
            {
                string setter = entry.AuthorId.HasValue ? authorName ?? NebulaAPI.CurrentGame?.GetPlayer(entry.AuthorId.Value)?.Name ??
                    NebulaAPI.Language.Translate("role.tanukiNGWord.resultUnknown") : NebulaAPI.Language.Translate("role.tanukiNGWord.resultList");
                setter = setter.Replace("<", "＜").Replace(">", "＞");
                name += " [" + string.Format(NebulaAPI.Language.Translate("role.tanukiNGWord.resultWord"), entry.Display) +
                    " / " + string.Format(NebulaAPI.Language.Translate("role.tanukiNGWord.resultAuthor"), setter) + "]";
            }
        }
        public bool SpeechEligible => !NGWordSubmission.Waiting && entry != null && !used && !MyPlayer.IsDead && !MyPlayer.IsDisconnected &&
            AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started &&
            !HeroSpeechHost.IsPresent(IntroCutscene.Instance) && !HeroSpeechHost.IsPresent(ExileController.Instance) && (!HeroSpeechHost.IsPresent(MeetingHud.Instance) || mode || Meetings);
        public object SpeechJob => new { playerId = MyPlayer.PlayerId, kind = "ng", request,
            expires = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1400, words = entry!.Words };
        public void RecogniseSpeech(int value)
        {
            if (value != request || !SpeechEligible) return;
            used = true;
            HitRpc.Invoke((MyPlayer, request));
        }
        public void Die(int value)
        {
            if (!AmOwner || value != request || entry == null || MyPlayer.IsDead || MyPlayer.IsDisconnected) return;
            if (AmongUsClient.Instance == null || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
                HeroSpeechHost.IsPresent(IntroCutscene.Instance) || HeroSpeechHost.IsPresent(ExileController.Instance)) return;
            if (HeroSpeechHost.IsPresent(MeetingHud.Instance) && !mode && !Meetings) return;
            used = true;
            var death = HeroSpeechHost.IsPresent(MeetingHud.Instance) ? KillParameter.MeetingKill : KillParameter.NormalKill;
            MyPlayer.Suicide(AddonDeathStates.NGWord, null, death & ~KillParameter.WithOverlay);
        }
        [OnlyMyPlayer, EventPriority(EventPriority.High)]
        private void OnDeath(PlayerDieEvent ev)
        {
            // All clients already have this player's assigned word. Derive the
            // detail from the confirmed death, including meeting deaths, rather
            // than relying on the recognition RPC arriving before the kill RPC.
            if (entry != null && MyPlayer.PlayerState == AddonDeathStates.NGWord)
                MyPlayer.PlayerStateExtraInfo = new WordExtraDeadInfo(entry.Display);
        }
        private void Update(GameUpdateEvent ev)
        {
            UpdateNameLabel();
            if (!AmOwner) return;
            bool meeting = HeroSpeechHost.IsPresent(MeetingHud.Instance);
            if (text != null && meeting != meetingText) DestroyText();
            if (text == null) CreateText(meeting);
            if (text == null) return;
            string status = MyPlayer.IsDead ? "dead" : !SpeechEligible ? "paused" : HeroSpeechHost.ReadyFor(MyPlayer.PlayerId) ? "active" : "disconnected";
            string state = status == "active" ? "" : "<size=65%>" + NebulaAPI.Language.Translate("role.tanukiNGWord." + status) + "</size>";
            if (mode && !MyPlayer.IsDead && NGWordMode.Current?.HudMessage is { Length: > 0 } message)
                state = "<size=65%>" + message + "</size>" + (state.Length == 0 ? "" : "  " + state);
            string? visible = (mode || HideOwnWord) && !MyPlayer.IsDead ? Assignment.HintText : entry?.Display ?? "—";
            text.text = visible == null ? state :
                NebulaAPI.Language.Translate("role.tanukiNGWord.hud") + "「" + visible + "」" + (state.Length > 0 ? "\n" + state : "");
            text.gameObject.SetActive(!MyPlayer.IsDisconnected && text.text.Length > 0);
        }
        private void UpdateNameLabel()
        {
            bool playing = AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started;
            // Reveal every assigned word to a dead viewer, including their own
            // and dead players' words, regardless of the living-player mode.
            bool ghostViewer = PlayerControl.LocalPlayer?.Data?.IsDead == true;
            bool reveal = ghostViewer || ((mode || HideOwnWord) && !AmOwner && !MyPlayer.IsDead);
            bool visible = reveal && entry != null && playing && !MyPlayer.IsDisconnected &&
                !HeroSpeechHost.IsPresent(IntroCutscene.Instance) && !HeroSpeechHost.IsPresent(ExileController.Instance);
            nameLabel.Update(MyPlayer.PlayerId, entry?.Display ?? "", visible);
        }
        private void CreateText(bool meeting)
        {
            var template = HudManager.Instance?.KillButton?.cooldownTimerText;
            var parent = meeting ? MeetingHud.Instance?.transform : HudManager.Instance?.transform;
            if (template == null || parent == null) return;
            text = UnityEngine.Object.Instantiate(template, parent);
            text.name = "TanukiNGWord";
            text.gameObject.SetAsUIAspectContent(AspectPosition.EdgeAlignments.Top, new Vector3(0, .95f, -30));
            text.GetComponent<AspectPosition>().updateAlways = true;
            text.enableAutoSizing = false; text.fontSize = 1.3f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = new Vector2(8f, .8f);
            text.enableWordWrapping = false; text.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            text.color = new UnityEngine.Color(1f, .65f, .3f);
            meetingText = meeting;
        }
        private void DestroyText() { if (text != null) UnityEngine.Object.Destroy(text.gameObject); text = null; }
        protected override void OnReleased() { DestroyText(); nameLabel.Dispose(); base.OnReleased(); }
    }
}
