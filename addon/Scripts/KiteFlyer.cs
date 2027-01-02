using System;
using Nebula.Modules;
using Nebula.Modules.ScriptComponents;
using Virial;
using Virial.Assignable;
using Virial.Components;
using Virial.Compat;
using Virial.Configuration;
using Virial.Events.Game;
using Virial.Game;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

public sealed class KiteFlyer : DefinedSingleAbilityRoleTemplate<KiteFlyer.Ability>, DefinedRole, IAnimatedRoleDocument
{
    private static readonly RoleTeam MyTeam = NebulaAPI.Preprocessor!.CreateTeam(
        "teams.tanukiKite", new Virial.Color(255, 159, 54), TeamRevealType.OnlyMe);
    private static readonly BoolConfiguration Automatic = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiKite.automatic", true);
    private static readonly IntegerConfiguration FixedCount = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiKite.count", (1, 23), 3);
    private static readonly FloatConfiguration Duration = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiKite.seconds", (1f, 90f, 1f), 15f, FloatConfigurationDecorator.Second);
    private static readonly FloatConfiguration Cooldown = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiKite.cooldown", (0f, 60f, 1f), 10f, FloatConfigurationDecorator.Second);
    internal static readonly Nebula.Utilities.WrapSpriteLoader Kite = VoiceRoleIcons.Cached("RoleIcons/Kite.png", 1.46f);
    private static readonly Nebula.Utilities.WrapSpriteLoader Cut = VoiceRoleIcons.Cached("RoleIcons/KiteCut.png", 1.46f);
    private static readonly Nebula.Utilities.WrapSpriteLoader Pass = VoiceRoleIcons.Cached("RoleIcons/KitePass.png", 1.46f);
    private static readonly Nebula.Utilities.WrapSpriteLoader Recall = VoiceRoleIcons.Cached("RoleIcons/KiteRecall.png", 1.46f);
    private static readonly Nebula.Utilities.WrapSpriteLoader Up = VoiceRoleIcons.Cached("RoleIcons/KiteUp.png", 1.46f);
    private static readonly Nebula.Utilities.WrapSpriteLoader Down = VoiceRoleIcons.Cached("RoleIcons/KiteDown.png", 1.46f);
    public static readonly KiteFlyer MyRole = new();
    private const float Reach = 1.8f;
    internal enum Action : byte { Tie, Cut, Pass, Recall, Raise, Lower }
    private KiteFlyer() : base("tanukiKite", MyTeam.Color, RoleCategory.NeutralRole, MyTeam,
        new IConfiguration[] { Automatic, FixedCount, Duration, Cooldown })
    {
        ConfigurationHolder!.Illustration = Kite;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
    }

    bool DefinedRole.IsKiller => true;
    Virial.Media.Image? DefinedAssignable.IconImage => Kite;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.FlyKites();
    bool IAssignableDocument.HasWinCondition => true;
    public override Ability CreateAbility(Player player, int[] arguments) => new(player);
    internal static void Start(KiteRound round, int players) => round.Start(players, Automatic, FixedCount);

    private static readonly RemoteProcess<(Player owner, int phase, int sequence, byte action, byte target)> Request =
        new("TanukiKiteRequestV2", (m, _) =>
        {
            if (AmongUsClient.Instance.AmHost)
                m.owner.Role.GetAbility<Ability>()?.Validate(m.phase, m.sequence, (Action)m.action, m.target);
        });
    private static readonly RemoteProcess<(Player owner, int phase, int sequence, byte action, byte target)> Apply =
        new("TanukiKiteApplyV2", (m, _) =>
            m.owner.Role.GetAbility<Ability>()?.Receive(m.phase, m.sequence, (Action)m.action, m.target));

    public sealed class Ability : AbstractPlayerAbility, IPlayerAbility
    {
        private static int serial;
        private readonly KiteGame game;
        private readonly ModAbilityButton? tie, cut, select;
        private readonly TMPro.TMP_Text? riderName;
        private byte selected = byte.MaxValue;
        private int lastHeight = -1;
        private int applied, lastCount = -1, lastSeconds = -1;
        private double ready;
        private byte Id => MyPlayer.PlayerId;
        private KiteRound Round => game.Round;
        private bool Living => !MyPlayer.IsDead && !MyPlayer.IsDisconnected;
        private bool Available => Living && game.Playing && !Round.Held(Id) && !MyPlayer.WillDie;
        private static double Now => UnityEngine.Time.timeAsDouble;

