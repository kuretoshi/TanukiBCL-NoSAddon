using System;
using UnityEngine;

namespace TanukiBCL.Roles;

// Dedicated hero accessory overlay. The base full-body hero owns the native hat;
// a separate renderer allows an accessory without replacing that body sprite.
internal sealed class HeroCostumeOverlay : IHeroTransformationCostume
{
    private readonly PlayerControl player;
    private readonly HeroCostumeSlot slot;
    private readonly HeroSpritePart part;
    private readonly GameObject root;
    private readonly SpriteRenderer renderer;
    private bool disposed;
    internal HeroCostumeOverlay(PlayerControl player, HeroCostumeSlot slot, HeroSpritePart part)
    {
        this.player = player; this.slot = slot; this.part = part;
        var sprite = part.Sprite ?? throw new InvalidOperationException("Hero accessory sprite is unavailable.");
        root = new GameObject("TanukiHero" + slot); root.layer = player.gameObject.layer;
        root.transform.SetParent(player.cosmetics.hat.transform, false);
        renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        try
        {
            if (part.Adaptive)
            {
                renderer.sharedMaterial = player.cosmetics.hat.FrontLayer.sharedMaterial;
                PlayerMaterial.SetColors(player.cosmetics.ColorId, renderer);
                HeroAdaptiveColor.Apply(renderer,HeroCostumeCatalog.TransformationColor(player));
            }
            Update();
        }
        catch { UnityEngine.Object.Destroy(root); throw; }
    }
    public void Update() => LateUpdate();
    public void LateUpdate()
    {
        if (disposed || player == null || player.cosmetics == null) return;
        var basis = player.cosmetics.hat.FrontLayer;
        bool flip = player.cosmetics.FlipX;
        var offset = HeroDefaultPart.AccessoryOffset(player, out bool hidesProxy, out bool rear);
        float x = part.X + offset.x;
        root.transform.localPosition = new Vector3(flip ? -x : x, part.Y + offset.y, -.02f * (slot == HeroCostumeSlot.Hat ? 1 : 2));
        root.transform.localScale = Vector3.one * part.Scale;
        renderer.flipX = flip;
        renderer.sortingLayerID = basis.sortingLayerID;
        renderer.sortingOrder = basis.sortingOrder + (slot == HeroCostumeSlot.Hat ? 1 : 2);
        renderer.sortingGroupOrder = basis.sortingGroupOrder;
        renderer.maskInteraction = basis.maskInteraction;
        renderer.color = basis.color;
        renderer.forceRenderingOff = (basis.forceRenderingOff && !hidesProxy) || !basis.enabled
            || (rear && slot == HeroCostumeSlot.Visor);
        root.SetActive(basis.gameObject.activeInHierarchy && player.Data != null && !player.Data.IsDead && !player.inVent);
    }
    public void Dispose() { if (disposed) return; disposed = true; if (root != null) UnityEngine.Object.Destroy(root); }
}

internal static class HeroAdaptiveColor
{
    internal static void Apply(SpriteRenderer renderer, string value)
    {
        string color = HeroCostumeColor.Normalize(value);
        if (color.Length == 0) return;
        var rgb = HeroCostumeColor.Rgb(color);
        var body = new Color(rgb.r/255f,rgb.g/255f,rgb.b/255f,1);
        var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block);
        block.SetColor(PlayerMaterial.BodyColor,body);
        block.SetColor(PlayerMaterial.BackColor,new Color(body.r*.5f,body.g*.5f,body.b*.5f,1));
        renderer.SetPropertyBlock(block);
    }
}
