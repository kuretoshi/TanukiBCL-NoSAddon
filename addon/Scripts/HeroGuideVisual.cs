using System;
using System.Collections.Generic;
using AmongUs.Data;
using Nebula.Modules.Cosmetics;
using Nebula.Utilities;
using UnityEngine;
using Image = Virial.Media.Image;

namespace TanukiBCL.Roles;

// One atlas per local hero. NoS can keep a Tips document around after the wardrobe
// closes, so resolve the equipped outfit when its image views are instantiated.
internal sealed class HeroGuideVisual
{
    internal const int WalkFrames = 12;
    internal static readonly HeroGuideVisual Super = new(HeroKind.Super), Evil = new(HeroKind.Evil);
    private readonly HeroKind kind;
    private readonly Image[] poses = new Image[WalkFrames + 1];
    private HeroCostumeSelection? equipped;
    private int playerColor = -1;
    private Sprite[] frames = Array.Empty<Sprite>();
    private int failedFrame = -1;

    private HeroGuideVisual(HeroKind kind)
    {
        this.kind = kind;
        for (int i = 0; i < poses.Length; i++)
        {
            int index = i;
            poses[i] = new WrapSpriteLoader(() => Resolve(index));
        }
    }
    internal Image Idle => poses[0];
    internal Image Walk(int frame) => poses[1 + frame];

    private Sprite Resolve(int index)
    {
        var selection = HeroCostumeWardrobe.Selected(kind);
        int color = PlayerControl.LocalPlayer?.cosmetics?.ColorId ?? DataManager.Player.Customization.Color;
        if (playerColor == color && equipped?.SameAs(selection) == true && VoiceRoleIcons.IsAlive(frames[index]))
            return frames[index];

        if (failedFrame != Time.frameCount)
        {
            try
            {
                var next = Bake(selection, color);
                var old = frames;
                frames = next;
                equipped = selection;
                playerColor = color;
                Texture2D? previous = null;
                foreach (var sprite in old)
                {
                    if (sprite == null) continue;
                    previous ??= sprite.texture;
                    UnityEngine.Object.Destroy(sprite);
                }
                if (previous != null) UnityEngine.Object.Destroy(previous);
                return frames[index];
            }
            catch (Exception ex)
            {
                failedFrame = Time.frameCount;
                Virial.NebulaAPI.Logging.NebulaLogger("TanukiHero").Error("Costume preview: " + ex);
            }
        }
        // The unsplit MoreCosmic suit is available even if a part pack is still loading.
        var id = HeroCostumeCatalog.Resolve(kind, HeroCostumeCatalog.DefaultId(kind)).PreviewHatProductId;
        return id != null && MoreCosmic.AllHats.TryGetValue(id, out var fallback) ? fallback.Main?.GetSprite(0)! : null!;
    }

    private Sprite[] Bake(HeroCostumeSelection selection, int color)
    {
        const int side = 4;
        var root = new GameObject("TanukiHeroGuide");
        var leases = new List<HeroPartSprites.Lease>();
        try
        {
            root.layer = LayerMask.NameToLayer("Objects");
            var slots = new[] { HeroCostumeSlot.Skin, HeroCostumeSlot.Hat, HeroCostumeSlot.Visor };
            var options = Array.ConvertAll(slots, slot => HeroCostumeCatalog.Resolve(kind, slot, selection.Id(slot)));
            var cells = new Transform[poses.Length];
            Bounds? bounds = null;
            for (int i = 0; i < cells.Length; i++)
            {
                string pose = i == 0 ? "Main:0" : "Move:" + (i - 1);
                var cell = cells[i] = new GameObject(pose).transform;
                cell.SetParent(root.transform, false);
                for (int j = 0; j < options.Length; j++)
                {
                    var option = options[j];
                    var obj = new GameObject(option.Slot.ToString());
                    obj.layer = root.layer;
                    obj.transform.SetParent(cell, false);
                    var renderer = obj.AddComponent<SpriteRenderer>();
                    renderer.sortingOrder = j;
                    SetPart(renderer, option, selection.Color, color, pose, i,
                        options[0].Id == HeroCostumeCatalog.DefaultId(kind), leases);
                    if (renderer.sprite == null) continue;
                    var combined = bounds ?? renderer.bounds;
                    combined.Encapsulate(renderer.bounds);
                    bounds = combined;
                }
            }
            if (!bounds.HasValue) throw new InvalidOperationException("No visible hero costume.");
            // Share the same origin across every pose so cape movement cannot shake the body.
            var box = bounds.Value;
            float span = Mathf.Max(box.size.x, box.size.y) * 1.06f;
            for (int i = 0; i < cells.Length; i++)
                cells[i].localPosition = new Vector3((i % side - 1.5f) * span, (i / side - 1.5f) * span, -512) - box.center;
            return GuideSpriteAtlas.Capture(root.layer, side, 160, span, cells.Length);
        }
        finally
        {
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
            foreach (var lease in leases) lease.Dispose();
        }
    }

    private void SetPart(SpriteRenderer renderer, HeroCostumeOption option, string tint, int color,
        string pose, int index, bool defaultSkin, List<HeroPartSprites.Lease> leases)
    {
        bool adaptive = false;
        if (option.Id != HeroCostumeCatalog.DefaultId(kind, option.Slot) &&
            option.PreviewHatProductId is string id && MoreCosmic.AllHats.TryGetValue(id, out var hat))
        {
            var move = hat.Move;
            renderer.sprite = index > 0 && move != null && move.GetLength() > 0
                ? move.GetSprite((index - 1) * move.GetLength() / WalkFrames) : hat.Main?.GetSprite(0);
            adaptive = hat.Adaptive;
        }
        else if (option.SpritePart is HeroSpritePart part && part.Sprite is Sprite sprite)
        {
            var offset = defaultSkin ? HeroPartSprites.HeadOffset(kind, pose) : default;
            renderer.sprite = sprite;
            renderer.transform.localPosition = new Vector3(part.X + offset.x, part.Y + offset.y, 0);
            renderer.transform.localScale = Vector3.one * part.Scale;
            adaptive = part.Adaptive;
        }
        else
        {
            var frame = HeroPartSprites.Get(kind, option.Slot, pose) ?? HeroPartSprites.Get(kind, option.Slot, "Main:0");
            if (frame == null) return;
            var lease = HeroPartSprites.Borrow(frame, tint);
            leases.Add(lease);
            renderer.sprite = lease.Sprite;
            renderer.transform.localPosition = new Vector3(frame.X, frame.Y, 0);
        }
        if (!adaptive) return;
        renderer.sharedMaterial = HatManager.Instance.PlayerMaterial;
        PlayerMaterial.SetColors(color, renderer);
        HeroAdaptiveColor.Apply(renderer, tint);
    }
}