        public Ability(Player player) : base(player)
        {
            game = NebulaAPI.CurrentGame!.GetModule<KiteGame>()!;
            ResetCooldown();
            if (!AmOwner) return;
            var tracker = ObjectTrackers.ForPlayer(this, Reach, player,
                p => ObjectTrackers.StandardPredicate(p) && CanTie(p), new UnityEngine.Color(1f, .62f, .21f));
            tie = NebulaAPI.Modules.AbilityButton(this, player, VirtualKeyInput.FixedAbility, 0f,
                "tanukiKite.tie", Kite, _ => Available && player.CanMove && Now >= ready && tracker.CurrentTarget != null, _ => Living);
            tie.CoolDownTimer = new HeroTransformTimer(() => Math.Max(0, ready - Now), () => Cooldown, () => Now < ready);
            tie.ShowUsesIcon(0, "0");
            tie.OnClick = _ =>
            {
                if (tracker.CurrentTarget is { } target) Send(Action.Tie, target.PlayerId);
            };
            cut = NebulaAPI.Modules.AbilityButton(this, player, VirtualKeyInput.SecondaryAbility, 0f,
                "tanukiKite.cut", Cut, _ => Available && player.CanMove && Round.Count(Id) > 0,
                _ => Living && Round.Count(Id) > 0);
            cut.ShowUsesIcon(0, "–");
            cut.OnClick = _ => Send(Action.Cut);
            var pass = NebulaAPI.Modules.AbilityButton(this, player, VirtualKeyInput.Kill, 0f,
                "tanukiKite.pass", Pass, _ => Available && player.CanMove && tracker.CurrentTarget != null,
                _ => Living && Round.InHand(Id) > 0);
            pass.OnClick = _ =>
            {
                if (tracker.CurrentTarget is { } target) Send(Action.Pass, target.PlayerId);
            };
            var carrier = ObjectTrackers.ForPlayer(this, Reach, player,
                p => ObjectTrackers.StandardPredicate(p) && CanRecallFrom(p), new UnityEngine.Color(.23f, .95f, .85f));
            var recall = NebulaAPI.Modules.AbilityButton(this, player, false, true, VirtualKeyInput.None, null, 0f,
                "tanukiKite.recall", Recall, _ => Available && player.CanMove && carrier.CurrentTarget != null,
                _ => Living && Round.CanRecall(Id));
            recall.OnClick = _ =>
            {
                if (carrier.CurrentTarget is { } target && CanRecallFrom(target)) Send(Action.Recall, target.PlayerId);
            };

            ModAbilityButton Control(string label, Virial.Media.Image icon, int step) =>
                NebulaAPI.Modules.AbilityButton(this, player, false, true, VirtualKeyInput.None, null, 0f,
                    "tanukiKite." + label, icon, _ => Available && player.CanMove &&
                        (step == 0 || Round.CanAdjust(Id, selected, step)), _ => Living && Round.Count(Id) > 0);
            select = Control("select", Kite, 0);
            select.ShowUsesIcon(0, "–");
            var label = ((ModAbilityButtonImpl)select).VanillaButton.buttonLabelText;
            riderName = UnityEngine.Object.Instantiate(label, label.transform.parent);
            riderName.transform.localPosition += new UnityEngine.Vector3(0, .34f, -.01f);
            riderName.richText = false;
            riderName.enableWordWrapping = false;
            select.OnClick = _ => SelectNext();
            Control("up", Up, 1).OnClick = _ => Send(Action.Raise, selected);
            Control("down", Down, -1).OnClick = _ => Send(Action.Lower, selected);
        }

        private void Send(Action action, byte target = byte.MaxValue) =>
            Request.Invoke((MyPlayer, Round.Phase, ++serial, (byte)action, target));

        private void SelectNext()
        {
            var targets = Round.Targets(Id);
            if (targets.Count == 0) return;
            int i = 0;
            while (i < targets.Count && targets[i] != selected) i++;
            selected = targets[i + 1 < targets.Count ? i + 1 : 0];
            lastHeight = -1;
        }

        private void UpdateControls(int count)
        {
            if (count == 0) { selected = byte.MaxValue; return; }
            if (!Round.Owns(Id, selected)) SelectNext();
            int level = Round.Height(selected);
            if (level == lastHeight) return;
            lastHeight = level;
            riderName!.text = NebulaAPI.CurrentGame!.GetPlayer(selected)?.Name ?? "?";
            select!.UpdateUsesIcon($"<size=75%><nobr>{level}/{KiteRound.MaxHeight}</nobr></size>");
        }

