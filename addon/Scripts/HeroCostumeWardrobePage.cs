using System;
using System.Collections.Generic;
using System.Linq;
using Nebula.Modules;
using Nebula.Modules.Cosmetics;
using UnityEngine;
using Virial;
using Virial.Media;
using Virial.Text;

namespace TanukiBCL.Roles;

// A wardrobe page, not a modal: normal category buttons remain available above it.
internal static class HeroCostumeWardrobePage
{
    private sealed class Page
    {
        internal PlayerCustomizationMenu Menu = null!;
        internal GameObject Root = null!, Content = null!;
        internal SpriteRenderer Frame = null!;
        internal UnityEngine.Color FrameColor;
        internal HeroKind Kind = HeroKind.Super;
        internal string Draft = "";
        internal int Index;
        internal float Width, Height;
        internal PoolablePlayer? Preview;
        internal readonly List<(GameObject obj, bool active)> Hidden = new();
        internal (SpriteRenderer renderer, bool enabled)[] Frames = Array.Empty<(SpriteRenderer, bool)>();
        internal UiElement[] Navigation = Array.Empty<UiElement>();
    }
    private static readonly Dictionary<int, Page> pages = new();
    private const int Columns = 3, Rows = 2, PerPage = Columns * Rows;
    internal static bool IsOpen(PlayerCustomizationMenu menu) => pages.ContainsKey(menu.GetInstanceID());
    private static string T(string key) => HeroCostumeWardrobe.T(key);
    internal static void Open(PlayerCustomizationMenu menu, SpriteRenderer frame)
    {
        if (!HeroCostumeWardrobe.CanConfigure) return;
        Leave(menu);
        var camera = Camera.main;
        if (camera == null || menu.PreviewArea == null) return;
        var page = new Page { Menu = menu, Frame = frame, FrameColor = frame.color, Draft = HeroCostumeWardrobe.SelectedId(HeroKind.Super) };
        pages[menu.GetInstanceID()] = page;
        page.Navigation = menu.ControllerSelectable.ToArray();
        // Snapshot active flags before hiding native tabs and their shared preview.
        var objects = menu.Tabs.ToArray().Select(t => t.Tab == null ? null : t.Tab.gameObject)
            .Concat(new[] { menu.PreviewArea.gameObject, menu.equipButton, menu.equippedText,
                menu.itemName == null ? null : menu.itemName.gameObject, menu.nameplateMaskArea, menu.cubeArea, menu.cosmicubeMenu });
        foreach (var obj in objects.Where(o => o != null).DistinctBy(o => o!.GetInstanceID()))
        { page.Hidden.Add((obj!, obj!.activeSelf)); obj.SetActive(false); }
        page.Frames = menu.Tabs.ToArray().Where(t => t.Button != null).Select(t => (t.Button, t.Button.enabled)).ToArray();
        foreach (var tab in menu.Tabs) if (tab.Button != null) tab.Button.enabled = false;
        frame.enabled = true;
        frame.color = new UnityEngine.Color(.3f, .8f, .85f, 1);
        page.Root = new GameObject("TanukiHeroCostumePage");
        page.Root.layer = LayerMask.NameToLayer("UI");
        page.Root.transform.SetParent(menu.transform, false);
        // Use the same camera and header bounds as the native wardrobe, so the page
        // stays below the tabs and within the visible screen at different aspect ratios.
        float half = camera.orthographicSize;
        float top = frame.bounds.center.y - frame.bounds.size.y * .65f;
        float bottom = camera.transform.position.y - half + .25f;
        page.Width = Math.Min(half * camera.aspect * 2 - .5f, 12f);
        page.Height = Math.Max(3f, top - bottom);
        page.Root.transform.position = new Vector3(camera.transform.position.x, (top + bottom) * .5f, menu.PreviewArea.transform.position.z - .1f);
        var parentScale = menu.transform.lossyScale;
        page.Root.transform.localScale = new Vector3(1 / parentScale.x, 1 / parentScale.y, 1 / parentScale.z);
        Draw(page);
        NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message("Opened embedded costume page; width=" + page.Width + "; height=" + page.Height);
    }
    private static TextAttribute Text(float width, float height = .4f, bool wrap = false) => new(HeroCostumeWardrobe.Attribute(width, height))
    { IsFlexible = false, Wrapping = wrap };
    private static MetaScreen Widget(Page page, GUIWidget widget, float x, float y, float width, float height)
    {
        var screen = MetaScreen.GenerateScreen(new Virial.Compat.Vector2(width, height), page.Content.transform,
            new Virial.Compat.Vector3(x, y, -.1f), false, false, false);
        screen.SetWidget(widget, new Virial.Compat.Vector2(.5f, .5f), out _);
        return screen;
    }
    private static Sprite? Artwork(HeroCostumeOption option) => option.PreviewHatProductId is string id && MoreCosmic.AllHats.TryGetValue(id, out var hat)
        ? hat.Main?.GetSprite(0) : null;
    private static void Draw(Page page)
    {
        try { DrawContent(page); }
        catch (Exception ex)
        {
            Leave(page.Menu);
            NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Error("Could not build wardrobe page: " + ex);
        }
    }
    private static void DrawContent(Page page)
    {
        if (page.Content != null) { page.Content.SetActive(false); UnityEngine.Object.Destroy(page.Content); }
        page.Content = new GameObject("HeroCostumeContent"); page.Content.layer = page.Root.layer;
        page.Content.transform.SetParent(page.Root.transform, false);
        page.Preview = null;
        float w = page.Width, h = page.Height;
        float leftWidth = w * .54f, leftX = -w * .22f, rightX = w * .29f;
        Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Left, new TextAttribute(Text(leftWidth, .5f)) { FontSize = new(3.3f, 3f, 3.3f) }, T("title")), -w * .24f, h * .5f - .35f, leftWidth, .5f);
        Widget(page, NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
            RoleButton(HeroKind.Super), RoleButton(HeroKind.Evil)), leftX, h * .5f - 1f, leftWidth, .45f);
        GUIWidget RoleButton(HeroKind kind) => NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(leftWidth * .45f, .35f),
            (page.Kind == kind ? "● " : "") + HeroCostumeWardrobe.Role(kind), _ => {
                page.Kind = kind; page.Draft = HeroCostumeWardrobe.SelectedId(kind); page.Index = 0; Draw(page);
            }, margin: .04f);
        var options = HeroCostumeCatalog.For(page.Kind);
        int count = Math.Max(1, (options.Length + PerPage - 1) / PerPage);
        page.Index = Math.Clamp(page.Index, 0, count - 1);
        float cellWidth = leftWidth / Columns, cellHeight = Math.Min(1.45f, (h - 2.4f) / Rows);
        // Start below the bottom of the role buttons, not at a fixed row center.
        float gridTop = h * .5f - 1.5f;
        string equipped = HeroCostumeWardrobe.SelectedId(page.Kind);
        for (int i = 0; i < Math.Min(PerPage, options.Length - page.Index * PerPage); i++)
        {
            var option = options[page.Index * PerPage + i];
            float x = leftX + (i % Columns - 1) * cellWidth, y = gridTop - (i / Columns + .5f) * cellHeight;
            var cell = Widget(page, NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(cellWidth - .2f, cellHeight - .16f), "", _ => {
                page.Draft = option.Id; Draw(page);
            }, margin: .03f), x, y, cellWidth, cellHeight);
            var sprite = Artwork(option) ?? (page.Kind == HeroKind.Super ? VoiceRoleIcons.SuperHeroSprite : VoiceRoleIcons.EvilHeroSprite);
            var image = new GameObject("CostumeThumbnail"); image.layer = page.Root.layer; image.transform.SetParent(cell.transform, false);
            image.transform.localPosition = new Vector3(0, .12f, -.08f);
            var renderer = image.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
            renderer.maskInteraction = SpriteMaskInteraction.None;
            image.transform.localScale = Vector3.one * (Math.Min(cellWidth * .85f, cellHeight * .9f) / Math.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Center, new TextAttribute(Text(cellWidth - .2f, .28f)) { FontSize = new(1.6f, 1.3f, 1.6f) },
                (option.Id == equipped ? "✓ " : option.Id == page.Draft ? "● " : "") + HeroCostumeCatalog.Name(option)), x, y - cellHeight * .33f, cellWidth, .28f);
        }
        if (count > 1)
            Widget(page, NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(.7f), "←", _ => { page.Index = (page.Index + count - 1) % count; Draw(page); }),
                NebulaAPI.GUI.RawText(GUIAlignment.Center, Text(1f), (page.Index + 1) + " / " + count),
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(.7f), "→", _ => { page.Index = (page.Index + 1) % count; Draw(page); })), leftX, -h * .5f + .45f, leftWidth, .5f);
        var selected = HeroCostumeCatalog.Resolve(page.Kind, page.Draft);
        var preview = UnityEngine.Object.Instantiate(page.Menu.PreviewArea, page.Content.transform);
        page.Preview = preview;
        preview.gameObject.name = "HeroCostumePreview";
        foreach (var anchor in preview.GetComponentsInChildren<AspectPosition>(true)) anchor.enabled = false;
        preview.transform.localPosition = new Vector3(rightX, .0f, -.3f);
        // Keep the native preview scale; it already matches this wardrobe's player art.
        preview.transform.localScale = page.Menu.PreviewArea.transform.lossyScale;
        preview.gameObject.SetActive(true);
        // The clone already has the native wardrobe color. Do not start another
        // asynchronous load of the player's ordinary skin, hat and pet here.
        preview.SetHatAndVisorMaskType(PlayerMaterial.MaskType.None);
        int color = preview.ColorId;
        preview.SetSkin(CosmeticsLayer.EMPTY_SKIN_ID, color); preview.SetVisor(CosmeticsLayer.EMPTY_VISOR_ID, color);
        if (selected.PreviewHatProductId is string product && MoreCosmic.AllHats.TryGetValue(product, out var hat)) preview.SetHat(hat.MyHat, color);
        else preview.SetHat(CosmeticsLayer.EMPTY_HAT_ID, color);
        if (preview.cosmetics.currentPet != null) preview.cosmetics.currentPet.gameObject.SetActive(false);
        if (preview.cosmetics.nameTextContainer != null) preview.cosmetics.nameTextContainer.SetActive(false);
        Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Center, new TextAttribute(Text(w * .38f, .65f, true)) { FontSize = new(2.8f, 2.4f, 2.8f) }, HeroCostumeCatalog.Name(selected)), rightX, -h * .5f + 1.2f, w * .4f, .65f);
        Widget(page, NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(w * .26f, .5f), selected.Id == equipped ? T("equipped") : T("equip"), _ => {
            HeroCostumeWardrobe.Equip(page.Kind, page.Draft); Draw(page);
        }, margin: .09f), rightX, -h * .5f + .5f, w * .3f, .7f);
        HeroCostumeWardrobe.BindButtons(page.Content);
        page.Menu.ControllerSelectable.Clear();
        foreach (var button in page.Navigation.Where(b => b != null && b.gameObject.activeInHierarchy)) page.Menu.ControllerSelectable.Add(button);
        foreach (var button in page.Content.GetComponentsInChildren<PassiveButton>(true)) page.Menu.ControllerSelectable.Add(button);
        Tick(page.Menu);
    }
    internal static void Leave(PlayerCustomizationMenu __instance)
    {
        if (!pages.Remove(__instance.GetInstanceID(), out var page)) return;
        foreach (var frame in page.Frames) if (frame.renderer != null) frame.renderer.enabled = frame.enabled;
        foreach (var hidden in page.Hidden) if (hidden.obj != null) hidden.obj.SetActive(hidden.active);
        if (page.Frame != null) { page.Frame.enabled = false; page.Frame.color = page.FrameColor; }
        __instance.ControllerSelectable.Clear();
        foreach (var button in page.Navigation) if (button != null) __instance.ControllerSelectable.Add(button);
        if (page.Root != null) { page.Root.SetActive(false); UnityEngine.Object.Destroy(page.Root); }
    }
    internal static void Tick(PlayerCustomizationMenu __instance)
    {
        foreach (var key in pages.Where(p => p.Value.Menu == null).Select(p => p.Key).ToArray()) pages.Remove(key);
        if (!pages.TryGetValue(__instance.GetInstanceID(), out var page)) return;
        if (!HeroCostumeWardrobe.CanConfigure) { Leave(__instance); return; }
        // Vanilla Update reactivates the shared preview and equip controls. Keep
        // them hidden while this page owns the content area; restore only on Leave.
        foreach (var hidden in page.Hidden) if (hidden.obj != null && hidden.obj.activeSelf) hidden.obj.SetActive(false);
        foreach (var frame in page.Frames) if (frame.renderer != null) frame.renderer.enabled = false;
        if (page.Frame != null) page.Frame.enabled = true;
        // MoreCosmic can refresh body visibility after setting a full-body hat.
        var preview = page.Preview;
        if (preview == null) return;
        if (preview.cosmetics.currentPet != null) preview.cosmetics.currentPet.gameObject.SetActive(false);
        if (Artwork(HeroCostumeCatalog.Resolve(page.Kind, page.Draft)) == null) return;
        foreach (var body in preview.cosmetics.bodySprites) body.BodySprite.forceRenderingOff = true;
        foreach (var hand in preview.Hands) if (hand != null) hand.forceRenderingOff = true;
        foreach (var body in preview.OtherBodySprites) if (body != null) body.forceRenderingOff = true;
    }
}
