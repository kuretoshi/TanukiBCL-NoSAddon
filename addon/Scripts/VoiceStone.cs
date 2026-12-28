using System;
using System.Collections.Generic;
using System.Linq;
using Nebula.Game;
using Nebula.Modules;
using Nebula.Roles.Crewmate;
using Nebula.Utilities;
using Virial;
using Virial.Assignable;
using Virial.Attributes;
using Virial.Components;
using Virial.Compat;
using Virial.Configuration;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Game;

namespace TanukiBCL.Roles;

public sealed class VoiceStone : DefinedRoleTemplate, DefinedRole, IAnimatedRoleDocument
{
    private static readonly FloatConfiguration Cooldown = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceStone.cooldown", (5f, 120f, 5f), 25f, FloatConfigurationDecorator.Second);
    private static readonly FloatConfiguration Lifetime = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceStone.lifetime", (5f, 60f, 5f), 15f, FloatConfigurationDecorator.Second);
    private static readonly FloatConfiguration Wait = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceStone.wait", (1f, 10f, 1f), 5f, FloatConfigurationDecorator.Second);
    private static readonly IntegerConfiguration Maximum = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceStone.maximum", (1, 12), 8);
    private static readonly IntegerConfiguration Limit = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceStone.limit", (1, 5), 2);
    private static readonly FloatConfiguration CharacterWidth = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceStone.width", (.2f, .8f, .05f), .45f);
    public static readonly VoiceStone MyRole = new();
    private VoiceStone() : base("tanukiVoiceStone", Virial.Color.ImpostorColor, RoleCategory.CrewmateRole, Crewmate.MyTeam,
        new IConfiguration[] { Cooldown, Wait, Lifetime, Maximum, CharacterWidth, Limit })
    {
        ConfigurationHolder!.Illustration = VoiceStoneVisual.Icon;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
    }
    bool DefinedRole.IsMadmate => true;
    Virial.Media.Image? DefinedAssignable.IconImage => VoiceStoneVisual.Icon;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.Stone();
    bool IAssignableDocument.HasWinCondition => true;
    RuntimeRole RuntimeAssignableGenerator<RuntimeRole>.CreateInstance(Player player, int[] args) => new Instance(player);
    public sealed class Instance : RuntimeAssignableTemplate, RuntimeRole
    {
        private Ability? ability;
        public Instance(Player player) : base(player) { }
        DefinedRole RuntimeRole.Role => MyRole;
        RoleTaskType RuntimeRole.TaskType => RoleTaskType.NoTask;
        bool RuntimeAssignable.CanFixComm => false;
        bool RuntimeAssignable.CanFixLight => false;
        IEnumerable<IPlayerAbility?> RuntimeAssignable.MyAbilities => new IPlayerAbility?[] { ability };
        void RuntimeAssignable.OnActivated() => ability = new Ability(MyPlayer).Register(this);
        [OnlyMyPlayer]
        private void Win(PlayerCheckWinEvent ev) => ev.SetWinIf(ev.GameEnd == NebulaGameEnd.ImpostorWin);
        [OnlyMyPlayer]
        private void BlockWin(PlayerBlockWinEvent ev) => ev.SetBlockedIf(ev.GameEnd == NebulaGameEnd.CrewmateWin);
    }
    private static readonly RemoteProcess<(Player player, int sequence, bool neural)> ArmRpc = new("TanukiVoiceStoneArmV5",
        (m, _) => m.player.Role.GetAbility<Ability>()?.Begin(m.sequence, m.neural));
    private static readonly RemoteProcess<(Player player, int sequence, string word)> WordReadyRpc = new("TanukiVoiceStoneWordReadyV1",
        (m, _) => m.player.Role.GetAbility<Ability>()?.WordReady(m.sequence, m.word));
    private static readonly RemoteProcess<(Player player, int sequence, string word, float[] path)> PlaceRpc = new("TanukiVoiceStonePlacePathV1",
        (m, _) => m.player.Role.GetAbility<Ability>()?.Place(m.sequence, m.word, m.path));
    private static readonly RemoteProcess<(Player player, int sequence)> CancelRpc = new("TanukiVoiceStoneCancelPathV1",
        (m, _) => m.player.Role.GetAbility<Ability>()?.CancelPlacement(m.sequence));
    public sealed class Ability : AbstractPlayerAbility, IPlayerAbility
    {
        private static int nextSequence;
        private readonly VoiceStoneRequest request = new();
        private readonly VoiceStonePlacement placement = new();
        private readonly List<VoiceStoneVisual> stones = new();
        private readonly List<VoiceStonePoint> drawing = new();
        private ModAbilityButton? button;
        private IVisualTimer? normalCooldown, retryCooldown;
        private VoiceStonePlacementPreview? preview;
        private double nextUse;
        private bool dragging, movementLocked;
        private string movementTag = "";
        private double Now => UnityEngine.Time.unscaledTimeAsDouble;
        private bool Alive => !MyPlayer.IsDead && !MyPlayer.IsDisconnected;
        private bool Listening => request.Waiting && Now < request.RecordUntil;
        private bool Available => Alive && AmongUsClient.Instance != null &&
            AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started &&
            !HeroSpeechHost.IsPresent(MeetingHud.Instance) && !HeroSpeechHost.IsPresent(IntroCutscene.Instance) &&
            !HeroSpeechHost.IsPresent(ExileController.Instance);
        private bool Eligible => Available && MyPlayer.CanMove;
        public bool SpeechEligible => Available;
        public object SpeechJob => new { playerId = MyPlayer.PlayerId, kind = "stone", request = request.Waiting ? request.Sequence : 0,
            expires = request.Waiting ? request.SpeechExpiresUtc : 0,
            recognizer = (request.Waiting ? request.LocalNeural : HeroSpeechHost.NeuralFor(MyPlayer.PlayerId)) ? "local-neural" : "local", recordUntil = request.Waiting ? request.RecordUntilUtc : 0, recordStarted = request.Waiting ? request.RecordStartedUtc : 0,
            words = Array.Empty<string>(), maxCharacters = (int)Maximum };
        public Ability(Player player) : base(player)
        {
            if (!AmOwner) return;
            button = NebulaAPI.Modules.AbilityButton(this, player, VirtualKeyInput.FixedAbility, Cooldown,
                "tanukiVoiceStone.arm", VoiceStoneVisual.Icon,
                _ => Eligible && !request.Waiting && !placement.Pending && Now >= nextUse && HeroSpeechHost.ReadyFor(player.PlayerId),
                _ => Alive);
            button.EffectTimer = new HeroTransformTimer(
                () => Math.Max(0, (placement.Pending ? placement.Expires : request.RecordUntil) - Now),
                () => placement.Pending ? (float)VoiceStonePlacement.Duration : (float)Wait, () => Listening || placement.Pending);
            normalCooldown = button.CoolDownTimer;
            retryCooldown = NebulaAPI.Modules.Timer(this, .5f);
            button.OnClick = _ => ArmRpc.Invoke((MyPlayer, ++nextSequence, HeroSpeechHost.NeuralFor(MyPlayer.PlayerId)));
            button.StartCoolDown();
        }
        internal void Begin(int sequence, bool neural)
        {
            if (!Eligible || placement.Pending || Now + .75 < nextUse ||
                !request.Arm(sequence, Now, Wait, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), neural)) return;
            nextUse = Now + (float)Cooldown;
            Log("Listening request=" + sequence);
            if (AmOwner && button != null) { button.CoolDownTimer = normalCooldown; button.StartEffect(); button.StartCoolDown(); }
        }
        public void RecogniseSpeech(int sequence, string word)
        {
            bool validWord = VoiceStoneRules.TryWord(word, Maximum, out string accepted);
            Log("Result received request=" + sequence + "; expected=" + request.Sequence +
                "; waiting=" + request.Waiting + "; eligible=" + Eligible + "; expired=" + (Now >= request.Expires) +
                "; validWord=" + validWord + "; maximum=" + (int)Maximum + "; characters=" + VoiceStoneRules.Count(word));
            if (!Eligible || !request.Waiting || sequence != request.Sequence || Now >= request.Expires ||
                !validWord) return;
            WordReadyRpc.Invoke((MyPlayer, sequence, accepted));
        }
        private void Log(string message) => NebulaAPI.Logging.NebulaLogger("TanukiVoiceStone").Message(
            "Player=" + MyPlayer.PlayerId + "; " + message);
        // RPC callbacks belong to the containing role's generated closure,
        // so their entry points must also be accessible at runtime. NoS's
        // hidden-member compiler otherwise accepts calls the CLR rejects.
        internal void WordReady(int sequence, string word)
        {
            if (!Available || placement.Pending ||
                !request.Accept(sequence, Now, word, Maximum, out string accepted, 1)) return;
            if (!placement.Begin(sequence, accepted, Now, Maximum)) return;
            Log("Drawing ready request=" + sequence);
            if (AmOwner) { button?.InterruptEffect(); button?.StartEffect(); }
        }
        internal void Place(int sequence, string word, float[] path)
        {
            if (!Available) return;
            var position = MyPlayer.TruePosition;
            if (!placement.TryPlace(sequence, word, Now, path, position.x, position.y, CharacterWidth, out var points, AmOwner ? 0 : 1)) return;
            while (stones.Count >= (int)Limit) { stones[0].Dispose(); stones.RemoveAt(0); }
            CreateStone(word, points);
            Log("Placed request=" + sequence);
            StopListening(); EndDrawing();
        }
        private void CreateStone(string word, VoiceStonePoint[] path)
        {
            try { stones.Add(new VoiceStoneVisual(word, path, CharacterWidth, Lifetime)); }
            catch (Exception ex) { NebulaAPI.Logging.NebulaLogger("TanukiVoiceStone").Error(ex.ToString()); }
        }
        internal void CancelPlacement(int sequence)
        {
            if (!placement.Pending || sequence != placement.Sequence) return;
            placement.Cancel(); EndDrawing(); Retry();
        }
        private void Retry()
        {
            nextUse = Now + .5;
            if (AmOwner && button != null) { button.InterruptEffect(); button.CoolDownTimer = retryCooldown; button.StartCoolDown(); }
        }
        private void InputUpdate(GameHudUpdateEvent ev)
        {
            if (!AmOwner || !placement.Pending) return;
            if (!Available || Now >= placement.Expires) { CancelRpc.Invoke((MyPlayer, placement.Sequence)); return; }
            if (UnityEngine.Input.GetMouseButtonDown(1) || UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.Escape))
            { CancelRpc.Invoke((MyPlayer, placement.Sequence)); return; }
            bool blocked = NebulaInput.SomeUiIsActive || AmongUsUtil.MapIsOpen || !UnityEngine.Application.isFocused;
            if (blocked && dragging) { Log("Drawing cancelled: UI, map or focus changed"); CancelRpc.Invoke((MyPlayer, placement.Sequence)); return; }
            if (blocked)
            {
                if (UnityEngine.Input.GetMouseButtonDown(0)) Log("Drawing blocked: UI=" + NebulaInput.SomeUiIsActive + "; map=" + AmongUsUtil.MapIsOpen + "; focused=" + UnityEngine.Application.isFocused);
                return;
            }
            if (dragging && !Eligible) { CancelRpc.Invoke((MyPlayer, placement.Sequence)); return; }
            if (!dragging) { TryStartDrawing(); return; }
            if (UnityEngine.Input.GetMouseButton(0)) AppendMouse();
            else FinishDrawing();
        }
        private void TryStartDrawing()
        {
            if (!UnityEngine.Input.GetMouseButtonDown(0)) return;
            if (!Eligible) { Log("Drawing blocked: player cannot move"); return; }
            var over = PassiveButtonManager.Instance?.currentOver;
            // World objects may have passive buttons too. Only actual HUD/UI
            // targets block a stroke; their object names are not an input API.
            if (over != null && (over.gameObject.layer == UnityEngine.LayerMask.NameToLayer("UI") ||
                (HudManager.Instance != null && over.transform.IsChildOf(HudManager.Instance.transform))))
            { Log("Drawing blocked by HUD: " + over.gameObject.name); return; }
            if (!MousePoint(out var point)) { Log("Drawing blocked: world camera unavailable"); return; }
            var position = MyPlayer.TruePosition;
            if (Math.Pow(point.X - position.x, 2) + Math.Pow(point.Y - position.y, 2) > 4)
            { Log("Drawing blocked: start is more than two units from player"); return; }
            try { StartDrawing(point); }
            catch (Exception ex)
            {
                CancelRpc.Invoke((MyPlayer, placement.Sequence));
                NebulaAPI.Logging.NebulaLogger("TanukiVoiceStone").Error(ex.ToString());
            }
        }
        private void StartDrawing(VoiceStonePoint point)
        {
            drawing.Clear();
            if (!VoiceStonePath.TryAppend(drawing, point, VoiceStonePath.MaximumLength(VoiceStoneRules.Count(placement.Word), CharacterWidth))) return;
            preview ??= new VoiceStonePlacementPreview(placement.Word, CharacterWidth);
            preview.SetPath(drawing);
            movementTag = "tanuki.voiceStone.draw." + MyPlayer.PlayerId + "." + placement.Sequence;
            Nebula.Player.PlayerModInfo.RpcAttrModulator.LocalInvoke((MyPlayer.PlayerId,
                new Nebula.Player.SpeedModulator(0f, Vector2.One, true, (float)Math.Max(.1, placement.Expires - Now), false,
                    -1000000, movementTag, false), false));
            movementLocked = true; dragging = true;
            Log("Drawing started request=" + placement.Sequence);
        }
        private static bool MousePoint(out VoiceStonePoint point)
        {
            point = default;
            var camera = UnityEngine.Camera.main;
            var wide = NebulaGameManager.Instance?.WideCamera;
            if (camera == null || wide == null) return false;
            var screen = camera.ScreenToWorldPoint(UnityEngine.Input.mousePosition);
            var world = wide.ConvertToWorldPos(new Vector2(screen.x, screen.y));
            point = new VoiceStonePoint(world.x, world.y);
            return float.IsFinite(point.X) && float.IsFinite(point.Y);
        }
        private void AppendMouse(bool finishing = false)
        {
            if (!MousePoint(out var point)) return;
            if (!finishing && drawing.Count > 0)
            {
                var last = drawing[drawing.Count - 1];
                if (Math.Pow(point.X - last.X, 2) + Math.Pow(point.Y - last.Y, 2) < .05 * .05) return;
            }
            if (VoiceStonePath.TryAppend(drawing, point,
                VoiceStonePath.MaximumLength(VoiceStoneRules.Count(placement.Word), CharacterWidth))) preview?.SetPath(drawing);
        }
        private void FinishDrawing()
        {
            AppendMouse(true);
            var path = VoiceStonePath.Flatten(drawing);
            var position = MyPlayer.TruePosition;
            ReleaseMovement(); dragging = false; drawing.Clear(); preview?.SetPath(drawing);
            if (!VoiceStonePath.TryValidate(path, position.x, position.y, VoiceStoneRules.Count(placement.Word), CharacterWidth, out _))
            { Log("Drawing too short or invalid; candidate retained; points=" + path.Length / 2); return; }
            PlaceRpc.Invoke((MyPlayer, placement.Sequence, placement.Word, path));
        }
        private void ReleaseMovement()
        {
            if (!movementLocked) return;
            movementLocked = false;
            string tag = movementTag;
            movementTag = "";
            if (NebulaGameManager.Instance != null)
                Nebula.Player.PlayerModInfo.RpcRemoveAttrByTag.LocalInvoke((MyPlayer.PlayerId, tag));
        }
        private void EndDrawing()
        {
            ReleaseMovement(); dragging = false; drawing.Clear();
            preview?.Dispose(); preview = null;
        }
        private void Update(GameUpdateEvent ev)
        {
            // Stop accepting local recognition at the exact deadline. Keep the
            // RPC pending briefly so an in-time result can reach slower peers.
            if (request.Waiting && (!Available || Now >= request.Expires + 1))
            {
                bool failed = request.Waiting && Available;
                Log("Listening ended without a result");
                StopListening();
                if (failed) Retry();
            }
            if (placement.Pending && (!Available || Now >= placement.Expires + (AmOwner ? 0 : 1)))
            { placement.Cancel(); EndDrawing(); if (Available) Retry(); }
            foreach (var stone in stones) stone.Update();
            stones.RemoveAll(stone => stone.Expired);
            if (MyPlayer.IsDisconnected) Clear();
            if (AmOwner) button?.SetLabel(placement.Pending ? "tanukiVoiceStone.draw" : Listening ? (request.LocalNeural ? "tanukiVoiceStone.localRecording" : "tanukiVoiceStone.listening") : request.Waiting ? "tanukiVoiceStone.processing" : "tanukiVoiceStone.arm");
        }
        private void StopListening() { request.Cancel(); if (AmOwner) button?.InterruptEffect(); }
        private void Clear() { StopListening(); placement.Cancel(); EndDrawing(); foreach (var stone in stones) stone.Dispose(); stones.Clear(); }
        private void OnMeeting(MeetingStartEvent ev) => Clear();
        private void OnGameEnd(GameEndEvent ev) => Clear();
        void IGameOperator.OnReleased() => Clear();
    }
}
