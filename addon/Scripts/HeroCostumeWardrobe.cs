using System;
using System.Linq;
using HarmonyLib;
using Nebula;
using Nebula.Modules;
using Nebula.Utilities;
using UnityEngine;
using Virial;
using Virial.Attributes;
using Virial.Media;
using Virial.Runtime;
using Virial.Text;

namespace TanukiBCL.Roles;

[NebulaPreprocess(PreprocessPhase.PostRoles)]
public static class HeroCostumeWardrobe
{
    private static readonly DataSaver Preferences = new("TanukiHeroCostumes");
    private static readonly StringDataEntry Super = new("super", Preferences, HeroCostumeCatalog.DefaultSuper);
    private static readonly StringDataEntry Evil = new("evil", Preferences, HeroCostumeCatalog.DefaultEvil);
    private const int PageSize = 5;
    private static bool InLobby => AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Joined;
    private static string T(string key) => NebulaAPI.Language.Translate("tanuki.heroCostume." + key);
    private static string Role(HeroKind kind) => NebulaAPI.Language.Translate("role." + (kind == HeroKind.Super ? "tanukiSuperHero" : "tanukiEvilHero") + ".name");
    public static string SelectedId(HeroKind kind) => HeroCostumeCatalog.Resolve(kind, (kind == HeroKind.Super ? Super : Evil).Value).Id;
    private static TextAttribute Attribute(float width = 5.6f, float height = .35f) => new(NebulaAPI.GUI.GetAttribute(AttributeAsset.OverlayBold))
    { Font = NebulaAPI.GUI.GetFont(FontAsset.Gothic), Size = new(width, height), Wrapping = false, Alignment = Virial.Text.TextAlignment.Center, FontSize = new(1.6f, 1.4f, 1.6f) };
    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        new Harmony("tanuki.bcl.roles.heroCostumeWardrobe").Patch(AccessTools.Method(typeof(PlayerCustomizationMenu), nameof(PlayerCustomizationMenu.Start)),
            postfix: new HarmonyMethod(typeof(HeroCostumeWardrobe), nameof(AddMenu)) { priority = Priority.Last });
    }
    private static void AddMenu(PlayerCustomizationMenu __instance)
    {
        if (!InLobby || __instance.transform.Find("TanukiHeroCostumeMenu") != null) return;
        // Keep the normal inventory tabs and saved outfit intact. Place this below the preview.
        float x = -3.4f;
        var preview = __instance.GetComponentsInChildren<PoolablePlayer>(true).FirstOrDefault();
        if (preview != null) x = __instance.transform.InverseTransformPoint(preview.transform.position).x;
        var screen = MetaScreen.GenerateScreen(new Vector2(3.5f, .6f), __instance.transform, new Vector3(x, -2.35f, -30f), false, false, false);
        screen.gameObject.name = "TanukiHeroCostumeMenu";
        screen.SetWidget(NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attribute(3.1f), T("open"), _ => Open(__instance.transform), margin: .12f), out _);
        BindButtons(screen.gameObject);
    }
    public static void Open(Transform parent)
    {
        if (!InLobby || parent == null) return;
        var window = MetaScreen.GenerateWindow(new Vector2(6.2f, 2.9f), parent, Vector3.zero, true, true);
        GUIWidget Choice(HeroKind kind) => NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attribute(),
            Role(kind) + ": " + HeroCostumeCatalog.Name(HeroCostumeCatalog.Resolve(kind, SelectedId(kind))),
            _ => { window.CloseScreen(); OpenChoices(parent, kind, 0); }, margin: .14f);
        window.SetWidget(NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center,
            NebulaAPI.GUI.RawText(GUIAlignment.Center, Attribute(), T("title")), Choice(HeroKind.Super), Choice(HeroKind.Evil),
            NebulaAPI.GUI.RawText(GUIAlignment.Center, new TextAttribute(Attribute(5.6f, .8f)) { Wrapping = true }, T("hint"))),
            new Virial.Compat.Vector2(.5f, .5f), out _);
        BindButtons(window.gameObject);
    }
    private static void OpenChoices(Transform parent, HeroKind kind, int page)
    {
        if (!InLobby || parent == null) return;
        var choices = HeroCostumeCatalog.For(kind);
        int pages = Math.Max(1, (choices.Length + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        string selected = SelectedId(kind);
        var window = MetaScreen.GenerateWindow(new Vector2(6.2f, 4.8f), parent, Vector3.zero, true, true);
        var rows = choices.Skip(page * PageSize).Take(PageSize).Select(option => NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attribute(),
            (option.Id == selected ? "✓ " : "") + HeroCostumeCatalog.Name(option), _ => {
                if (!InLobby) { window.CloseScreen(); return; }
                // Resolve again: an optional pack can become unavailable while its menu is open.
                var valid = HeroCostumeCatalog.Resolve(kind, option.Id);
                (kind == HeroKind.Super ? Super : Evil).SetValueWithoutSave(valid.Id);
                Preferences.TrySave(); window.CloseScreen(); Open(parent);
            }, margin: .10f)).ToArray();
        window.SetWidget(NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center,
            NebulaAPI.GUI.RawText(GUIAlignment.Center, Attribute(), Role(kind)),
            NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center, rows),
            NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attribute(1.4f), "←", _ => { window.CloseScreen(); OpenChoices(parent, kind, (page + pages - 1) % pages); }),
                NebulaAPI.GUI.RawText(GUIAlignment.Center, Attribute(1.5f), (page + 1) + " / " + pages),
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attribute(1.4f), "→", _ => { window.CloseScreen(); OpenChoices(parent, kind, (page + 1) % pages); })),
            NebulaAPI.GUI.LocalizedButton(GUIAlignment.Center, Attribute(2f), "tanuki.heroCostume.back", _ => { window.CloseScreen(); Open(parent); })),
            new Virial.Compat.Vector2(.5f, .5f), out _);
        BindButtons(window.gameObject);
    }
    private static void BindButtons(GameObject root)
    {
        foreach (var button in root.GetComponentsInChildren<PassiveButton>(true))
        {
            button.gameObject.layer = LayerMask.NameToLayer("UI");
            button.Colliders = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider2D>(button.GetComponents<Collider2D>().ToArray());
            button.ClickMask = null;
        }
    }
}
