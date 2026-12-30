using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using AmongUs.GameOptions;
using HarmonyLib;
using UnityEngine;

namespace ZeroWard.Compat;

public sealed partial class ZeroWardPlugin
{
    private static class LobbySelection
    {
        private static readonly Type Picker = Runtime("MapPicker");
        private static readonly Type Library = Runtime("MapLibrary");
        private static readonly FieldInfo Buttons = AccessTools.Field(Picker, "_buttons");
        private static readonly FieldInfo OpenPicker = AccessTools.Field(Picker, "_picker");
        private static readonly MethodInfo HostSelect = AccessTools.Method(Selection, "HostSelect");
        private static readonly Action Sync = AccessTools.Method(Selection, "SyncOptions").CreateDelegate<Action>();
        private static readonly Action<string> Notify = AccessTools.Method(typeof(AUMapRuntime.Runner), "Notify")
            .CreateDelegate<Action<string>>();
        private static Func<bool> isHero;
        private static float retryAt;
        private static IntPtr lobby;
        private static byte previousMap;
        private static bool? buttonsEnabled;

        internal static void Install()
        {
            static HarmonyMethod Before(string name) => new(typeof(LobbySelection), name) { priority = Priority.First };
            Patches.Patch(AccessTools.Method(Picker, "Refresh"),
                postfix: new HarmonyMethod(typeof(LobbySelection), nameof(UpdateButtons)));
            Patches.Patch(AccessTools.Method(Picker, "Tick"), prefix: Before(nameof(LobbyTick)));
            Patches.Patch(AccessTools.Method(Picker, "Next"), prefix: Before(nameof(BeforeNext)));
            Patches.Patch(AccessTools.Method(Picker, "OnCustomClick"), prefix: Before(nameof(BeforeClick)));
            Patches.Patch(AccessTools.Method(Picker, "Choose"), prefix: Before(nameof(BeforeChoose)));
            // HostEnsure may select the first ZIP just by opening settings.
            Patches.Patch(HostSelect, prefix: Before(nameof(BeforeHostSelect)));
            Patches.Patch(AccessTools.Method(typeof(GameStartManager), nameof(GameStartManager.BeginGame)),
                prefix: Before(nameof(BeforeStart)));
            Patches.Patch(AccessTools.Method(typeof(GameStartManager), nameof(GameStartManager.ReallyBegin)),
                prefix: Before(nameof(BeforeStart)));
        }

        // The add-on is compiled after BepInEx starts. Use its own live definition,
        // not a mode index (which varies with the other installed add-ons).
        private static bool HeroSelected()
        {
            if (isHero == null)
            {
                if (Time.realtimeSinceStartup < retryAt) return false;
                retryAt = Time.realtimeSinceStartup + 1f;
                var hero = Find("TanukiBCL.Roles.HeroMode");
                if (hero == null) return false;
                isHero = AccessTools.PropertyGetter(hero, "IsSelected")?.CreateDelegate<Func<bool>>();
            }
            return isHero?.Invoke() == true;
        }

        private static bool Host => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost &&
            AmongUsClient.Instance.NetworkMode != NetworkModes.FreePlay;

        private static void UpdateButtons(GameOptionsMapPicker ____picker)
        {
            if (LobbyBehaviour.Instance == null || ShipStatus.Instance != null) return;
            SetButtons(HeroSelected());
            // Deselect restores a native check mark when leaving Hero mode.
            // The custom picker only updates its own button on reselection.
            if (____picker == null || ____picker.selectedMapId != CustomId || !IsWardPackage()) return;
            foreach (var button in ____picker.mapButtons)
                if (button != null && button.MapID != CustomId)
                    button.Button.SelectButton(false);
        }

        private static void SetButtons(bool visible)
        {
            // All and the shared map ID also serve other ZIPs and the client's
            // package handshake. Hide just the matching (button, package) rows.
            foreach (ITuple row in (IList)Buttons.GetValue(null))
                if (IsWard(row[1]) && row[0] is MapSelectButton button && button != null)
                    button.gameObject.SetActive(visible);
            buttonsEnabled = visible;
        }

