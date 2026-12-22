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
    private static readonly Dictionary<HeroKind,Dictionary<int,string>> poses = new();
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
    internal static bool HidesProxy(PlayerControl player) => parts.TryGetValue(player.GetInstanceID(),out var group) &&
        group.Any(p => p.driver != null && p.driver.IsActive && !p.disposed);
    private static void RefreshPlayer(PlayerControl player)
    {
        if (!parts.TryGetValue(player.GetInstanceID(),out var group)) return;
        foreach (var part in group) part.Refresh();
    }
    private static Dictionary<int,string> PoseMap(HeroKind kind)
    {
        if (poses.TryGetValue(kind,out var map)) return map;
        map = new();
        string product = CosmicHat.IdToProductId("TanukiBCL_" + (kind == HeroKind.Super ? "SuperHero" : "EvilHero"));
        if (!MoreCosmic.AllHats.TryGetValue(product,out var hat)) return map;
        Add("Main",hat.Main); Add("Move",hat.Move); Add("Climb",hat.Climb); Add("ClimbDown",hat.ClimbDown); Add("EnterVent",hat.EnterVent);
        void Add(string name, CosmicImage? image)
        {
            if (image == null) return;
            for (int i = 0; i < image.GetLength(); i++) { var s = image.GetSprite(i); if (s != null) map[s.GetInstanceID()] = name + ":" + i; }
        }
        poses.Add(kind,map); return map;
    }
    private string Pose()
    {
        if (parts.TryGetValue(player.GetInstanceID(),out var group))
        {
            var basePart = group.FirstOrDefault(p => p.driver != null && p.driver.IsActive);
            if (basePart?.driver?.ZiplineFrame is int zip && zip >= 0) return "Zipline:" + zip;
        }
        var source = player.cosmetics.hat.FrontLayer.sprite;
        if (source != null && PoseMap(kind).TryGetValue(source.GetInstanceID(),out var found)) return found;
        // A custom skin may not use the bundled full-body driver. Match the same
        // native animation groups NoS uses for its cosmetic pose selection.
        var animations = player.MyPhysics?.Animations;
        if (animations == null) return "Main:0";
        var current = animations.Animator.m_currAnim; var groupAnim = animations.group;
        if (current == groupAnim.ClimbUpAnim) return "Climb:" + HeroCostumeMotion.Frame(animations.Animator.NormalizedTime,2);
        if (current == groupAnim.ClimbDownAnim) return "ClimbDown:0";
        if (current == groupAnim.RunAnim) return "Move:" + HeroCostumeMotion.Frame(animations.Animator.NormalizedTime,12);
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
        var frame = HeroPartSprites.Get(kind,slot,Pose());
        renderer.enabled = false;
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
