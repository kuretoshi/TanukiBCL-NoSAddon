using System;
using Nebula.Modules;
using Nebula.Modules.ScriptComponents;
using Nebula.Utilities;
using Virial;
using Virial.Assignable;
using Virial.Components;
using Virial.Compat;
using Virial.Configuration;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Game;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

public sealed class TopMaker : DefinedSingleAbilityRoleTemplate<TopMaker.Ability>, DefinedRole, IAnimatedRoleDocument
{
    internal static readonly RoleTeam MyTeam = NebulaAPI.Preprocessor!.CreateTeam(
        "teams.tanukiTop", new Virial.Color(60, 214, 202), TeamRevealType.OnlyMe);
    private static readonly FloatConfiguration Duration = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiTopMaker.seconds", (1f, 60f, 1f), 10f, FloatConfigurationDecorator.Second);
    internal static readonly FloatConfiguration MakeCooldown = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiTopMaker.cooldown", (0f, 60f, 1f), 15f, FloatConfigurationDecorator.Second);
    internal static readonly WrapSpriteLoader TopIcon = VoiceRoleIcons.Cached("RoleIcons/Top.png", 1.46f);
    private static readonly WrapSpriteLoader ShootIcon = VoiceRoleIcons.Cached("RoleIcons/TopShoot.png", 1.46f);
    public static readonly TopMaker MyRole = new();
    private const float Reach = 1.8f;

    private TopMaker() : base("tanukiTopMaker", MyTeam.Color, RoleCategory.NeutralRole, MyTeam,
        new IConfiguration[] { Duration, MakeCooldown })
    {
        ConfigurationHolder!.Illustration = ShootIcon;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
    }

    DefinedRole[] DefinedRole.AdditionalRoles => new DefinedRole[] { SpinningTop.MyRole };
    Virial.Media.Image? DefinedAssignable.IconImage => ShootIcon;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.LaunchTop(false);
    bool IAssignableDocument.HasWinCondition => true;
    public override Ability CreateAbility(Player player, int[] arguments) => new(player);

