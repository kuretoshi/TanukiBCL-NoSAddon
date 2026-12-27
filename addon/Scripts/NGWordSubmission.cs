using System;
using System.Linq;
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using Nebula.Behavior;
using Nebula.Modules;
using Nebula.Modules.GUIWidget;
using Nebula.Utilities;
using UnityEngine;
using Virial;
using Virial.Media;
using Virial.Configuration;
using Virial.Text;

namespace TanukiBCL.Roles;

public static class NGWordSubmission
{
    private static object? game;
    private static string session = "";
    private static NGWordSubmissionRound? round;
    private static bool finished, started, preview, previewConfirmed, startGate, showingWaiting;
    private static int host;
    private static MetaScreen? window;
    private static string draft = "", reading = "", alternative = "", error = "";
    private static long retryAt, nextBegin;
    private static long Now => Environment.TickCount64;
    public static bool Waiting => started && !finished && ReferenceEquals(game, NebulaAPI.CurrentGame) &&
        AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started;
    // Cover the whole round, including confirmed players waiting for others.
    public static bool VoiceModifiersPaused => Waiting ||
        (startGate && ReferenceEquals(game, NebulaAPI.CurrentGame)) || (preview && window != null);
    private static string T(string key) => NebulaAPI.Language.Translate("tanuki.ngInput." + key);
    private static byte[] Roster() => NebulaAPI.CurrentGame!.GetAllPlayers()
        .Where(p => !p.IsDisconnected && !p.IsDead).Select(p => p.PlayerId).ToArray();
    private static void SyncGame()
    {
        if (ReferenceEquals(game, NebulaAPI.CurrentGame)) return;
        Close(); game = NebulaAPI.CurrentGame; session = ""; round = null;
        finished = started = startGate = false; draft = reading = alternative = error = ""; retryAt = nextBegin = 0;
        host = AmongUsClient.Instance == null ? -1 : AmongUsClient.Instance.HostId;
    }
    private static readonly RemoteProcess<(string session, byte[] players, int remaining)> BeginRpc = new("TanukiNGInputBeginV2", (data, _) =>
    {
        SyncGame();
        if (game == null || finished) return;
        if (session == data.session)
        {
            if (!AmongUsClient.Instance.AmHost) round?.SyncRemaining(Now, data.remaining);
            return;
        }
        session = data.session; round = new(data.players); started = true;
        if (NGWordMode.IsSelected && AmongUsClient.Instance.AmHost)
        {
            var dummies = NebulaAPI.CurrentGame!.GetAllPlayers()
                .Where(SoloTestLobby.IsDummy).Select(p => p.PlayerId).ToArray();
            if (dummies.Length > 0)
                round.FillDummies(dummies, NGWordSettings.LoadForTimeout(), System.Random.Shared);
        }
        round.SyncRemaining(Now, data.remaining);
    });
    private static readonly RemoteProcess<(string session, byte player, string value)> SubmitRpc = new("TanukiNGInputSubmitV1", (data, _) =>
    {
        SyncGame();
        if (!Waiting || data.session != session || round == null) return;
        if (AmongUsClient.Instance.AmHost && round.HasTimedOut(Now)) return;
        round.Submit(data.player, data.value);
    });
    private static readonly RemoteProcess<(string session, bool cancelled)> EndRpc = new("TanukiNGInputEndV1", (data, _) =>
    {
        if (data.session != session) return;
        finished = true; Close();

    });
    public static void Install()
    {
        new Harmony("tanuki.bcl.roles.ngInput").Patch(AccessTools.PropertyGetter(typeof(PlayerControl), nameof(PlayerControl.CanMove)),
            postfix: new HarmonyMethod(typeof(NGWordSubmission), nameof(CanMove)));
        new Harmony("tanuki.bcl.roles.ngInput.start").Patch(AccessTools.Method(typeof(IntroCutscene), nameof(IntroCutscene.CoBegin)),
            postfix: new HarmonyMethod(typeof(NGWordSubmission), nameof(AfterIntro)));
    }
    // Keep CoShowIntro suspended after the role reveal, before spawn/fade/start.
    private static void AfterIntro(ref Il2CppSystem.Collections.IEnumerator __result)
    {
        var original = __result;
        __result = WaitAfterIntro(original).WrapToIl2Cpp();
    }
    private static IEnumerator WaitAfterIntro(Il2CppSystem.Collections.IEnumerator original)
    {
        yield return original;
        if (!NGWord.UsesPlayerInput) yield break;
        SyncGame();
        var current = game;
        startGate = true;
        try
        {
            while (ReferenceEquals(current, NebulaAPI.CurrentGame) && !finished &&
                AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started)
            {
                Tick();
                yield return null;
            }
        }
        finally
        {
            if (ReferenceEquals(current, game)) { startGate = false; Close(); }
        }
    }
    private static void CanMove(PlayerControl __instance, ref bool __result)
    {
        if (Waiting && __instance == PlayerControl.LocalPlayer) __result = false;
    }
    public static IConfiguration PreviewOption() => NebulaAPI.Configurations.Configuration(() => null,
        () => NebulaAPI.GUI.LocalizedButton(GUIAlignment.Center, Attr(), "tanuki.ngInput.preview", _ => ShowPreview()), () => true);
    public static void ShowPreview()
    {
        if (Waiting || startGate) return;
        preview = true; previewConfirmed = false; draft = reading = alternative = error = "";
        Close(); Open();
    }
    public static void Tick()
    {
        if (preview && window != null) return;
        preview = false;
        SyncGame();
        if (game == null || AmongUsClient.Instance == null || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started) { Close(); return; }
        if (!NGWord.UsesPlayerInput || !startGate) return;
        if (!started && AmongUsClient.Instance.AmHost)
            BeginRpc.Invoke((Guid.NewGuid().ToString("N"), Roster(), NGWord.InputTimeSeconds == 0 ? -1 : NGWord.InputTimeSeconds * 1000));
        if (!Waiting || round == null) return;
        long now = Now;
        if (AmongUsClient.Instance.AmHost && now >= nextBegin)
        {
            nextBegin = now + 1500;
            BeginRpc.Invoke((session, Roster(), round.RemainingMilliseconds(now)));
        }
        // Host changes cancel this collection rather than leaving everybody frozen.
        if (host != AmongUsClient.Instance.HostId) { finished = true; Close(); return; }
        round.Retain(Roster());
        if (AmongUsClient.Instance.AmHost && round.Count < 2)
        { EndRpc.Invoke((session, true)); return; }
        if (AmongUsClient.Instance.AmHost && round.HasTimedOut(now) && round.Confirmed < round.Count)
            round.CompleteMissing(NGWordSettings.LoadForTimeout(), System.Random.Shared);
        if (AmongUsClient.Instance.AmHost && round.Confirmed == round.Count)
        {
            var allocation = round.Allocate(System.Random.Shared, NGWord.AssignmentCount)!;
            foreach (var player in NebulaAPI.CurrentGame!.GetAllPlayers())
                if (allocation.TryGetValue(player.PlayerId, out var entry))
                    player.AddModifier(NGWord.MyRole, entry.Encode(System.Random.Shared.Next(1, int.MaxValue)));
            EndRpc.Invoke((session, false)); return;
        }
        if (PlayerControl.LocalPlayer == null) return;
        // Every player receives submissions, so progress and confirmation are shared.
        if (round.HasSubmitted(PlayerControl.LocalPlayer.PlayerId)) error = "";
        if (window == null) Open();
        bool confirmed = round.HasSubmitted(PlayerControl.LocalPlayer.PlayerId);
        if (window != null && confirmed != showingWaiting) Render(confirmed);
    }
    private static TextAttribute Attr(float height = .4f) => new(NebulaAPI.GUI.GetAttribute(AttributeAsset.OptionsTitleHalf))
    { Font = NebulaAPI.GUI.GetFont(FontAsset.Gothic), Size = new(6f, height), Wrapping = true,
      IsFlexible = false, Alignment = Virial.Text.TextAlignment.Center, FontSize = new(1.5f, 1.3f, 1.5f) };
    private static string TimerText()
    {
        int remaining = preview ? (NGWord.InputTimeSeconds == 0 ? -1 : NGWord.InputTimeSeconds * 1000) : round?.RemainingMilliseconds(Now) ?? -1;
        return remaining < 0 ? T("noTimeLimit") : string.Format(T("remaining"), (remaining + 999) / 1000);
    }
    private static void Open()
    {
        var parent = UnityHelper.FindCamera(LayerMask.NameToLayer("UI"))?.transform;
        if (parent == null) return;
        window = MetaScreen.GenerateWindow(new Vector2(6.8f, 4.9f), parent, Vector3.zero, true, false, withCloseButton: false);
        // MetaScreen normally dims the scene; the pre-game entry screen is opaque.
        var black = window.transform.parent.Find("BlackScreen")?.GetComponent<SpriteRenderer>();
        if (black != null) black.color = UnityEngine.Color.black;
        Render(preview && previewConfirmed);
    }
    private static void Render(bool confirmed)
    {
        if (window == null) return;
        showingWaiting = confirmed;
        if (confirmed)
        {
            var waiting = NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center,
                NebulaAPI.GUI.RawText(GUIAlignment.Center, Attr(.8f), T("waiting")),
                NebulaAPI.GUI.RealtimeText(GUIAlignment.Center, Attr(.65f), () =>
                    T("progress") + (preview ? "1/2" : (round?.Confirmed ?? 0) + "/" + (round?.Count ?? 0)) + "\n" + TimerText(), 20));
            window.SetWidget(preview ? NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center, waiting,
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attr(), T("previewEnd"), _ => { preview = false; Close(); })) : waiting,
                new Virial.Compat.Vector2(.5f, .5f), out _);
            return;
        }
        var label = new TextAttribute(Attr()) { Size = new(1.9f, .4f), FontSize = new(1.3f) };
        GUIWidget Input(string key, string current, Action<string> change) => NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
            NebulaAPI.GUI.RawText(GUIAlignment.Center, label, T(key)),
            NebulaAPI.GUI.HorizontalMargin(.15f),
            new GUITextField(GUIAlignment.Center, new(3.85f, .4f))
            { DefaultText = current, MaxLines = 1, FontSize = 1.7f, IsSharpField = false, WithMaskMaterial = false,
              LostFocusAction = value => change(value) });
        window.SetWidget(NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center,
            NebulaAPI.GUI.VerticalMargin(.15f),
            NebulaAPI.GUI.RawText(GUIAlignment.Center, Attr(.3f), T("title")),
            NebulaAPI.GUI.RealtimeText(GUIAlignment.Center, Attr(.28f), TimerText, 10),
            NebulaAPI.GUI.RawText(GUIAlignment.Center, Attr(.55f), T("hint")),
            NebulaAPI.GUI.VerticalMargin(.06f),
            Input("display", draft, value => draft = value),
            Input("reading", reading, value => reading = value),
            Input("alternative", alternative, value => alternative = value),
            NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attr(.32f), T("confirm"), _ => Confirm(), margin: .12f),
            NebulaAPI.GUI.RealtimeText(GUIAlignment.Center, Attr(.26f), () =>
                preview ? "" : T("progress") + (round?.Confirmed ?? 0) + "/" + (round?.Count ?? 0), 20),
            // Reserve this space even while error is empty. Realtime text does not relayout its holder.
            NebulaAPI.GUI.RealtimeText(GUIAlignment.Center, Attr(.52f), () =>
                preview && error.Length == 0 ? T("previewHint") : error, 20),
            NebulaAPI.GUI.VerticalMargin(.15f)),
            new Virial.Compat.Vector2(.5f, .5f), out _);
    }
    private static void Confirm()
    {
        TextField.LoseAllFocus();
        if (!NGWordSubmissionRound.TryCompose(draft, reading, alternative, out string value)) { error = T("invalid"); return; }
        if (preview)
        {
            previewConfirmed = true; Render(true); return;
        }
        if (!Waiting || round == null || PlayerControl.LocalPlayer == null || round.HasSubmitted(PlayerControl.LocalPlayer.PlayerId)) return;
        long now = Now;
        if (round.HasTimedOut(now)) { error = T("timeUp"); return; }
        if (now < retryAt) return;
        retryAt = now + 1000;
        SubmitRpc.Invoke((session, PlayerControl.LocalPlayer.PlayerId, value));
    }
    private static void Close() { if (window != null) window.CloseScreen(); window = null; }
}
