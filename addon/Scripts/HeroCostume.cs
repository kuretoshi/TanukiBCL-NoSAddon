using System;
using System.Collections.Generic;
using Nebula.Modules.Cosmetics;
using UnityEngine;

namespace TanukiBCL.Roles;

// Every peer applies this locally after the transformation RPC. Saved wardrobe
// items and NoS's registered outfit definitions remain unchanged.
public sealed class HeroCostume : IHeroTransformationCostume
{
    private static readonly Dictionary<int, List<HeroCostume>> owners = new();
    private static readonly Dictionary<int, int> layerOwners = new();
    private readonly Dictionary<int, (SpriteRenderer renderer, bool hidden)> originals;
    private readonly int ownerId, priority, layerId, bitDepth;
    private readonly PlayerControl vanilla;
    private readonly CosmicHat hat;
    private readonly Transform? handSlot;
    private readonly PowerTools.SpriteAnimNodeSync? motionNode;
    private readonly bool motionEnabled;
    private readonly bool bitCostume;
    private readonly BitCharacterNativeVisual? nativeBody;
    private readonly HeroZiplineVisual? ziplinePose;
    private readonly BitCharacterZiplineVisual? bitZipline;
    private bool disposed;
    private float nextCheck;
    private int walkSamples;
    private float walkMinY = float.PositiveInfinity, walkMaxY = float.NegativeInfinity;
    private readonly HashSet<int> walkFrames = new();

