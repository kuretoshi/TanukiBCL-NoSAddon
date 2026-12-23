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

    private static readonly StringDataEntry SuperHat = new("superHat", Preferences, HeroCostumeCatalog.DefaultId(HeroKind.Super, HeroCostumeSlot.Hat));
    private static readonly StringDataEntry EvilHat = new("evilHat", Preferences, HeroCostumeCatalog.DefaultId(HeroKind.Evil, HeroCostumeSlot.Hat));
    private static readonly StringDataEntry SuperVisor = new("superVisor", Preferences, HeroCostumeCatalog.DefaultId(HeroKind.Super, HeroCostumeSlot.Visor));
    private static readonly StringDataEntry EvilVisor = new("evilVisor", Preferences, HeroCostumeCatalog.DefaultId(HeroKind.Evil, HeroCostumeSlot.Visor));
    private static readonly StringDataEntry SuperColor = new("superColor", Preferences, "");
    private static readonly StringDataEntry EvilColor = new("evilColor", Preferences, "");
    private static StringDataEntry ColorEntry(HeroKind kind) => kind == HeroKind.Super ? SuperColor : EvilColor;
    private static readonly HeroCostumeSlot[] Slots = { HeroCostumeSlot.Skin, HeroCostumeSlot.Hat, HeroCostumeSlot.Visor };
    private static StringDataEntry Entry(HeroKind kind, HeroCostumeSlot slot) => slot switch
    {
        HeroCostumeSlot.Hat => kind == HeroKind.Super ? SuperHat : EvilHat,
        HeroCostumeSlot.Visor => kind == HeroKind.Super ? SuperVisor : EvilVisor,
        _ => kind == HeroKind.Super ? Super : Evil
    };
    // The same wardrobe prefab also opens from the title screen, before joining a room.
    internal static bool CanConfigure => AmongUsClient.Instance == null || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started;
    internal static string T(string key) => NebulaAPI.Language.Translate("tanuki.heroCostume." + key);
    internal static string Role(HeroKind kind) => NebulaAPI.Language.Translate("role." + (kind == HeroKind.Super ? "tanukiSuperHero" : "tanukiEvilHero") + ".name");
    public static string SelectedId(HeroKind kind) => SelectedId(kind, HeroCostumeSlot.Skin);
    public static string SelectedId(HeroKind kind, HeroCostumeSlot slot) => HeroCostumeCatalog.Resolve(kind, slot, Entry(kind, slot).Value).Id;
    public static HeroCostumeSelection Selected(HeroKind kind) => new(SelectedId(kind), SelectedId(kind, HeroCostumeSlot.Hat), SelectedId(kind, HeroCostumeSlot.Visor), ColorEntry(kind).Value);
    internal static string SlotName(HeroCostumeSlot slot) => T(slot switch { HeroCostumeSlot.Hat => "hat", HeroCostumeSlot.Visor => "visor", _ => "skin" });
    internal static TextAttribute Attribute(float width = 5.6f, float height = .35f) => new(NebulaAPI.GUI.GetAttribute(AttributeAsset.OverlayBold))
    { Font = NebulaAPI.GUI.GetFont(FontAsset.Gothic), Size = new(width, height), Wrapping = false, Alignment = Virial.Text.TextAlignment.Center, FontSize = new(2.3f, 2.0f, 2.3f) };
    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        var harmony = new Harmony("tanuki.bcl.roles.heroCostumeWardrobe");
        foreach (string method in new[] { nameof(PlayerCustomizationMenu.Start), nameof(PlayerCustomizationMenu.Open) })
            harmony.Patch(AccessTools.Method(typeof(PlayerCustomizationMenu), method),
                postfix: new HarmonyMethod(typeof(HeroCostumeWardrobe), nameof(AddMenu)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(PlayerCustomizationMenu), nameof(PlayerCustomizationMenu.OpenTab)),
            prefix: new HarmonyMethod(typeof(HeroCostumeWardrobePage), nameof(HeroCostumeWardrobePage.Leave)));
        harmony.Patch(AccessTools.Method(typeof(PlayerCustomizationMenu), nameof(PlayerCustomizationMenu.Open)),
            prefix: new HarmonyMethod(typeof(HeroCostumeWardrobePage), nameof(HeroCostumeWardrobePage.Leave)));
        harmony.Patch(AccessTools.Method(typeof(PlayerCustomizationMenu), nameof(PlayerCustomizationMenu.Update)),
            postfix: new HarmonyMethod(typeof(HeroCostumeWardrobePage), nameof(HeroCostumeWardrobePage.Tick)));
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
        var centers = tabs.Select(t => parent.InverseTransformPoint(t.Button.bounds.center)).ToArray();
        float parentScale = Math.Max(.001f, Math.Abs(parent.lossyScale.x));
        float width = tabs.Max(t => t.Button.bounds.size.x / parentScale);
        if (!HeroWardrobeTabLayout.TryInsert(centers.Select(p => p.x).ToArray(), petIndex, width, out var positions, out float scale)) return;

        // Clone the native tab cell for its border/click area, but replace all native
        // callbacks so the hero icon cannot also open/equip the pet tab.
        var template = buttons[petIndex];
        var groups = HeroWardrobeHeaderGroups.Capture(__instance, parent, buttons, tabs.Select(t => t.Button).ToArray());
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
        // The artwork's +1 belongs inside this tab cell, not above every modal.
        var drawGroup = icon.GetComponent<UnityEngine.Rendering.SortingGroup>() ?? icon.AddComponent<UnityEngine.Rendering.SortingGroup>();
        drawGroup.sortingLayerID = frame.sortingLayerID;
        drawGroup.sortingOrder = frame.sortingOrder;
        var normal = frame.color;
        frame.enabled = false;
        var highlighted = new UnityEngine.Color(.3f, .8f, .85f, 1);
        var art = new GameObject("HeroCostumeIcon");
        art.layer = icon.layer;
        art.transform.SetParent(frame.transform, false);
        var picture = art.AddComponent<SpriteRenderer>();
        picture.sprite = VoiceRoleIcons.HeroWardrobeSprite;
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
        button.OnClick.AddListener(() => HeroCostumeWardrobePage.Open(__instance, frame));
        button.OnMouseOver.AddListener(() => {
            frame.enabled = true; frame.color = highlighted;
        });
        button.OnMouseOut.AddListener(() => { frame.enabled = HeroCostumeWardrobePage.IsOpen(__instance); frame.color = normal; });
        button.ClickMask = null;
        button.Colliders = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider2D>(icon.GetComponentsInChildren<Collider2D>(true).ToArray());
        HeroWardrobeHeaderGroups.Move(new[] { icon.transform }, parent, centers[petIndex], positions[petIndex + 1], scale);
        for (int i = 0; i < buttons.Length; i++)
        {
            int slot = i <= petIndex ? i : i + 1;
            HeroWardrobeHeaderGroups.Move(groups[i], parent, centers[i], positions[slot], scale);
        }
        // This is a launcher, not an InventoryTab: existing tab indices keep their meaning.
        __instance.ControllerSelectable?.Add(button);
        Log("Aligned hero wardrobe header; native tabs=" + tabs.Length + "; grouped roots=" + string.Join(",", groups.Select(g => g.Length)));
    }
    private static void Log(string message) => NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message(message);
    internal static void Equip(HeroKind kind, string id)
    {
        if (!CanConfigure) return;
        Equip(kind, Selected(kind).With(HeroCostumeSlot.Skin, id));
    }
    internal static void Equip(HeroKind kind, HeroCostumeSelection selection)
    {
        if (!CanConfigure) return;
        foreach (var slot in Slots) Entry(kind, slot).SetValueWithoutSave(HeroCostumeCatalog.Resolve(kind, slot, selection.Id(slot)).Id);
        ColorEntry(kind).SetValueWithoutSave(HeroCostumeColor.Normalize(selection.Color));
        Preferences.TrySave();
        Log("Equipped transformation appearance: " + kind + " " + Selected(kind).Encode());
    }
    internal static void BindButtons(GameObject root)
    {
        foreach (var button in root.GetComponentsInChildren<PassiveButton>(true))
        {
            button.gameObject.layer = LayerMask.NameToLayer("UI");
            button.Colliders = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider2D>(button.GetComponents<Collider2D>().ToArray());
            button.ClickMask = null;
        }
    }
}
