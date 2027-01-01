using Nebula.Utilities;
using UnityEngine;
using Virial;
using Virial.Assignable;
using Virial.Events.Game;
using Virial.Events.Player;
using Virial.Game;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

public sealed class SpinningTop : DefinedSingleAbilityRoleTemplate<SpinningTop.Ability>, DefinedRole, IAnimatedRoleDocument
{
    public static readonly SpinningTop MyRole = new();
    private SpinningTop() : base("tanukiTop", TopMaker.MyTeam.Color, RoleCategory.NeutralRole,
        TopMaker.MyTeam, withAssignmentOption: false, withOptionHolder: false) { }

    bool ISpawnable.IsSpawnable => ((ISpawnable)TopMaker.MyRole).IsSpawnable;
    Virial.Media.Image? DefinedAssignable.IconImage => TopMaker.TopIcon;
    bool IAssignableDocument.HasWinCondition => true;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.LaunchTop(true);
    public override Ability CreateAbility(Player player, int[] arguments) => new(player, arguments);

    public sealed class Ability : AbstractPlayerAbility, IPlayerAbility
    {
        private readonly int[] original;
        private readonly TopGame game;
        private readonly TopMaker.Ability? maker;
        private TopRound? Round => maker?.Round;
        private TopVisual? visual;
        private bool detached;
        private bool Linked => !detached && maker != null && maker.Round.Owns(MyPlayer.PlayerId) &&
            !maker.MyPlayer.IsDead && !maker.MyPlayer.IsDisconnected &&
            maker.MyPlayer.Role.GetAbility<TopMaker.Ability>() == maker;
        internal bool Locked => Linked && Round!.Locked && TopGame.Playing && !MyPlayer.IsDead;

        int[] IPlayerAbility.AbilityArguments => original;
        bool IPlayerAbility.BlockUsingUtility => Linked && !Round!.Meeting;
        bool IPlayerAbility.HideKillButton => true;

        internal Ability(Player player, int[] arguments) : base(player)
        {
            original = arguments;
            game = NebulaAPI.CurrentGame!.GetModule<TopGame>()!;
            if (arguments.Length < 2) return;
            maker = NebulaAPI.CurrentGame.GetPlayer((byte)arguments[0])?.Role.GetAbility<TopMaker.Ability>();
            if (player.IsDead || player.IsDisconnected || maker == null || !maker.Round.Attach(player.PlayerId)) return;
            game.Tops[player.PlayerId] = this;
            if (AmOwner)
            {
                if (Minigame.Instance != null) Minigame.Instance.Close();
                if (AmongUsUtil.MapIsOpen) MapBehaviour.Instance.Close();
            }
            Snap(maker.MyPlayer.Position);
        }

        internal void Snap(Vector2 position)
        {
            var pc = MyPlayer.VanillaPlayer;
            pc.MyPhysics.body.velocity = Vector2.zero;
            if (TopGame.Controls(MyPlayer)) pc.NetTransform.RpcSnapTo(position);
            else pc.transform.position = new Vector3(position.x, position.y, pc.transform.position.z);
        }

        internal void Steer(PlayerPhysics physics)
        {
            if (!Linked || Round!.Meeting || !TopGame.Playing || !TopGame.OnGround(MyPlayer)) return;
            if (Round.Remaining(TopGame.Now) <= 0)
            {
                physics.body.velocity = Vector2.zero;
                return;
            }
            if (!MyPlayer.CanMove) return;
            var input = AmOwner && HudManager.Instance?.joystick != null ? HudManager.Instance.joystick.DeltaL : Vector2.zero;
            var direction = Round.Steer(TopGame.Now, input.x, input.y);
            physics.SetNormalizedVelocity(new Vector2(direction.X, direction.Y) * 1.55f);
        }

        private void Update(GameUpdateEvent ev)
        {
            if (detached) return;
            if (MyPlayer.IsDead || MyPlayer.IsDisconnected) { Detach(); return; }
            if (!Linked) { Restore(); return; }
            if (!TopGame.Playing || Round!.Meeting || !TopGame.OnGround(MyPlayer)) return;
            var pc = MyPlayer.VanillaPlayer;
            if (Round.State == TopState.Carried)
                pc.transform.position = maker!.MyPlayer.VanillaPlayer.transform.position;
            else if (Round.State == TopState.Stopped)
                pc.transform.position = new Vector3(Round.X, Round.Y, pc.transform.position.z);
        }

        private void Draw(GameLateUpdateEvent ev)
        {
            if (!Linked || Round!.Meeting || !TopGame.Playing || !TopGame.OnGround(MyPlayer))
            {
                Hide();
                return;
            }
            visual ??= new TopVisual(MyPlayer);
            visual.Draw(Round, maker!.MyPlayer);
        }

        private void OnDeath(PlayerDieOrDisconnectEvent ev)
        {
            if (ev.Player.PlayerId == MyPlayer.PlayerId) Detach();
            else if (ev.Player.PlayerId == maker?.MyPlayer.PlayerId) Restore();
        }

        private void Restore()
        {
            if (detached || MyPlayer.IsDead || MyPlayer.IsDisconnected || MyPlayer.WillDie) return;
            // A disconnected maker may also have been the host. Remain subscribed
            // until the new host restores the role or NoS releases this ability.
            Hide();
            if (!AmongUsClient.Instance.AmHost) return;
            Detach();
            if (original.Length >= 2 &&
                NebulaAPI.Assignables.GetRoleById(original[1]) is { } previous && MyPlayer.Role.Role == MyRole)
                MyPlayer.SetRole(previous, original[2..]);
        }

        internal void Hide()
        {
            visual?.Dispose();
            visual = null;
        }

        private void Detach()
        {
            if (detached) return;
            detached = true;
            Hide();
            if (game.Tops.TryGetValue(MyPlayer.PlayerId, out var top) && top == this)
            {
                game.Tops.Remove(MyPlayer.PlayerId);
                Round?.Detach(MyPlayer.PlayerId);
                if (TopGame.Controls(MyPlayer) && MyPlayer.VanillaPlayer != null)
                    MyPlayer.VanillaPlayer.MyPhysics.body.velocity = Vector2.zero;
            }
        }

        void IGameOperator.OnReleased() => Detach();
    }
}
