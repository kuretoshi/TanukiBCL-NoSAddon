using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Nebula.Modules;
using Nebula.Modules.GUIWidget;
using Nebula.Roles;
using Nebula.Utilities;
using Virial;
using Virial.Game;

namespace TanukiBCL.Roles;

// Only NGWordMode owns this state. PerkDefinition.Instantiate uses the native
// PerkHolder and its actions without enrolling these perks in the plant pool.
internal sealed class NGWordPerks
{
    private static readonly WrapSpriteLoader[] Icons =
    {
        VoiceRoleIcons.NGShuffle, VoiceRoleIcons.NGHint, VoiceRoleIcons.NGMeeting, VoiceRoleIcons.NGDiscard,
        VoiceRoleIcons.NGAddTask, VoiceRoleIcons.NGReactor, VoiceRoleIcons.NGComms, VoiceRoleIcons.NGOxygen,
        VoiceRoleIcons.NGBurger, VoiceRoleIcons.NGRadio, VoiceRoleIcons.NGOkWord
    };
    private static readonly PerkDefinition[] Definitions =
    {
        new("tanukiNGShuffle", null, Icons[0], new UnityEngine.Color32(100, 210, 248, 255), null),
        new("tanukiNGHint", null, Icons[1], new UnityEngine.Color32(255, 211, 82, 255), null),
        new("tanukiNGMeeting", null, Icons[2], new UnityEngine.Color32(255, 102, 93, 255), null),
        new("tanukiNGDiscard", null, Icons[3], new UnityEngine.Color32(200, 106, 255, 255), null),
        new("tanukiNGAddTask", null, Icons[4], new UnityEngine.Color32(89, 244, 140, 255), null),
        new("tanukiNGReactor", null, Icons[5], new UnityEngine.Color32(255, 106, 53, 255), null),
        new("tanukiNGComms", null, Icons[6], new UnityEngine.Color32(255, 96, 186, 255), null),
        new("tanukiNGOxygen", null, Icons[7], new UnityEngine.Color32(44, 225, 213, 255), null),
        new("tanukiNGBurger", null, Icons[8], new UnityEngine.Color32(255, 177, 39, 255), null),
        new("tanukiNGRadio", null, Icons[9], new UnityEngine.Color32(94, 150, 255, 255), null),
        new("tanukiNGOkWord", null, Icons[10], new UnityEngine.Color32(71, 236, 132, 255), null)
    };

    private readonly NGPerkSlots slots = new();
    private SimpleLifespan? lifetime;
    private PerkInstance? icon;
    private NGPerkCount? counter;
    private NGWordMeetingButton? meetingButton;
    private float hintUntil;
    private NGReward? displayed;
    private bool? enabled;
    internal string HeldText { get; private set; } = "";

    private static readonly RemoteProcess<(Player player, byte kind, int task)> GrantRpc =
        new("TanukiNGPerkGrantV1", (data, _) =>
            NGWordMode.Current?.Perks.Receive(data.player, (NGReward)data.kind, data.task));
    private static readonly RemoteProcess<(Player player, byte kind, int task)> RequestRpc =
        new("TanukiNGPerkRequestV1", (data, _) =>
        {
            if (AmongUsClient.Instance.AmHost)
                NGWordMode.Current?.Perks.TryUse(data.player, (NGReward)data.kind, data.task);
        });
    private static readonly RemoteProcess<(Player player, byte kind, int task, byte[] order)> UsedRpc =
        new("TanukiNGPerkUsedV1", (data, _) =>
            NGWordMode.Current?.Perks.Apply(data.player, (NGReward)data.kind, data.task, data.order));

    private static readonly RemoteProcess<(byte owner, int task)> RepairedRpc =
        new("TanukiNGPerkSabotageEndV1", (data, _) =>
            NGWordMode.Current?.Sabotage.Release(data.owner, data.task));

    internal static void EndSabotage(byte owner, int task) => RepairedRpc.Invoke((owner, task));

    // Resolve the same RPCs on every client during preprocessing.
    static NGWordPerks() { }
    internal static void Initialize()
    {
        var dictionary = AccessTools.Method(typeof(HelpScreen), "ShowAssignableScreen");
        if (dictionary != null)
            new Harmony("tanuki.bcl.roles.ngPerkDictionary").Patch(dictionary,
                postfix: new HarmonyMethod(typeof(NGWordPerks), nameof(AppendPerksToDictionary)));
    }

