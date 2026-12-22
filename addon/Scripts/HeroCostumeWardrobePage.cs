using System;
using System.Collections.Generic;
using System.Linq;
using Nebula.Behavior;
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
        internal HeroCostumeSelection Draft = null!;
        internal HeroCostumeSlot Slot = HeroCostumeSlot.Skin;
        internal bool ColorMode;
        internal bool ManagedLoopLogged;
        internal int Index;
        internal float Width, Height;
        internal PoolablePlayer? Preview;
        internal HeroWardrobeColorPicker? Picker;
        internal string ShownColor = "";
        internal readonly List<(SpriteRenderer renderer, HeroPartSprites.Frame frame, HeroPartSprites.Lease lease)> PreviewSprites = new();
        internal readonly List<SpriteRenderer> AdaptiveSprites = new();
        internal readonly List<HeroPartSprites.Lease> Sprites = new();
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
        var page = new Page { Menu = menu, Frame = frame, FrameColor = frame.color, Draft = HeroCostumeWardrobe.Selected(HeroKind.Super) };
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
        // Own the update loop too: the native menu can disable its component
        // while a NoS tab is open, although our page remains active.
        page.Root.AddComponent<ScriptBehaviour>().UpdateHandler += () => {
            if (page.Menu == null) return;
            if (!page.ManagedLoopLogged) { page.ManagedLoopLogged = true; NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message("Hero page managed update active."); }
            Tick(page.Menu);
        };
        Draw(page);
        NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message("Opened dedicated hero parts page (Hat/Skin/Visor); width=" + page.Width + "; height=" + page.Height);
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
    private static Sprite? Artwork(HeroCostumeOption option)
    {
        try { return option.Id == HeroCostumeCatalog.DefaultId(option.Kind,option.Slot) ? HeroPartSprites.Thumbnail(option) : option.SpritePart?.Sprite ?? (option.PreviewHatProductId is string id && MoreCosmic.AllHats.TryGetValue(id, out var hat) ? hat.Main?.GetSprite(0) : null); }
        catch { return null; }
    }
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
        ReleasePreview(page);
        foreach (var sprite in page.Sprites) sprite.Dispose(); page.Sprites.Clear();
        page.Content = new GameObject("HeroCostumeContent"); page.Content.layer = page.Root.layer;
        page.Content.transform.SetParent(page.Root.transform, false);
        page.Preview = null;
        page.ShownColor = page.Draft.Color;
        float w = page.Width, h = page.Height;
        float leftWidth = w * .54f, leftX = -w * .22f, rightX = w * .29f;
        if (!page.ColorMode) Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Left, new TextAttribute(Text(leftWidth, .5f)) { FontSize = new(3.3f, 3f, 3.3f) }, T("title")), -w * .24f, h * .5f - .35f, leftWidth, .5f);
        Widget(page, NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
            RoleButton(HeroKind.Super), RoleButton(HeroKind.Evil)), leftX, h * .5f - (page.ColorMode ? .25f : 1f), leftWidth, .45f);
        GUIWidget RoleButton(HeroKind kind) => NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(leftWidth * .45f, .35f),
            (page.Kind == kind ? "● " : "") + HeroCostumeWardrobe.Role(kind), _ => {
                page.Kind = kind; page.Draft = HeroCostumeWardrobe.Selected(kind); page.Index = 0; Draw(page);
            }, margin: .04f);
        GUIWidget SlotButton(HeroCostumeSlot slot) => NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(leftWidth * .21f, .32f),
            (!page.ColorMode && page.Slot == slot ? "● " : "") + HeroCostumeWardrobe.SlotName(slot), _ => { page.Slot = slot; page.ColorMode = false; page.Index = 0; Draw(page); }, margin: .04f);
        Widget(page, NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center, SlotButton(HeroCostumeSlot.Hat), SlotButton(HeroCostumeSlot.Skin), SlotButton(HeroCostumeSlot.Visor),
            NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(leftWidth * .21f,.32f), (page.ColorMode ? "● " : "") + T("color"), _ => { page.ColorMode = true; page.Index = 0; Draw(page); }, margin:.04f)),
            leftX, h * .5f - (page.ColorMode ? .8f : 1.5f), leftWidth, .42f);
        var options = page.ColorMode ? Array.Empty<HeroCostumeOption>() : HeroCostumeCatalog.For(page.Kind, page.Slot);
        int length = options.Length;
        int count = Math.Max(1, (length + PerPage - 1) / PerPage);
        page.Index = Math.Clamp(page.Index, 0, count - 1);
        float cellWidth = leftWidth / Columns, cellHeight = Math.Max(.45f, Math.Min(1.25f, (h - 3f) / Rows));
        // Start below the bottom of the role buttons, not at a fixed row center.
        float gridTop = h * .5f - 2f;
        var equipped = HeroCostumeWardrobe.Selected(page.Kind);
        for (int i = 0; i < Math.Min(PerPage, length - page.Index * PerPage); i++)
        {
            float x = leftX + (i % Columns - 1) * cellWidth, y = gridTop - (i / Columns + .5f) * cellHeight;
            var option = options[page.Index * PerPage + i];
            var cell = Widget(page, NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(cellWidth - .2f, cellHeight - .16f), "", _ => {
                page.Draft = page.Draft.With(page.Slot, option.Id); Draw(page);
            }, margin: .03f), x, y, cellWidth, cellHeight);
            var sprite = Artwork(option);
            if (option.Id == HeroCostumeCatalog.DefaultId(page.Kind,page.Slot) && HeroPartSprites.Get(page.Kind,page.Slot,"Main:0") is HeroPartSprites.Frame thumbnail)
            { var lease = HeroPartSprites.Borrow(thumbnail,page.Draft.Color); page.Sprites.Add(lease); sprite = lease.Sprite; }
            if (sprite != null)
            {
                var image = new GameObject("CostumeThumbnail"); image.layer = page.Root.layer; image.transform.SetParent(cell.transform, false);
                image.transform.localPosition = new Vector3(0, .1f, -.08f);
                var renderer = image.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
                renderer.maskInteraction = SpriteMaskInteraction.None;
                image.transform.localScale = Vector3.one * (Math.Min(cellWidth * .85f, cellHeight * .7f) / Math.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            }
            else Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Center, Text(cellWidth - .2f, .3f), "—"), x, y + .1f, cellWidth, .3f);
            Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Center, new TextAttribute(Text(cellWidth - .2f, .28f)) { FontSize = new(1.6f, 1.3f, 1.6f) },
                (option.Id == equipped.Id(page.Slot) ? "✓ " : option.Id == page.Draft.Id(page.Slot) ? "● " : "") + HeroCostumeCatalog.Name(option)), x, y - cellHeight * .33f, cellWidth, .28f);
        }
        if (count > 1)
            Widget(page, NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(.7f), "←", _ => { page.Index = (page.Index + count - 1) % count; Draw(page); }),
                NebulaAPI.GUI.RawText(GUIAlignment.Center, Text(1f), (page.Index + 1) + " / " + count),
                NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(.7f), "→", _ => { page.Index = (page.Index + 1) % count; Draw(page); })), leftX, -h * .5f + .55f, leftWidth, .5f);
        if (!page.ColorMode) Widget(page, NebulaAPI.GUI.RawText(GUIAlignment.Center, new TextAttribute(Text(leftWidth, .3f)) { FontSize = new(1.5f, 1.3f, 1.5f) }, T("dedicatedHint")),
            leftX, -h * .5f + .15f, leftWidth, .3f);
        var selected = HeroCostumeCatalog.Resolve(page.Kind, HeroCostumeSlot.Skin, page.Draft.Skin);
        Transform partAnchor, accessoryAnchor;
        SpriteRenderer previewBasis;
        int color = page.Menu.PreviewArea.ColorId;
        if (selected.Id == HeroCostumeCatalog.DefaultId(page.Kind))
        {
            // No PoolablePlayer/NoS component owns these renderers. Cloning the
            // native preview let its deferred cosmetic Start reset the new part
            // sorting and reuse ordinary costume/material state.
            var source = page.Menu.PreviewArea;
            var independent = new GameObject("HeroStaticPreview"); independent.layer = page.Root.layer;
            independent.transform.SetParent(page.Content.transform,false);
            independent.transform.localPosition = new Vector3(rightX,.3f,-.3f);
            independent.transform.localScale = source.transform.lossyScale;
            var sourceParent = source.cosmetics.hat.transform.parent;
            var coordinates = new GameObject("HeroBodyCoordinates"); coordinates.layer = page.Root.layer;
            coordinates.transform.SetParent(independent.transform,false);
            coordinates.transform.localPosition = source.transform.InverseTransformPoint(sourceParent.position);
            coordinates.transform.localRotation = Quaternion.Inverse(source.transform.rotation)*sourceParent.rotation;
            var parentScale = sourceParent.lossyScale; var sourceScale = source.transform.lossyScale;
            coordinates.transform.localScale = new Vector3(parentScale.x/sourceScale.x,parentScale.y/sourceScale.y,parentScale.z/sourceScale.z);
            var idleHat = new GameObject("HeroIdleHatAnchor"); idleHat.layer = page.Root.layer;
            idleHat.transform.SetParent(coordinates.transform,false); idleHat.transform.localPosition = new Vector3(0,.575f,-.02f);
            partAnchor = accessoryAnchor = idleHat.transform;
            previewBasis = source.cosmetics.hat.FrontLayer;
        }
        else
        {
            var preview = UnityEngine.Object.Instantiate(page.Menu.PreviewArea, page.Content.transform);
            page.Preview = preview; preview.gameObject.name = "HeroCostumePreview";
            foreach (var anchor in preview.GetComponentsInChildren<AspectPosition>(true)) anchor.enabled = false;
            preview.transform.localPosition = new Vector3(rightX,.3f,-.3f);
            preview.transform.localScale = page.Menu.PreviewArea.transform.lossyScale;
            preview.gameObject.SetActive(true); preview.SetHatAndVisorMaskType(PlayerMaterial.MaskType.None);
            preview.SetSkin(CosmeticsLayer.EMPTY_SKIN_ID,color); preview.SetVisor(CosmeticsLayer.EMPTY_VISOR_ID,color);
            if (selected.PreviewHatProductId is string product && MoreCosmic.AllHats.TryGetValue(product,out var hat)) preview.SetHat(hat.MyHat,color);
            else preview.SetHat(CosmeticsLayer.EMPTY_HAT_ID,color);
            if (preview.cosmetics.currentPet != null) preview.cosmetics.currentPet.gameObject.SetActive(false);
            if (preview.cosmetics.nameTextContainer != null) preview.cosmetics.nameTextContainer.SetActive(false);
            partAnchor = preview.cosmetics.hat.FrontLayer.transform; accessoryAnchor = preview.cosmetics.hat.transform;
            previewBasis = preview.cosmetics.hat.FrontLayer;
        }
        foreach (var slot in new[] { HeroCostumeSlot.Skin, HeroCostumeSlot.Hat, HeroCostumeSlot.Visor })
        {
            var accessory = HeroCostumeCatalog.Resolve(page.Kind, slot, page.Draft.Id(slot));
            if (accessory.Id == HeroCostumeCatalog.DefaultId(page.Kind,slot))
            {
                var frame = HeroPartSprites.Get(page.Kind,slot,"Main:0");
                if (frame == null) continue;
                var lease = HeroPartSprites.Borrow(frame,page.Draft.Color);
                var defaultLayer = new GameObject("PreviewDefault"+slot); defaultLayer.layer = page.Root.layer;
                defaultLayer.transform.SetParent(partAnchor,false);
                int order = slot == HeroCostumeSlot.Skin ? 0 : slot == HeroCostumeSlot.Hat ? 1 : 2;
                defaultLayer.transform.localPosition = new Vector3(frame.X,frame.Y,-.001f*(order+1));
                var sr = defaultLayer.AddComponent<SpriteRenderer>(); sr.sprite = lease.Sprite;
                page.PreviewSprites.Add((sr,frame,lease));
                sr.sharedMaterial = HatManager.Instance.DefaultShader;
                sr.sortingLayerID = previewBasis.sortingLayerID;
                sr.sortingOrder = previewBasis.sortingOrder+order;
                sr.sortingGroupOrder = previewBasis.sortingGroupOrder;
                continue;
            }
            if (accessory.SpritePart is not HeroSpritePart part || Artwork(accessory) is not Sprite sprite) continue;
            var layer = new GameObject("Preview" + slot); layer.layer = page.Root.layer;
            layer.transform.SetParent(accessoryAnchor, false);
            layer.transform.localPosition = new Vector3(part.X, part.Y, -.02f * (slot == HeroCostumeSlot.Hat ? 1 : 2));
            layer.transform.localScale = Vector3.one * part.Scale;
            var renderer = layer.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
            renderer.sortingOrder = previewBasis.sortingOrder + (slot == HeroCostumeSlot.Hat ? 1 : 2);
            renderer.sortingLayerID = previewBasis.sortingLayerID;
            renderer.sortingGroupOrder = previewBasis.sortingGroupOrder;
            renderer.maskInteraction = SpriteMaskInteraction.None;
            if (part.Adaptive) { renderer.sharedMaterial = HatManager.Instance.PlayerMaterial; PlayerMaterial.SetColors(color, renderer); HeroAdaptiveColor.Apply(renderer,page.Draft.Color); page.AdaptiveSprites.Add(renderer); }
        }
        string Summary() => string.Join("\n", new[] { HeroCostumeSlot.Hat, HeroCostumeSlot.Skin, HeroCostumeSlot.Visor }.Select(slot =>
            HeroCostumeWardrobe.SlotName(slot) + ": " + HeroCostumeCatalog.Name(HeroCostumeCatalog.Resolve(page.Kind, slot, page.Draft.Id(slot))))) + "\n" + T("color") + ": " + (page.ShownColor.Length == 0 ? T("originalColor") : page.ShownColor);
        Widget(page, NebulaAPI.GUI.RealtimeText(GUIAlignment.Center, new TextAttribute(Text(w * .38f, .95f, true)) { FontSize = new(2f, 1.8f, 2f) }, Summary,20), rightX, -h * .5f + 1.3f, w * .4f, .95f);
        Widget(page, NebulaAPI.GUI.RawButton(GUIAlignment.Center, Text(w * .26f, .5f), "", _ => {
            HeroCostumeWardrobe.Equip(page.Kind, page.Draft); Draw(page);
        }, margin: .09f), rightX, -h * .5f + .5f, w * .3f, .7f);
        Widget(page,NebulaAPI.GUI.RealtimeText(GUIAlignment.Center,Text(w*.26f,.5f),() => page.Draft.SameAs(HeroCostumeWardrobe.Selected(page.Kind)) ? T("equipped") : T("equip"),20),rightX,-h*.5f+.5f,w*.3f,.7f);
        if (page.ColorMode)
        {
            page.Picker = new HeroWardrobeColorPicker(page.Content.transform,leftX-.35f,-.2f,HeroColorPickerGeometry.Diameter(leftWidth,h),page.Draft.Color,
                (value,commit) => PreviewColor(page,value,commit));
            GUIWidget ColorButton(string label, Action action) => NebulaAPI.GUI.RawButton(GUIAlignment.Center,
                new TextAttribute(Text(leftWidth*.27f,.32f)) { FontSize = new(1.8f,1.5f,1.8f) },label,_ => action(),margin:.04f);
            Widget(page,NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
                ColorButton(T("originalColor"),() => page.Picker.Fixed("")),
                ColorButton(NebulaAPI.Language.Translate("inventory.palette.catalogue"),() => page.Picker.OpenCatalogue()),
                ColorButton(NebulaAPI.Language.Translate("inventory.palette.colorCode"),() => page.Picker.OpenCode(page.Kind))),leftX,-h*.5f+.3f,leftWidth,.42f);
        }
        NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message("Preview: " + page.Kind + "; independent=" + (page.Preview == null) + "; parts=" + page.PreviewSprites.Count + "; color=" + (page.Draft.Color.Length == 0 ? "default" : page.Draft.Color) + "; picker=" + page.ColorMode);
        HeroCostumeWardrobe.BindButtons(page.Content);
        page.Menu.ControllerSelectable.Clear();
        foreach (var button in page.Navigation.Where(b => b != null && b.gameObject.activeInHierarchy)) page.Menu.ControllerSelectable.Add(button);
        foreach (var button in page.Content.GetComponentsInChildren<PassiveButton>(true)) page.Menu.ControllerSelectable.Add(button);
        Tick(page.Menu);
    }
    private static void PreviewColor(Page page, string value, bool commit)
    {
        if (commit)
        {
            page.Draft = page.Draft.WithColor(value);
            NebulaAPI.Logging.NebulaLogger("TanukiHeroWardrobe").Message("Selected transformation color: " + page.Kind + " " + (value.Length == 0 ? "default" : value));
        }
        if (page.ShownColor == value) return;
        page.ShownColor = value;
        for (int i = 0; i < page.PreviewSprites.Count; i++)
        {
            var binding = page.PreviewSprites[i];
            var lease = HeroPartSprites.Borrow(binding.frame,value);
            binding.renderer.sprite = lease.Sprite; binding.lease.Dispose();
            page.PreviewSprites[i] = (binding.renderer,binding.frame,lease);
        }
        foreach (var renderer in page.AdaptiveSprites)
        { renderer.SetPropertyBlock(null); PlayerMaterial.SetColors(page.Menu.PreviewArea.ColorId,renderer); HeroAdaptiveColor.Apply(renderer,value); }
    }
    private static void ReleasePreview(Page page)
    {
        page.Picker?.Dispose(); page.Picker = null;
        foreach (var binding in page.PreviewSprites) binding.lease.Dispose(); page.PreviewSprites.Clear(); page.AdaptiveSprites.Clear();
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
        ReleasePreview(page);
        foreach (var sprite in page.Sprites) sprite.Dispose(); page.Sprites.Clear();
    }
    internal static void Tick(PlayerCustomizationMenu __instance)
    {
        foreach (var key in pages.Where(p => p.Value.Menu == null).Select(p => p.Key).ToArray())
        { var expired = pages[key]; ReleasePreview(expired); foreach (var sprite in expired.Sprites) sprite.Dispose(); if (expired.Root != null) UnityEngine.Object.Destroy(expired.Root); pages.Remove(key); }
        if (!pages.TryGetValue(__instance.GetInstanceID(), out var page)) return;
        if (!HeroCostumeWardrobe.CanConfigure) { Leave(__instance); return; }
        page.Picker?.Tick();
        // Vanilla Update reactivates the shared preview and equip controls. Keep
        // them hidden while this page owns the content area; restore only on Leave.
        foreach (var hidden in page.Hidden) if (hidden.obj != null && hidden.obj.activeSelf) hidden.obj.SetActive(false);
        foreach (var frame in page.Frames) if (frame.renderer != null) frame.renderer.enabled = false;
        if (page.Frame != null) page.Frame.enabled = true;
        // MoreCosmic can refresh body visibility after setting a full-body hat.
        var preview = page.Preview;
        if (preview == null) return;
        if (preview.cosmetics.currentPet != null) preview.cosmetics.currentPet.gameObject.SetActive(false);
        if (HeroCostumeCatalog.Resolve(page.Kind,HeroCostumeSlot.Skin,page.Draft.Skin).Id == HeroCostumeCatalog.DefaultId(page.Kind))
        { preview.cosmetics.hat.FrontLayer.forceRenderingOff = true; preview.cosmetics.hat.BackLayer.forceRenderingOff = true; }
        if (Artwork(HeroCostumeCatalog.Resolve(page.Kind, HeroCostumeSlot.Skin, page.Draft.Skin)) == null) return;
        foreach (var body in preview.cosmetics.bodySprites) body.BodySprite.forceRenderingOff = true;
        foreach (var hand in preview.Hands) if (hand != null) hand.forceRenderingOff = true;
        foreach (var body in preview.OtherBodySprites) if (body != null) body.forceRenderingOff = true;
    }
}
