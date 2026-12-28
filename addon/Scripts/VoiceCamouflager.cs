using System;
using System.Linq;
using Nebula.Modules;
using Virial;
using Virial.Assignable;
using Virial.Components;
using Virial.Compat;
using Virial.Configuration;
using Virial.Events.Game;
using Virial.Game;
using Virial.Media;
using Player = Virial.Game.Player;

namespace TanukiBCL.Roles;

public sealed class VoiceCamouflager : DefinedSingleAbilityRoleTemplate<VoiceCamouflager.Ability>, DefinedRole, IAnimatedRoleDocument
{
    private static readonly FloatConfiguration Cooldown = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceCamouflager.cooldown", (0f, 120f, 5f), 20f, FloatConfigurationDecorator.Second);
    private static readonly FloatConfiguration Seconds = NebulaAPI.Configurations.Configuration(
        "options.role.tanukiVoiceCamouflager.seconds", (1f, 120f, 1f), 15f, FloatConfigurationDecorator.Second);
    // Reuse NoS's camouflage button through its public resource API.
    private static readonly Image? Icon = NebulaAPI.NebulaAsset.GetResource("Buttons.CamoButton.png")?.AsImage(115f);
    public static readonly VoiceCamouflager MyRole = new();

    private VoiceCamouflager() : base("tanukiVoiceCamouflager", Virial.Color.ImpostorColor,
        RoleCategory.ImpostorRole, NebulaTeams.ImpostorTeam, new IConfiguration[] { Cooldown, Seconds })
    {
        ConfigurationHolder!.Illustration = Icon;
        ConfigurationHolder.AddTags(AddonRoleTag.Tag);
    }
    Virial.Media.Image? DefinedAssignable.IconImage => Icon;
    void IAnimatedRoleDocument.DrawGuide(RoleGuide guide) => guide.SwapVoices();
    public override Ability CreateAbility(Player player, int[] arguments) => new(player);
    AbilityAssignmentStatus DefinedRole.AssignmentStatus => AbilityAssignmentStatus.KillersSide;
    MultipleAssignmentType DefinedRole.MultipleAssignment => MultipleAssignmentType.Allowed;

    private static readonly RemoteProcess<(Player player, int sequence, int priority, byte[] cycle)> StateRpc =
        new("TanukiVoiceCamouflageV1", (m, _) =>
            m.player.Role.GetAbility<Ability>()?.Receive(m.sequence, m.priority, m.cycle));

    public sealed class Ability : AbstractPlayerAbility, IPlayerAbility
    {
        private static int nextSequence;
        private readonly VoiceCamouflageGame? game;
        private readonly ModAbilityButton? button;
        private bool releasing;
        private bool Living => !MyPlayer.IsDead && !MyPlayer.IsDisconnected;
        private bool Eligible => Living && game?.DuringTasks == true;

        public Ability(Player player) : base(player)
        {
            game = NebulaAPI.CurrentGame?.GetModule<VoiceCamouflageGame>();
            if (!AmOwner) return;
            button = NebulaAPI.Modules.EffectButton(this, player, VirtualKeyInput.FixedAbility,
                Cooldown, Seconds, "tanukiVoiceCamouflager.camouflage", Icon,
                _ => Eligible && HasParticipants(), _ => Living);
            button.OnClick = _ => Activate();
            button.OnEffectEnd = used => {
                if (!releasing) StateRpc.Invoke((MyPlayer, ++nextSequence, 0, Array.Empty<byte>()));
                used.StartCoolDown();
            };
            button.OnMeeting = used => used.InterruptEffect();
            button.StartCoolDown();
        }

        private bool HasParticipants() => NebulaAPI.CurrentGame!.GetAllPlayers()
            .Count(p => !p.IsDead && !p.IsDisconnected) >= 2;

        private void Activate()
        {
            if (!Eligible || !MyPlayer.CanMove || button?.IsInEffect == true) return;
            var cycle = VoiceCamouflageRound.CreateCycle(NebulaAPI.CurrentGame!.GetAllPlayers()
                .Where(p => !p.IsDead && !p.IsDisconnected).Select(p => p.PlayerId), Random.Shared);
            if (cycle.Length < 2) return;
            StateRpc.Invoke((MyPlayer, ++nextSequence, game!.Round.NextPriority, cycle));
        }

        internal void Receive(int sequence, int priority, byte[] cycle)
        {
            if (game == null || cycle == null) return;
            if (cycle.Length == 0) { game.Round.Stop(MyPlayer.PlayerId, sequence); return; }
            if (!Eligible || !game.Round.Start(MyPlayer.PlayerId, sequence, priority, cycle, VoiceCamouflageGame.Now, Seconds)) return;
            if (AmOwner) button?.StartEffect();
        }

        private void Update(GameUpdateEvent ev)
        {
            if (Eligible) return;
            game?.Round.Remove(MyPlayer.PlayerId);
            if (AmOwner) button?.InterruptEffect();
        }

        void IGameOperator.OnReleased()
        {
            releasing = true;
            game?.Round.Remove(MyPlayer.PlayerId);
            button?.InterruptEffect();
        }
    }
}