    // Reuse the native perk tooltips without registering any spawnable perks.
    private static void AppendPerksToDictionary(IMetaWidgetOld __result)
    {
        if (__result is not MetaWidgetOld.ScrollView { Inner: MetaWidgetOld inner }) return;
        var gui = NebulaAPI.GUI;
        var section = new MetaWidgetOld();
        section.Append(new MetaWidgetOld.VerticalMargin(0.2f));
        section.Append(new MetaWidgetOld.WrappedWidget(gui.LocalizedText(Virial.Media.GUIAlignment.Left,
            gui.GetAttribute(Virial.Text.AttributeAsset.DocumentTitle), "tanuki.ngMode.perksTitle")));
        section.Append(new MetaWidgetOld.VerticalMargin(0.1f));
        section.Append(Definitions, perk => new MetaWidgetOld.WrappedWidget(
            perk.GetPerkImageWidget(true, overlay: () => perk.GetPerkWidget())), 6, -1, 0, 0.7f);
        section.Append(new MetaWidgetOld.VerticalMargin(0.2f));
        section.Append(new MetaWidgetOld.WrappedWidget(gui.LocalizedText(Virial.Media.GUIAlignment.Left,
            gui.GetAttribute(Virial.Text.AttributeAsset.DocumentTitle), "tanuki.heroMode.perksTitle")));
        section.Append(new MetaWidgetOld.VerticalMargin(0.1f));
        section.Append(HeroPerks.Definitions, perk => new MetaWidgetOld.WrappedWidget(
            perk.GetPerkImageWidget(true, overlay: () => perk.GetPerkWidget())), 7, -1, 0, 0.7f);

        // Match the translated heading by key, independent of language and column count.
        // Older versions of NoS have no help columns, so the perks go at the end.
        if (AccessTools.Field(typeof(MetaWidgetOld), "contents")?.GetValue(inner) is List<IMetaWidgetOld> rows)
        {
            var text = AccessTools.Field(typeof(NoSGUIText), "Text");
            int column = rows.FindIndex(row =>
                row is MetaWidgetOld.WrappedWidget { Widget: NoSGUIText title } &&
                text?.GetValue(title) is Virial.Text.TextComponent label &&
                label.TextForCompare == "help.column.category");
            if (column >= 0)
            {
                // Keep the column heading's leading margin with its own section.
                if (column > 0 && rows[column - 1] is MetaWidgetOld.VerticalMargin) column--;
                rows.Insert(column, section);
                return;
            }
        }
        inner.Append(section);
    }

    internal static void Grant(Player player, NGReward kind, int task) => GrantRpc.Invoke((player, (byte)kind, task));

    internal static string Text(string key) => NebulaAPI.Language.Translate("tanuki.ngMode." + key);
    internal static UnityEngine.Sprite SpriteFor(NGReward kind) => Icons[(int)kind].GetSprite();

    private static void PlayUseSound(Player player)
    {
        if (player.AmOwner && Constants.ShouldPlaySfx()) Nebula.VanillaAsset.PlaySelectSE();
    }

    private void Receive(Player player, NGReward kind, int task)
    {
        if (player.IsDead || player.IsDisconnected || !player.TryGetModifier<NGWord.Instance>(out var word) ||
            !slots.Grant(player.PlayerId, kind, task)) return;
        if (kind == NGReward.Hint && word.Assignment.RevealHint(task)) PlayUseSound(player);
        if (!player.AmOwner) return;
        if (displayed != kind || kind == NGReward.Hint) Close();
        if (icon == null)
        {
            lifetime = new SimpleLifespan();
            displayed = kind;
            var lease = lifetime;
            icon = Definitions[(int)kind].Instantiate(lease);
            if (kind != NGReward.Hint && icon != null)
            {
                counter = new NGPerkCount(icon.Button.transform);
                icon.SetAction(() =>
                {
                    if (!lease.IsDeadObject && NGWordMode.Current?.InMeeting == false && player.CanMove) Request(player, kind);
                });
            }
        }
        icon?.PlayFlashOnce();
        if (kind == NGReward.Hint)
        {
            hintUntil = UnityEngine.Time.unscaledTime + 2f;
            NGWordMode.Current?.Notify(Text("hintRevealed"));
            return;
        }
        UpdateCount(player, kind);
        NGWordMode.Current?.Notify(string.Format(Text("earned"), Definitions[(int)kind].DisplayName, slots.Count(player.PlayerId)));
    }

    private void UpdateCount(Player player, NGReward kind)
    {
        int remaining = slots.Count(player.PlayerId);
        counter?.Update(remaining);
        HeldText = string.Format(Text("held"), Definitions[(int)kind].DisplayName, remaining);
    }

    private bool Available(Player player, NGReward kind) =>
        !player.IsDead && !player.IsDisconnected && NGWordMode.Current?.CanUse(kind) == true &&
        slots.Next(player.PlayerId, kind) > 0 &&
        player.TryGetModifier<NGWord.Instance>(out var word) && word.Assignment.Entry != null &&
        (kind != NGReward.OkWord || word.Assignment.OkSecondsLeft(UnityEngine.Time.unscaledTimeAsDouble) == 0);

    private void Request(Player player, NGReward kind)
    {
        if (Available(player, kind)) RequestRpc.Invoke((player, (byte)kind, slots.Next(player.PlayerId, kind)));
    }