    public HeroCostume(PlayerControl vanilla, HeroKind kind) : this(vanilla, kind == HeroKind.Super ? "SuperHero" : "EvilHero") { }
    public HeroCostume(PlayerControl vanilla, string name, bool pixelated = false) : this(vanilla, name, pixelated, null) { }
    public HeroCostume(PlayerControl vanilla, HeroKind kind, string cosmicHatProductId) : this(vanilla, "External", false, cosmicHatProductId) { }
    private HeroCostume(PlayerControl vanilla, string name, bool pixelated, string? cosmicHatProductId)
    {
        this.vanilla = vanilla;
        string id = cosmicHatProductId ?? CosmicHat.IdToProductId("TanukiBCL_" + name);
        if (!MoreCosmic.AllHats.TryGetValue(id, out var registered) || registered.Main?.GetSprite(0) == null)
            throw new InvalidOperationException("Hero MoreCosmic costume is not loaded: " + id);
        hat = registered;
        handSlot = vanilla.transform.Find("HandSlot");
        motionNode = vanilla.cosmetics.hat.SpriteSyncNode;
        motionEnabled = motionNode != null && motionNode.enabled;
        bitCostume = name.StartsWith("BitCharacter", StringComparison.Ordinal);
        bitDepth = bitCostume && int.TryParse(name.Substring("BitCharacter".Length), out var depth) ? depth : 0;
        ownerId = vanilla.GetInstanceID(); priority = bitCostume ? 10 : 100;
        layerId = vanilla.cosmetics.GetInstanceID();
        if (!owners.TryGetValue(ownerId, out var group)) { group = new(); owners.Add(ownerId, group); }
        originals = group.Count == 0 ? new() : group[0].originals;
        if (group.Count > 0) motionEnabled = group[0].motionEnabled;
        group.Add(this);
        layerOwners[layerId] = ownerId;
        try
        {
            if (bitCostume)
            {
                nativeBody = new BitCharacterNativeVisual(vanilla, bitDepth);
                bitZipline = new BitCharacterZiplineVisual(bitDepth);
            }
            else if (cosmicHatProductId == null) ziplinePose = new HeroZiplineVisual(name == "SuperHero" ? HeroKind.Super : HeroKind.Evil);
            if (IsActive) { Apply(); Update(); }
        }
        catch { Dispose(); throw; }
    }
    internal bool IsActive => ReferenceEquals(ActiveOwner(ownerId), this);
    internal Action? AfterVisual;
    internal int ZiplineFrame => ziplinePose?.Active == true ? ziplinePose.FrameIndex : -1;
    private float descentStarted;
    internal int DescentFrame { get; private set; } = -1;
    internal static void AfterCosmeticsUpdate(int id)
    {
        if (!layerOwners.TryGetValue(id, out var owner)) return;
        var active = ActiveOwner(owner);
        active?.LateUpdate();
    }
    private static HeroCostume? ActiveOwner(int id)
    {
        if (!owners.TryGetValue(id, out var group)) return null;
        HeroCostume? active = null;
        foreach (var owner in group)
            if (!owner.disposed && (active == null || owner.priority >= active.priority)) active = owner;
        return active;
    }
    private void Apply()
    {
        // Transfer ownership of the external pooled hand before the new
        // appearance snapshots it, including a hero interrupting bit mode.
        foreach (var owner in owners[ownerId])
        {
            if (ReferenceEquals(owner, this)) continue;
            owner.nativeBody?.Update(false);
            owner.ziplinePose?.Dispose();
            owner.DescentFrame = -1;
            owner.bitZipline?.Dispose();
        }
        var layer = vanilla.cosmetics;
        int color = layer.ColorId;
        layer.SetSkin(CosmeticsLayer.EMPTY_SKIN_ID, color);
        layer.SetVisor(CosmeticsLayer.EMPTY_VISOR_ID, color);
        if (nativeBody == null) layer.SetHat(hat.MyHat, color);
        else layer.SetHat(CosmeticsLayer.EMPTY_HAT_ID, color);
        Virial.NebulaAPI.Logging.NebulaLogger("TanukiHero").Message(
            (nativeBody == null ? "MoreCosmic costume applied: " : "Native bit body applied: ") + hat.ProductId);
    }
    public void Update()
    {
        if (disposed || !IsActive || vanilla == null || vanilla.cosmetics == null) return;
        // The body is outside CosmeticsLayer, and its active renderer can change.
        // Instance IDs keep repeated IL2CPP wrappers from replacing the snapshot.
        foreach (var sprite in vanilla.cosmetics.bodySprites) Hide(sprite.BodySprite);
        if (handSlot != null)
            foreach (var renderer in handSlot.GetComponentsInChildren<SpriteRenderer>(true)) Hide(renderer);
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .1f;
        var layer = vanilla.cosmetics;
        string expected = nativeBody == null ? hat.ProductId : CosmeticsLayer.EMPTY_HAT_ID;
        if (layer.hat.Hat == null || layer.hat.Hat.ProductId != expected) Apply();
    }
    public void LateUpdate()
    {
        try { ApplyLate(); }
        finally { AfterVisual?.Invoke(); }
    }
    private void ApplyLate()
    {
        if (disposed || !IsActive || vanilla == null || vanilla.MyPhysics == null)
        {
            if (!disposed) nativeBody?.Update(false);
            DescentFrame = -1;
            ziplinePose?.Dispose();
            bitZipline?.Dispose();
            return;
        }
        if (nativeBody != null)
        {
            bool hanging = bitZipline?.TryApply(vanilla) == true;
            nativeBody.Update(!hanging);
            RestoreMotion();
            return;
        }
        bool wasZipline = ziplinePose?.Active == true;
        if (ziplinePose?.TryApply(vanilla) == true)
        {
            DescentFrame = -1;
            if (motionNode != null) motionNode.enabled = false;
            return;
        }
        if (wasZipline)
            vanilla.cosmetics.hat.transform.localPosition = new Vector3(0, .575f, vanilla.cosmetics.hat.transform.localPosition.z);
        var animations = vanilla.MyPhysics.Animations;
        // Only the two bundled heroes have these strips. Keep the native
        // ladder attachment and drive all visible parts from the same phase.
        if (ziplinePose != null && animations.Animator.m_currAnim == animations.group.ClimbDownAnim)
        {
            RestoreMotion();
            if (DescentFrame < 0) descentStarted = Time.unscaledTime;
            DescentFrame = HeroCostumeMotion.TimedFrame(Time.unscaledTime - descentStarted, HeroCostumeMotion.DescentFrames);
            if (hat.ClimbDown != null) vanilla.cosmetics.hat.FrontLayer.sprite = hat.ClimbDown.GetSprite(DescentFrame);
            return;
        }
        DescentFrame = -1;
        if (ziplinePose != null && animations.Animator.m_currAnim == animations.group.ClimbUpAnim)
        {
            RestoreMotion();
            int frameIndex = HeroCostumeMotion.Frame(animations.Animator.NormalizedTime, HeroCostumeMotion.ClimbFrames);
            if (hat.Climb != null) vanilla.cosmetics.hat.FrontLayer.sprite = hat.Climb.GetSprite(frameIndex);
            return;
        }
        // Even the no-bounce hat node moves vertically through the run cycle.
        // Anchor the hero's full-body artwork at the stationary origin.
        // Release the native node immediately for idle, ladder and vent states.
        if (!animations.IsPlayingRunAnimation())
        {
            RestoreMotion();
            return;
        }
        var layer = vanilla.cosmetics;
        if (motionNode == null) return;
        // The twelve poses already contain the torso step and fluttering
        // cape. Do not add the full hat-node bob on top of that artwork.
        motionNode.enabled = false;
        // NoS's normal idle cosmetic node is at y=.575 (also used by its fixed
        // visor). defaultHatVisorPosition is zero in-game, not that idle origin.
        var position = new Vector3(0f, .575f, 0f) + (layer.FlipX ? motionNode.flipOffset : motionNode.normalOffset);
        position.z = layer.hat.transform.localPosition.z;
        layer.hat.transform.localPosition = position;
        layer.hat.transform.localRotation = Quaternion.identity;
        layer.hat.FrontLayer.flipX = layer.FlipX;
        layer.hat.BackLayer.flipX = layer.FlipX;
        // Apply after NoS too: its first-state reset would otherwise briefly
        // show frame zero when entering the walk in the middle of a cycle.
        if (hat.Move != null)
            layer.hat.FrontLayer.sprite = hat.Move.GetSprite(HeroCostumeMotion.Frame(
                vanilla.MyPhysics.Animations.Animator.NormalizedTime, hat.Move.GetLength()));
        walkSamples++;
        walkMinY = Mathf.Min(walkMinY, position.y);
        walkMaxY = Mathf.Max(walkMaxY, position.y);
        var frame = layer.hat.FrontLayer.sprite;
        if (frame != null) walkFrames.Add(frame.GetInstanceID());
    }
    private void RestoreMotion()
    {
        if (motionNode != null) motionNode.enabled = motionEnabled;
    }
    private void Hide(SpriteRenderer renderer)
    {
        if (renderer == null) return;
        int id = renderer.GetInstanceID();
        if (!originals.ContainsKey(id)) originals.Add(id, (renderer, renderer.forceRenderingOff));
        renderer.forceRenderingOff = true;
    }
    public void Dispose()
    {
        if (disposed) return;
        bool active = IsActive;
        AfterVisual = null;
        disposed = true;
        nativeBody?.Dispose();
        ziplinePose?.Dispose();
        bitZipline?.Dispose();
        if (owners.TryGetValue(ownerId, out var group)) group.Remove(this);
        var next = ActiveOwner(ownerId);
        if (next != null) { if (active) next.Apply(); return; }
        owners.Remove(ownerId);
        layerOwners.Remove(layerId);
        RestoreMotion();
        if (walkSamples > 0)
            Virial.NebulaAPI.Logging.NebulaLogger("TanukiHero").Message($"Walk: {hat.ProductId}, samples={walkSamples}, moveFrames={walkFrames.Count}, attachmentY={walkMinY:F4}..{walkMaxY:F4}");
        foreach (var entry in originals.Values)
            if (entry.renderer != null) entry.renderer.forceRenderingOff = entry.hidden;
        originals.Clear();
        if (vanilla == null || vanilla.Data == null || vanilla.cosmetics == null) return;
        // Read NoS's current outfit so another ability's changes are preserved.
        var outfit = vanilla.CurrentOutfit;
        vanilla.cosmetics.SetHat(outfit.HatId, outfit.ColorId);
        vanilla.cosmetics.SetVisor(outfit.VisorId, outfit.ColorId);
        vanilla.cosmetics.SetSkin(outfit.SkinId, outfit.ColorId);
        Virial.NebulaAPI.Logging.NebulaLogger("TanukiHero").Message("Restored normal costume: " + outfit.HatId + " / " + outfit.SkinId);
    }
}
