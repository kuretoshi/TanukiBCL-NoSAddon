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
    // The same wardrobe prefab also opens from the title screen, before joining a room.
    private static bool CanConfigure => AmongUsClient.Instance == null || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started;
    private static string T(string key) => NebulaAPI.Language.Translate("tanuki.heroCostume." + key);
    private static string Role(HeroKind kind) => NebulaAPI.Language.Translate("role." + (kind == HeroKind.Super ? "tanukiSuperHero" : "tanukiEvilHero") + ".name");
    public static string SelectedId(HeroKind kind) => HeroCostumeCatalog.Resolve(kind, (kind == HeroKind.Super ? Super : Evil).Value).Id;
    private static TextAttribute Attribute(float width = 5.6f, float height = .35f) => new(NebulaAPI.GUI.GetAttribute(AttributeAsset.OverlayBold))
    { Font = NebulaAPI.GUI.GetFont(FontAsset.Gothic), Size = new(width, height), Wrapping = false, Alignment = Virial.Text.TextAlignment.Center, FontSize = new(1.6f, 1.4f, 1.6f) };
    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        var harmony = new Harmony("tanuki.bcl.roles.heroCostumeWardrobe");
        foreach (string method in new[] { nameof(PlayerCustomizationMenu.Start), nameof(PlayerCustomizationMenu.Open) })
            harmony.Patch(AccessTools.Method(typeof(PlayerCustomizationMenu), method),
                postfix: new HarmonyMethod(typeof(HeroCostumeWardrobe), nameof(AddMenu)) { priority = Priority.Last });
    }
    private static void AddMenu(PlayerCustomizationMenu __instance)
    {
        if (!CanConfigure || __instance.GetComponentsInChildren<PassiveButton>(true).Any(b => b.name == "TanukiHeroCostumeMenu")) return;
        var tabs = __instance.Tabs.ToArray().Where(t => t.Button != null && t.Tab != null)
            .OrderBy(t => t.Button.transform.position.x).ToArray();
        int petIndex = Array.FindIndex(tabs, t => t.Tab.TryCast<PetsTab>() != null);
        if (petIndex < 0) { Log("Pet tab is not ready; retry when the wardrobe opens."); return; }
        var buttons = tabs.Select(t => t.Button.GetComponentInParent<PassiveButton>()).ToArray();
        if (buttons.Any(b => b == null) || buttons.Select(b => b.GetInstanceID()).Distinct().Count() != buttons.Length) { Log("Native tab button hierarchy unavailable."); return; }
        var parent = buttons[petIndex].transform.parent;
        if (parent == null) return;
        var centers = buttons.Select(b => parent.InverseTransformPoint(b.transform.position)).ToArray();
        float parentScale = Math.Max(.001f, Math.Abs(parent.lossyScale.x));
        float width = tabs.Max(t => t.Button.bounds.size.x / parentScale);
        if (!HeroWardrobeTabLayout.TryInsert(centers.Select(p => p.x).ToArray(), petIndex, width, out var positions, out float scale)) return;

        // Clone the native tab cell for its border/click area, but replace all native
        // callbacks so the hero icon cannot also open/equip the pet tab.
        var template = buttons[petIndex];
        var originalRenderers = template.GetComponentsInChildren<SpriteRenderer>(true).ToArray();
        int frameIndex = Array.FindIndex(originalRenderers, r => r.GetInstanceID() == tabs[petIndex].Button.GetInstanceID());
        if (frameIndex < 0) return;
        var icon = UnityEngine.Object.Instantiate(template.gameObject, parent);
        icon.name = "TanukiHeroCostumeMenu";
        var renderers = icon.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = i == frameIndex;
        foreach (var text in icon.GetComponentsInChildren<TMPro.TextMeshPro>(true)) text.enabled = false;
        foreach (var rollover in icon.GetComponentsInChildren<ButtonRolloverHandler>(true)) rollover.enabled = false;
        var frame = renderers[frameIndex];
        var normal = frame.color;
        var highlighted = new UnityEngine.Color(.3f, .8f, .85f, 1);
        var art = new GameObject("HeroCostumeIcon");
        art.layer = icon.layer;
        art.transform.SetParent(frame.transform, false);
        var picture = art.AddComponent<SpriteRenderer>();
        picture.sprite = VoiceRoleIcons.SuperHeroSprite;
        picture.sortingLayerID = frame.sortingLayerID;
        picture.sortingOrder = frame.sortingOrder + 1;
        picture.maskInteraction = frame.maskInteraction;
        // Sliced native borders can have a different size from their atlas sprite.
        var size = new Vector2(frame.bounds.size.x / Math.Max(.001f, Math.Abs(frame.transform.lossyScale.x)),
            frame.bounds.size.y / Math.Max(.001f, Math.Abs(frame.transform.lossyScale.y)));
        float diameter = Math.Min(size.x, size.y) * .76f;
        float imageScale = diameter / Math.Max(.01f, Math.Max(picture.sprite.bounds.size.x, picture.sprite.bounds.size.y));
        art.transform.localScale = Vector3.one * imageScale;
        var center = frame.transform.InverseTransformPoint(frame.bounds.center);
        art.transform.localPosition = new Vector3(center.x, center.y, -.02f);
        var button = icon.GetComponent<PassiveButton>();
        button.OnClick = new UnityEngine.UI.Button.ButtonClickedEvent();
        button.OnMouseOver = new UnityEngine.Events.UnityEvent();
        button.OnMouseOut = new UnityEngine.Events.UnityEvent();
        button.OnClick.AddListener(() => Open(__instance.transform));
        button.OnMouseOver.AddListener(() => {
            frame.color = highlighted;
            NebulaManager.Instance.SetHelpWidget(null, NebulaAPI.GUI.RawText(GUIAlignment.Center, Attribute(3.5f), T("open")));
        });
        button.OnMouseOut.AddListener(() => { frame.color = normal; NebulaManager.Instance.SetHelpWidget(null, (GUIWidget?)null); });
        button.ClickMask = null;
        button.Colliders = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider2D>(icon.GetComponentsInChildren<Collider2D>(true).ToArray());
        icon.transform.localPosition = new Vector3(positions[petIndex + 1], centers[petIndex].y, centers[petIndex].z);
        icon.transform.localScale *= scale;
        for (int i = 0; i < buttons.Length; i++)
        {
            int slot = i <= petIndex ? i : i + 1;
            buttons[i].transform.position = parent.TransformPoint(new Vector3(positions[slot], centers[i].y, centers[i].z));
            buttons[i].transform.localScale *= scale;
        }
        // This is a launcher, not an InventoryTab: existing tab indices keep their meaning.
        __instance.ControllerSelectable?.Add(button);
        Log("Added hero costume icon after pets; native tabs=" + tabs.Length);
    }
    private static void Log(string message) => NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message(message);
    public static void Open(Transform parent)
    {
        if (!CanConfigure || parent == null) return;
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
        if (!CanConfigure || parent == null) return;
        var choices = HeroCostumeCatalog.For(kind);
        int pages = Math.Max(1, (choices.Length + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        string selected = SelectedId(kind);
        var window = MetaScreen.GenerateWindow(new Vector2(6.2f, 4.8f), parent, Vector3.zero, true, true);
        var rows = choices.Skip(page * PageSize).Take(PageSize).Select(option => NebulaAPI.GUI.RawButton(GUIAlignment.Center, Attribute(),
            (option.Id == selected ? "✓ " : "") + HeroCostumeCatalog.Name(option), _ => {
                if (!CanConfigure) { window.CloseScreen(); return; }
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