    private static readonly RemoteProcess<(Player maker, int revision, int request)> Arm =
        new("TanukiTopArmV1", (m, _) => m.maker.Role.GetAbility<Ability>()?.Round.Arm(
            m.revision, m.request, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    // The recognition host may be a different player. Only the maker samples the cursor.
    private static readonly RemoteProcess<(Player maker, int revision, int request)> AimNow =
        new("TanukiTopAimV1", (m, _) =>
        {
            if (m.maker.AmOwner && m.maker.Role.GetAbility<Ability>() is { } maker && maker.Round.Accepts(m.revision))
                maker.RecogniseSpeech(m.request);
        });
    private static readonly RemoteProcess<(Player maker, int revision, byte target, float angle, int phrase)> Request =
        new("TanukiTopRequestV2", (m, _) =>
        {
            if (AmongUsClient.Instance.AmHost)
                m.maker.Role.GetAbility<Ability>()?.Validate(m.revision, m.target, m.angle, m.phrase);
        });
    private static readonly RemoteProcess<(Player maker, int revision, byte target, float angle)> Action =
        new("TanukiTopActionV2", (m, _) => m.maker.Role.GetAbility<Ability>()?.Apply(m.revision, m.target, m.angle));
    private static readonly RemoteProcess<(Player maker, int revision, float x, float y)> Stop =
        new("TanukiTopStopV1", (m, _) => m.maker.Role.GetAbility<Ability>()?.Place(m.revision, m.x, m.y));

    public sealed class Ability : AbstractPlayerAbility, IPlayerAbility
    {
        internal readonly TopRound Round;
        private readonly TopGame game;
        private readonly ModAbilityButton? button;
        private TopAim? aim;
        private float angle;
        private int sentPhrase;
        private TopState? displayed;
        private int lastSeconds = -1;
        // Protocol 2 reserves requests above one billion for radio and authentication.
        private static int nextRequest = 700000000;
        private static readonly string[] Words = { "GOシュート", "ゴーシュート", "Go shoot" };
        private static long Utc => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        private bool Listening => Round.Listening(Utc) != 0;
        private double MakeWait => Round.MakeRemaining(TopGame.Now);
        internal bool SpeechEligible => Available && Round.State == TopState.Carried;
        internal object SpeechJob => new { playerId = MyPlayer.PlayerId, kind = "hero",
            request = Round.Listening(Utc), expires = Round.Expires, words = Words };
        private bool Alive => !MyPlayer.IsDead && !MyPlayer.IsDisconnected && !MyPlayer.WillDie;
        private bool Available => Alive && !Round.Meeting && TopGame.Playing && TopGame.OnGround(MyPlayer);
        private SpinningTop.Ability? Top => game.Tops.TryGetValue(Round.Top, out var top) ? top : null;

        public Ability(Player player) : base(player)
        {
            Round = new TopRound(player.PlayerId);
            Round.ResetMake(TopGame.Now, MakeCooldown);
            game = NebulaAPI.CurrentGame!.GetModule<TopGame>()!;
            if (!AmOwner) return;
            angle = player.VanillaPlayer.cosmetics.FlipX ? MathF.PI : 0;
            var tracker = ObjectTrackers.ForPlayer(this, Reach, player, CanTarget, new UnityEngine.Color(.24f, .84f, .79f));
            button = NebulaAPI.Modules.AbilityButton(this, player, VirtualKeyInput.FixedAbility, 0f,
                "tanukiTop.make", TopIcon, _ => Available && player.CanMove && !Listening && MakeWait == 0 &&
                    (Round.State == TopState.Carried || tracker.CurrentTarget != null), _ => Alive);
            button.CoolDownTimer = new HeroTransformTimer(() => MakeWait, () => MakeCooldown, () => MakeWait > 0);
            button.ShowUsesIcon(0, "0/1");
            button.OnClick = _ =>
            {
                if (!Available || !player.CanMove || Listening || MakeWait > 0) return;
                if (Round.State == TopState.Carried)
                {
                    if (HeroSpeechHost.ReadyFor(player.PlayerId))
                        Arm.Invoke((player, Round.Revision, ++nextRequest));
                    else Send(TopRound.None);
                }
                else if (tracker.CurrentTarget is { } target && CanTarget(target)) Send(target.PlayerId);
            };
        }

        internal void RecogniseSpeech(int request)
        {
            if (!SpeechEligible || !Round.Heard(request, Utc) || sentPhrase == request) return;
            sentPhrase = request;
            if (AmOwner) Send(TopRound.None, request);
            else if (AmongUsClient.Instance.AmHost) AimNow.Invoke((MyPlayer, Round.Revision, request));
        }

        private bool CanTarget(Player p) => TopGame.OnGround(p) && p.CanBeTarget && !p.IsInvisible &&
            (Round.CanPickUp(p.PlayerId) || (Round.CanMake(p.PlayerId, TopGame.Now) && p.Role.Role != SpinningTop.MyRole));

        private float ReadAim()
        {
            var cursor = Nebula.Player.PlayerModInfo.LocalMouseInfo;
            if (cursor.distance > .03f && float.IsFinite(cursor.angle)) angle = cursor.angle;
            return angle;
        }

        private void DrawAim(GameLateUpdateEvent ev)
        {
            if (!AmOwner) return;
            if (!Available || Round.State != TopState.Carried)
            {
                aim?.Hide();
                return;
            }
            aim ??= new TopAim();
            aim.Draw(MyPlayer.UnityTruePosition, ReadAim(), Listening);
        }

        void IGameOperator.OnReleased() => aim?.Dispose();

        private void Send(byte target, int phrase = 0) =>
            Request.Invoke((MyPlayer, Round.Revision, target, target == TopRound.None ? ReadAim() : 0f, phrase));

        internal void Validate(int revision, byte target, float angle, int phrase)
        {
            if (!Available || !Round.Accepts(revision) || !float.IsFinite(angle)) return;
            if (Round.State == TopState.Carried)
            {
                if (target != TopRound.None || !Round.CanFire(revision, phrase, Utc) ||
                    Top is not { } top || !TopGame.OnGround(top.MyPlayer)) return;
            }
            else
            {
                if (target == TopRound.None || phrase != 0) return;
                var p = NebulaAPI.CurrentGame!.GetPlayer(target);
                if (p == null || !CanTarget(p) || MyPlayer.TruePosition.Distance(p.TruePosition) > Reach + .25f ||
                    PhysicsHelpers.AnythingBetween(MyPlayer.UnityTruePosition, p.UnityTruePosition, Constants.ShipAndObjectsMask, false)) return;
                if (Round.CanMake(target, TopGame.Now))
                {
                    // SetRole is itself an ordered RPC. The top attaches when its role activates.
                    p.SetRole(SpinningTop.MyRole, TopRound.Pack(MyPlayer.PlayerId, p.Role.Role.Id, p.Role.RoleArguments));
                    return;
                }
            }
            Action.Invoke((MyPlayer, revision, target, angle));
        }

        internal void Apply(int revision, byte target, float angle)
        {
            if (Top is not { } top || !Alive) return;
            if (target == TopRound.None)
            {
                if (Round.Launch(revision, TopGame.Now, Duration, angle)) top.Snap(MyPlayer.Position);
            }
            else if (Round.PickUp(revision, target)) top.Snap(MyPlayer.Position);
        }

        internal void Place(int revision, float x, float y)
        {
            if (Round.Stop(revision, x, y) && !Round.Meeting && TopGame.Playing)
                Top?.Snap(new UnityEngine.Vector2(x, y));
        }

        private void UpdateButton()
        {
            bool listening = Listening;
            int seconds = listening ? (int)Math.Ceiling((Round.Expires - Utc) / 1000d) :
                (int)Math.Ceiling(Round.Remaining(TopGame.Now));
            if (displayed == Round.State && lastSeconds == seconds) return;
            if (displayed != Round.State || Round.State == TopState.Carried)
            {
                button!.SetImage(Round.State is TopState.Carried or TopState.Spinning ? ShootIcon : TopIcon);
                button.SetLabel("tanukiTop." + (Round.State switch
                {
                    TopState.Carried => listening ? "say" : "shoot",
                    TopState.Spinning => "spin",
                    TopState.Stopped => "pickup",
                    _ => "make"
                }));
            }
            button!.UpdateUsesIcon(listening || Round.State == TopState.Spinning ? seconds + "s" :
                Round.State == TopState.Empty ? "0/1" : "1/1");
            lastSeconds = seconds;
            displayed = Round.State;
        }

        private void Update(GameUpdateEvent ev)
        {
            if (!Alive || Round.ReturnAfterSpin || Round.Meeting || !TopGame.Playing) return;
            if (AmOwner) UpdateButton();
            if (!AmongUsClient.Instance.AmHost) return;
            game.CheckVictory(Round);
            if (Round.State != TopState.Spinning || Top is not { } top) return;
            var p = top.MyPlayer;
            if (Round.Remaining(TopGame.Now) <= 0)
                Stop.Invoke((MyPlayer, Round.Revision, p.Position.x, p.Position.y));
            else if (TopGame.OnGround(p)) game.CheckContacts(p, Round);
        }

        private void BeforeMeeting(MeetingPreStartEvent ev) => Pause();
        private void OnMeeting(MeetingStartEvent ev) => Pause();
        private void Pause()
        {
            if (Round.Meeting) return;
            aim?.Hide();
            var top = Top;
            var pos = top?.MyPlayer.Position ?? MyPlayer.Position;
            if (Round.State == TopState.Spinning && !Round.ReturnAfterSpin && AmongUsClient.Instance.AmHost)
                Stop.Invoke((MyPlayer, Round.Revision, pos.x, pos.y));
            Round.Pause(pos.x, pos.y);
            top?.Hide();
        }

        private void OnResume(TaskPhaseStartEvent ev)
        {
            Round.ResetMake(TopGame.Now, MakeCooldown);
            if (!Round.Meeting) return;
            Round.Resume();
            if (Alive && Top is { } top)
                top.Snap(Round.State == TopState.Stopped ? new UnityEngine.Vector2(Round.X, Round.Y) : MyPlayer.Position);
        }

        private void Remaining(KillerTeamCallback ev)
        {
            if (Alive && ev.ExcludedTeam != MyTeam) ev.MarkRemaining();
        }

        private void SameSide(PlayerIsSameSideCallback ev)
        {
            if ((ev.Player1 == MyPlayer && Round.Owns(ev.Player2.PlayerId)) ||
                (ev.Player2 == MyPlayer && Round.Owns(ev.Player1.PlayerId))) ev.MarkAsSameSide();
        }

        private void MarkPartner(PlayerDecorateNameEvent ev)
        {
            if ((AmOwner && Round.Owns(ev.Player.PlayerId)) ||
                (ev.Player == MyPlayer && Round.Owns(NebulaAPI.CurrentGame!.LocalPlayer.PlayerId)))
                ev.Color = MyTeam.Color;
        }
    }
}