    internal void Update(Player player)
    {
        if (displayed is not NGReward kind) return;
        if (player.IsDead || player.IsDisconnected || (kind == NGReward.Hint && UnityEngine.Time.unscaledTime >= hintUntil))
        {
            Close();
            return;
        }
        if (kind == NGReward.Hint) return;
        var mode = NGWordMode.Current;
        bool meeting = mode?.InMeeting == true;
        bool active = Available(player, kind) && (meeting || player.CanMove);
        if (enabled != active)
        {
            enabled = active;
            icon?.SetDisplayColor(active ? UnityEngine.Color.white : UnityEngine.Color.gray);
        }
        // MeetingHud covers the ordinary perk bar. The shortcut uses the same
        // host request and task number, so the two views never own separate uses.
        if (!meeting || !mode!.InUsablePhase(kind)) { CloseMeeting(); return; }
        if (meetingButton == null)
        {
            var lease = lifetime;
            meetingButton = new NGWordMeetingButton(MeetingHud.Instance.transform, Icons[(int)kind].GetSprite(),
                Definitions[(int)kind].DisplayName, () =>
                {
                    if (lease?.IsDeadObject == false && NGWordMode.Current?.InMeeting == true) Request(player, kind);
                });
        }
        meetingButton.Update(active, slots.Count(player.PlayerId));
    }

    internal void CloseMeeting() { meetingButton?.Dispose(); meetingButton = null; }
    internal void Close()
    {
        CloseMeeting();
        lifetime?.Release();
        lifetime = null;
        icon = null;
        counter = null;
        displayed = null;
        enabled = null;
        HeldText = "";
    }

    private void TryUse(Player player, NGReward kind, int task)
    {
        if (!Available(player, kind) || task != slots.Next(player.PlayerId, kind)) return;
        if (kind == NGReward.Meeting)
        {
            NGWordMode.Current!.RequestMeeting(player, task);
            return;
        }
        var mode = NGWordMode.Current!;
        byte[] order = Array.Empty<byte>();
        if (kind is NGReward.AddTask or NGReward.Burger or NGReward.Radio)
        {
            if (mode.PickTarget(player, kind) is not byte id) return;
            order = new[] { id };
        }
        if (NGWordModeRules.IsSabotage(kind))
        {
            bool queued = mode.InMeeting;
            if (!mode.Sabotage.Prepare(player.PlayerId, kind, task, queued)) return;
            if (queued) order = new byte[] { 1 };
        }
        if (kind == NGReward.Shuffle)
        {
            order = NebulaAPI.CurrentGame!.GetAllPlayers()
                .Where(p => !p.IsDead && !p.IsDisconnected && p.TryGetModifier<NGWord.Instance>(out var w) && w.Assignment.Entry != null)
                .Select(p => p.PlayerId).ToArray();
            if (order.Length < 2) return;
            NGWordModeRules.Shuffle(order, Random.Shared);
        }
        UsedRpc.Invoke((player, (byte)kind, task, order));
    }

    internal void AcceptMeeting(Player player, int task)
    {
        if (slots.Next(player.PlayerId, NGReward.Meeting) == task)
            UsedRpc.Invoke((player, (byte)NGReward.Meeting, task, Array.Empty<byte>()));
    }

    private void Apply(Player player, NGReward kind, int task, byte[] order)
    {
        var game = NebulaAPI.CurrentGame;
        if (game?.GameMode is not NGWordMode mode || !slots.Spend(player.PlayerId, kind, task)) return;
        // The host has accepted this use, including a sabotage queued during a meeting.
        PlayUseSound(player);
        if (kind == NGReward.Discard)
        {
            if (displayed != NGReward.Hint) Close();
            mode.Notify(Text("discarded"));
            return;
        }
        if (NGWordModeRules.IsSabotage(kind))
            mode.Sabotage.Track(player.PlayerId, kind, task, order.Length != 0);
        if (kind == NGReward.OkWord && player.TryGetModifier<NGWord.Instance>(out var word))
            word.Assignment.StartOkWord(UnityEngine.Time.unscaledTimeAsDouble, NGWordMode.OkSeconds);
        if (kind is NGReward.AddTask or NGReward.Burger or NGReward.Radio && order.Length == 1 && game.GetPlayer(order[0]) is { } target)
            mode.ApplyTarget(target, kind);
        if (kind == NGReward.Shuffle && order.Length >= 2)
        {
            var holders = order.Select(id => game.GetPlayer(id)?.GetModifiers<NGWord.Instance>().FirstOrDefault()).ToArray();
            if (holders.All(h => h != null))
            {
                NGWordModeRules.Redistribute(holders.Select(h => h!.Assignment).ToArray());
                foreach (var holder in holders) holder!.RefreshAuthor();
                if (displayed == NGReward.Hint) Close();
                mode.Notify(Text("shuffled"));
            }
        }
        if (!player.AmOwner) return;
        if (slots.Count(player.PlayerId) == 0) Close();
        else UpdateCount(player, kind);
        if (kind == NGReward.Meeting) mode.Notify("");
        if (kind == NGReward.OkWord) mode.Notify(Text("okStarted"));
    }
}