        private static bool OnGround(Player p) => !p.IsDived && !p.IsBlown && !p.IsTeleporting &&
            !p.VanillaPlayer.inVent && !p.VanillaPlayer.onLadder && !p.VanillaPlayer.inMovingPlat;
        private static bool CanInteract(Player p) => !p.IsDisconnected &&
            !p.IsDead && !p.WillDie && !p.IsInvisible && OnGround(p);
        private bool CanTie(Player p) => Round.CanTie(Id, p.PlayerId) && CanInteract(p);
        private bool CanRecallFrom(Player p) => Round.CanRecallFrom(Id, p.PlayerId) && CanInteract(p);
        private void ResetCooldown() => ready = Now + (float)Cooldown;
        private void TaskStart(TaskPhaseStartEvent ev) => ResetCooldown();

        internal void Validate(int phase, int sequence, Action action, byte target)
        {
            if (!Available || !OnGround(MyPlayer) || !Round.Accept(Id, phase, sequence)) return;
            if (action != Action.Tie && Round.Count(Id) == 0) return;
            switch (action)
            {
                case Action.Tie:
                case Action.Pass:
                case Action.Recall:
                    if (action == Action.Tie && Now < ready || action == Action.Pass && Round.InHand(Id) == 0) return;
                    var p = NebulaAPI.CurrentGame!.GetPlayer(target);
                    if (p == null || !(action == Action.Recall ? CanRecallFrom(p) : CanTie(p)) ||
                        MyPlayer.TruePosition.Distance(p.TruePosition) > Reach + .35f ||
                        PhysicsHelpers.AnythingBetween(MyPlayer.UnityTruePosition, p.UnityTruePosition, Constants.ShipAndObjectsMask, false)) return;
                    break;
                case Action.Raise:
                case Action.Lower:
                    if (!Round.CanAdjust(Id, target, action == Action.Raise ? 1 : -1)) return;
                    break;
                case Action.Cut:
                    break;
                default: return;
            }
            Apply.Invoke((MyPlayer, phase, sequence, (byte)action, target));
        }

        internal void Receive(int phase, int sequence, Action action, byte target)
        {
            if (phase != Round.Phase || sequence <= applied || Round.InMeeting || Round.Finished || !Living) return;
            applied = sequence;
            switch (action)
            {
                case Action.Cut: game.Release(MyPlayer, true); return;
                case Action.Recall:
                    if (!Round.Recall(Id, target)) return;
                    break;
                case Action.Raise: Round.Adjust(Id, target, 1); return;
                case Action.Lower: Round.Adjust(Id, target, -1); return;
                case Action.Pass:
                    if (NebulaAPI.CurrentGame!.GetPlayer(target) is not { IsDead: false, IsDisconnected: false } ||
                        !Round.Pass(Id, target)) return;
                    break;
                case Action.Tie:
                    if (NebulaAPI.CurrentGame!.GetPlayer(target) is { IsDead: false, IsDisconnected: false } p &&
                        Round.Tie(Id, target, Now))
                    {
                        ResetCooldown();
                        game.Lift(MyPlayer, p);
                    }
                    return;
                default: return;
            }
            game.Follow(MyPlayer);
        }

        private void Update(GameUpdateEvent ev)
        {
            if (!Living) { game.Release(MyPlayer, false); return; }
            if (!game.Playing) return;
            int count = Round.Count(Id);
            if (AmOwner)
            {
                UpdateControls(count);
                if (count != lastCount) tie!.UpdateUsesIcon($"<size=75%><nobr>{count}/{Round.Required}</nobr></size>");
                int seconds = count >= Round.Required ? (int)Math.Ceiling(Round.Remaining(Id, Now, Duration)) : -1;
                if (count != lastCount || seconds != lastSeconds)
                    cut!.UpdateUsesIcon(seconds < 0 ? "–" : seconds + "s");
                lastCount = count;
                lastSeconds = seconds;
            }
            if (count == 0) return;
            game.Follow(MyPlayer);
            if (Available && AmongUsClient.Instance.AmHost && ev.Game.GameMode?.AllowSpecialGameEnd == true &&
                Round.TryWin(Id, Now, Duration))
                game.Win(MyPlayer);
        }

        private void Draw(GameLateUpdateEvent ev)
        {
            if (Round.Count(Id) > 0 && Living && game.Playing) game.Draw(MyPlayer);
        }

        void IGameOperator.OnReleased() => game.Release(MyPlayer, false);
    }
}
