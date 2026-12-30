using System.Collections.Generic;
using System.Linq;
using Nebula.Modules;
using Virial;
using Virial.Game;
using Virial.Text;
using Vector2 = UnityEngine.Vector2;
using Time = UnityEngine.Time;

namespace TanukiBCL.Roles;

internal sealed class HeroStorm
{
    private RemoteProcess<(Vector2, Player, float)>? meteor;
    private readonly List<(double at, Vector2 point)> dummyImpacts = new();
    private int lastWave;
    internal bool Active => lastWave > 0;

    internal void Launch(Game game, int wave, Vector2 center, float angle)
    {
        if (wave <= lastWave) return;
        // Use the original perk's registered effect. NoS checks the local
        // player's collision, and normally shows its circles only to the caster.
        // Each client is its own caster so both teams see identical warnings
        // and nobody receives credit for another player's environmental death.
        meteor ??= RemoteProcessBase.AllNebulaProcess.Values
            .OfType<RemoteProcess<(Vector2, Player, float)>>().FirstOrDefault(rpc => rpc.Name == "Meteor");
        if (meteor == null)
        {
            NebulaAPI.Logging.NebulaLogger("TanukiHero").Error("NoS Meteor effect is unavailable.");
            return;
        }
        lastWave = wave;
        meteor.LocalInvoke((center, game.LocalPlayer, angle));

        // Solo dummies have no local client. Only the host mirrors the native
        // impact pattern for them, including the two 50 ms descent frames.
        if (!AmongUsClient.Instance.AmHost || !game.GetAllPlayers().Any(SoloTestLobby.IsDummy)) return;
        double start = Time.timeAsDouble;
        foreach (var hit in HeroModeRules.DummyImpacts(angle))
            dummyImpacts.Add((start + hit.delay, center + new Vector2(hit.x, hit.y)));
    }

    internal void UpdateDummies(Game game)
    {
        if (dummyImpacts.Count == 0) return;
        double now = Time.timeAsDouble;
        for (int i = dummyImpacts.Count - 1; i >= 0; --i)
        {
            var hit = dummyImpacts[i];
            if (now < hit.at) continue;
            dummyImpacts.RemoveAt(i);
            foreach (var player in game.GetAllPlayers())
            {
                if (player.IsDead || player.IsDisconnected || !SoloTestLobby.IsDummy(player) ||
                    !HeroMode.KindOf(player).HasValue || Vector2.Distance(player.UnityTruePosition, hit.point) >= 3f) continue;
                player.MurderPlayer(player, PlayerStates.Meteor, EventDetails.Meteor,
                    KillParameter.WithAssigningGhostRole | KillParameter.WithDeadBody, KillCondition.TargetAlive | KillCondition.InTaskPhase);
            }
        }
    }

    internal void Close()
    {
        lastWave = 0;
        dummyImpacts.Clear();
    }
}
