using System;
using Virial;
using Virial.Attributes;
using Virial.DI;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Events.Player;
using Virial.Events.VoiceChat;
using Virial.Game;
using Virial.Runtime;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostRoles)]
public sealed class VoiceCamouflageGame : AbstractModule<Game>, IGameOperator
{
    public static void Preprocess(NebulaPreprocessor preprocessor) =>
        preprocessor.DIManager.RegisterModule<Game>(() => new VoiceCamouflageGame());

    public readonly VoiceCamouflageRound Round = new();
    private readonly Func<byte, bool> living;
    private bool ended;
    public static double Now => UnityEngine.Time.timeAsDouble;
    public bool DuringTasks => !ended && AmongUsClient.Instance != null &&
        AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started &&
        !HeroSpeechHost.IsPresent(MeetingHud.Instance) &&
        !HeroSpeechHost.IsPresent(ExileController.Instance) &&
        !HeroSpeechHost.IsPresent(IntroCutscene.Instance);

    public VoiceCamouflageGame() { living = Living; }
    protected override void OnInjected(Game container) => this.Register(container);
    private bool Living(byte id) => MyContainer.GetPlayer(id) is { IsDead: false, IsDisconnected: false };

    // Run after ordinary role endpoints. Never move a player's microphone or
    // recursively resolve another speaker event: cycles must remain one hop.
    [EventPriority(EventPriority.VeryLow)]
    private void OnSpeakerPosition(FixSpeakerPositionEvent ev)
    {
        if (!DuringTasks || !Round.TryOrigin(ev.Player.PlayerId, Now, living, out byte origin)) return;
        var target = MyContainer.GetPlayer(origin);
        if (target != null) ev.Position = target.TruePosition;
    }

    private void OnMeeting(MeetingPreStartEvent ev) => Round.Clear();
    private void OnMeetingStart(MeetingStartEvent ev) => Round.Clear();
    private void OnDeath(PlayerDieOrDisconnectEvent ev) => Round.Remove(ev.Player.PlayerId);
    private void OnGameEnd(GameEndEvent ev) { ended = true; Round.Clear(); }
    void IGameOperator.OnReleased() { ended = true; Round.Clear(); }
}
