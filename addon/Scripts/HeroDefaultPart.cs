using System.Collections.Generic;
using System.Linq;
using Nebula.Modules.Cosmetics;
using UnityEngine;

namespace TanukiBCL.Roles;

// The original MoreCosmic costume drives the native pose/zipline attachment but
// is not drawn. Actual skin, helmet and visor pixels live in independent layers.
internal sealed class HeroDefaultPart : IHeroTransformationCostume
{
    private static readonly Dictionary<int,List<HeroDefaultPart>> parts = new();
    private readonly PlayerControl player;
    private readonly HeroKind kind;
    private readonly HeroCostumeSlot slot;
    private readonly GameObject root;
    private readonly SpriteRenderer renderer;
    private readonly string color;
    private readonly HeroCostume? driver;
    private readonly bool frontHidden, backHidden;
    private HeroPartSprites.Lease? sprite;
    private readonly MaterialPropertyBlock properties = new();
    private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
    private bool disposed;
    internal HeroDefaultPart(PlayerControl player, HeroKind kind, HeroCostumeSlot slot)
    {
        this.player = player; this.kind = kind; this.slot = slot;
        color = HeroCostumeCatalog.TransformationColor(player);
        root = new GameObject("TanukiHeroDefault" + slot); root.layer = player.gameObject.layer;
        renderer = root.AddComponent<SpriteRenderer>(); renderer.enabled = false;
        root.transform.SetParent(player.cosmetics.hat.FrontLayer.transform,false);
        int id = player.GetInstanceID();
        if (!parts.TryGetValue(id,out var group)) parts.Add(id,group = new());
        group.Add(this);
        try
        {
            if (slot == HeroCostumeSlot.Skin)
            {
                driver = new HeroCostume(player,kind);
                frontHidden = player.cosmetics.hat.FrontLayer.forceRenderingOff;
                backHidden = player.cosmetics.hat.BackLayer.forceRenderingOff;
                driver.AfterVisual = () => RefreshPlayer(player);
            }
            LateUpdate();
        }
        catch { Dispose(); throw; }
    }
    private static HeroDefaultPart? ActiveSkin(PlayerControl player) =>
        parts.TryGetValue(player.GetInstanceID(), out var group)
            ? group.FirstOrDefault(p => !p.disposed && p.driver != null && p.driver.IsActive)
            : null;
    internal static Vector2 AccessoryOffset(PlayerControl player, out bool hidesProxy, out bool rear)
    {
        var skin = ActiveSkin(player);
        hidesProxy = skin != null;
        rear = false;
        if (skin == null) return default;
        var pose = skin.Pose();
        rear = pose.StartsWith("Climb");
        return rear || pose.StartsWith("Move:") || pose.StartsWith("Zipline:")
            ? HeroPartSprites.HeadOffset(skin.kind, pose) : default;
    }
    private static void RefreshPlayer(PlayerControl player)
    {
        if (!parts.TryGetValue(player.GetInstanceID(),out var group)) return;
        foreach (var part in group) part.Refresh();
    }
    private string Pose()
    {
        var basePart = ActiveSkin(player);
        if (basePart?.driver?.ZiplineFrame is int zip && zip >= 0) return "Zipline:" + zip;
        // Read the current native animation directly. Building a sprite-to-pose
        // map here decoded every proxy pose on the first transformation.
        var animations = player.MyPhysics?.Animations;
        if (animations == null) return "Main:0";
        var current = animations.Animator.m_currAnim; var groupAnim = animations.group;
        if (current == groupAnim.ClimbUpAnim) return "Climb:" + HeroCostumeMotion.Frame(animations.Animator.NormalizedTime, HeroCostumeMotion.ClimbFrames);
        if (current == groupAnim.ClimbDownAnim) return "ClimbDown:" + System.Math.Max(0, basePart?.driver?.DescentFrame ?? 0);
        // External full-body costumes own their motion. Keep the original
        // idle attachment for any default accessories used with those skins.
        if (current == groupAnim.RunAnim && basePart != null) return "Move:" + HeroCostumeMotion.Frame(animations.Animator.NormalizedTime,12);
        if (current == groupAnim.EnterVentAnim || current == groupAnim.ExitVentAnim) return "EnterVent:0";
        return "Main:0";
    }
    private void Refresh()
    {
        if (disposed || player == null || player.cosmetics == null) return;
        var basis = player.cosmetics.hat.FrontLayer;
        bool active = driver == null || driver.IsActive;
        if (driver != null && active)
        {
            basis.forceRenderingOff = true;
            player.cosmetics.hat.BackLayer.forceRenderingOff = true;
        }
        renderer.enabled = false;
        var pose = Pose();
        // The rear-facing strips contain no glass. Avoid decoding a full
        // transparent 13-cell texture when someone first reaches a ladder.
        if (slot == HeroCostumeSlot.Visor && pose.StartsWith("Climb")) return;
        var frame = HeroPartSprites.Get(kind,slot,pose);
        if (frame == null) return;
        if (!ReferenceEquals(sprite?.Frame,frame) || sprite!.Sprite == null || sprite.Sprite.texture == null)
        {
            var next = HeroPartSprites.Borrow(frame,color);
            renderer.sprite = next.Sprite; sprite?.Dispose(); sprite = next;
        }
        int order = slot == HeroCostumeSlot.Skin ? 0 : slot == HeroCostumeSlot.Hat ? 1 : 2;
        root.transform.localPosition = new Vector3(basis.flipX ? -frame.X : frame.X, basis.flipY ? -frame.Y : frame.Y, -.001f * (order+1));
        renderer.flipX = basis.flipX; renderer.flipY = basis.flipY;
        renderer.sharedMaterial = HatManager.Instance.DefaultShader;
        basis.GetPropertyBlock(properties); properties.SetTexture(MainTexture,sprite!.Sprite.texture); renderer.SetPropertyBlock(properties);
        renderer.color = basis.color;
        renderer.sortingLayerID = basis.sortingLayerID; renderer.sortingOrder = basis.sortingOrder + order;
        renderer.sortingGroupOrder = basis.sortingGroupOrder; renderer.maskInteraction = basis.maskInteraction;
        renderer.enabled = active && basis.enabled && player.cosmetics.Visible && basis.gameObject.activeInHierarchy && player.Data != null && !player.Data.IsDead && !player.inVent;
    }
    public void Update() { driver?.Update(); LateUpdate(); }
    public void LateUpdate() { if (disposed) return; if (driver != null) driver.LateUpdate(); else Refresh(); }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        int id = player.GetInstanceID();
        if (parts.TryGetValue(id,out var group)) { group.Remove(this); if (group.Count == 0) parts.Remove(id); }
        if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
        sprite?.Dispose(); sprite = null;
        if (driver != null)
        {
            driver.AfterVisual = null;
            if (player != null && player.cosmetics != null)
            { player.cosmetics.hat.FrontLayer.forceRenderingOff = frontHidden; player.cosmetics.hat.BackLayer.forceRenderingOff = backHidden; }
            driver.Dispose();
        }
    }
}