        private static void LobbyTick()
        {
            var room = LobbyBehaviour.Instance;
            if (room == null || ShipStatus.Instance != null) return;
            if (lobby != room.Pointer)
            {
                lobby = room.Pointer;
                previousMap = 0;
                buttonsEnabled = null;
            }
            bool hero = HeroSelected();
            if (buttonsEnabled != hero) SetButtons(hero);
            if (!Host || GameOptionsManager.Instance?.CurrentGameOptions is not { } options) return;
            if (options.MapId < CustomId) previousMap = options.MapId;
            if (!hero && Sha.GetValue(null) != null && IsWardPackage()) Deselect();
        }

        private static void Explain() => Notify(
            (string)AccessTools.Property(Runtime("Texts"), "Language").GetValue(null) == "Japanese"
                ? "崩壊市街・第零区はヒーローモード専用です。"
                : "Ward Zero is available only in Hero Mode.");

        private static void Deselect()
        {
            var options = GameOptionsManager.Instance?.CurrentGameOptions;
            bool selected = options?.MapId == CustomId;
            if (selected) options.SetByte(ByteOptionNames.MapId, previousMap);
            // HostSelect(null) clears the ZIP, the acknowledgements and the
            // remote selection. A cached ZIP alone must not change a vanilla map.
            HostSelect.Invoke(null, new object[] { null });
            if (!selected) return;
            Sync();
            if (OpenPicker.GetValue(null) is GameOptionsMapPicker picker && picker != null &&
                picker.selectedMapId == CustomId)
            {
                picker.SelectMap((int)previousMap);
                // SelectMap updates the banner, but only a physical click sets the check mark.
                foreach (var button in picker.mapButtons)
                    if (button != null && button.MapID != CustomId)
                        button.Button.SelectButton(button.MapID == previousMap);
            }
            Explain();
        }

        private static bool BeforeHostSelect(object __0) => !Host || !IsWard(__0) || HeroSelected();

        // Other ZIPs forward through the first native button to set map ID 6.
        private static bool BeforeClick(object __0, bool ____forwarding) =>
            ____forwarding || BeforeChoose(__0);

        private static bool BeforeChoose(object __0)
        {
            if (BeforeHostSelect(__0)) return true;
            // The native button may already have written ID 6 before its listener.
            if (GameOptionsManager.Instance?.CurrentGameOptions?.MapId == CustomId &&
                (Package.GetValue(null) == null || IsWardPackage())) Deselect();
            else Explain();
            return false;
        }

        private static bool BeforeNext()
        {
            if (!Host || HeroSelected()) return true;
            AccessTools.Method(Library, "Refresh").Invoke(null, null);
            var all = (IList)AccessTools.Field(Library, "All").GetValue(null);
            if (all.Count == 0) return true;
            int index = all.IndexOf(Package.GetValue(null));
            if (GameOptionsManager.Instance?.CurrentGameOptions?.MapId == CustomId) index++;
            int start = Math.Max(0, index) % all.Count;
            if (!IsWard(all[start])) return true;
            // Skip restricted entries without removing anything from MapLibrary.
            for (int i = 1; i < all.Count; i++)
            {
                object next = all[(start + i) % all.Count];
                if (IsWard(next)) continue;
                AccessTools.Method(Picker, "OnCustomClick").Invoke(null, new[] { next });
                var name = AccessTools.Property(Selection, "Name").GetValue(null);
                Notify((string)AccessTools.Method(Runtime("Texts"), "Selected").Invoke(null, new[] { name }));
                return false;
            }
            Explain();
            return false;
        }

        private static bool BeforeStart()
        {
            if (!Host || GameOptionsManager.Instance?.CurrentGameOptions?.MapId != CustomId ||
                !IsWardPackage() || HeroSelected()) return true;
            Deselect();
            return false;
        }
    }
}
