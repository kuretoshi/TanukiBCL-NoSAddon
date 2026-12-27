using System.Collections.Generic;
using HarmonyLib;
using Nebula.Configuration;
using Nebula.Extensions;
using Nebula.Utilities;
using Virial;
using Virial.Attributes;
using Virial.Configuration;
using Virial.DI;
using Virial.Events.Game.Meeting;
using Virial.Events.Lobby;
using Virial.Game;
using Virial.Runtime;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostLoadAddons)]
public sealed class SoloTestLobby : AbstractModule<Game>, IGameOperator
{
    private static readonly Dictionary<GameModeDefinition, IntegerConfiguration> counts = new();

    public static void Preprocess(NebulaPreprocessor preprocessor) =>
        preprocessor.DIManager.RegisterModule<Game>(() => new SoloTestLobby());

    protected override void OnInjected(Game game) => this.Register(game);

    internal static bool IsDummy(Player player) =>
        player.VanillaPlayer != null && player.VanillaPlayer.isDummy;

    internal static IntegerConfiguration Option(GameModeDefinition mode, string key)
    {
        // NoS reads the registered minimum before enabling the lobby start button.
        // Both definitions share one implementation. Leave every other mode alone.
        if (counts.Count == 0)
            new Harmony("tanuki.bcl.roles.soloTest").Patch(
                AccessTools.PropertyGetter(mode.GetType(), "MinPlayers"),
                postfix: new HarmonyMethod(typeof(SoloTestLobby), nameof(Minimum)));
        var option = NebulaAPI.Configurations.Configuration(key, (0, 23), 0);
        counts.Add(mode, option);
        return option;
    }

    private static void Minimum(GameModeDefinition __instance, ref int __result)
    {
        if (counts.TryGetValue(__instance, out var count) && (int)count > 0) __result = 1;
    }

    [OnlyHost]
    private void Countdown(LobbyCountdownStartHostEvent ev)
    {
        if (!AmongUsClient.Instance.AmHost ||
            !counts.TryGetValue(GeneralConfigurations.CurrentGameMode, out var option)) return;
        // Spawn at the same stage as solo free play, before role allocation.
        // An interrupted countdown may already have populated this lobby.
        if (PlayerControl.AllPlayerControls.Count != 1 || PlayerControl.LocalPlayer == null ||
            PlayerControl.LocalPlayer.isDummy || GameData.Instance.PlayerCount != 1) return;
        int count = option;
        for (int i = 0; i < count; i++) AmongUsUtil.SpawnDummy();
    }

    private void Meeting(MeetingStartEvent ev)
    {
        if (!NGWordMode.IsSelected && !HeroMode.IsSelected) return;
        // Dummies have no voting client. Do not wait for them in untimed meetings.
        foreach (var player in MyContainer.GetAllPlayers())
            if (IsDummy(player)) MeetingHudExtension.RemoveCanVoteMask(1 << player.PlayerId);
    }
}
