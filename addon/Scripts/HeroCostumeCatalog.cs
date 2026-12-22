using System;
using System.Collections.Generic;
using System.Linq;
using Nebula.Modules.Cosmetics;
using UnityEngine;
using Virial;

namespace TanukiBCL.Roles;

/// <summary>Dedicated hero costume slots. Ordinary wardrobe items are never listed automatically.</summary>
public enum HeroCostumeSlot { Hat, Skin, Visor }

public sealed class HeroCostumeSelection
{
    public string Skin { get; }
    public string Hat { get; }
    public string Visor { get; }
    public string Color { get; }
    public HeroCostumeSelection(string skin, string hat, string visor, string color = "") { Skin = skin; Hat = hat; Visor = visor; Color = HeroCostumeColor.Normalize(color); }
    public string Id(HeroCostumeSlot slot) => slot switch { HeroCostumeSlot.Hat => Hat, HeroCostumeSlot.Visor => Visor, _ => Skin };
    public HeroCostumeSelection With(HeroCostumeSlot slot, string id) => new(slot == HeroCostumeSlot.Skin ? id : Skin,
        slot == HeroCostumeSlot.Hat ? id : Hat, slot == HeroCostumeSlot.Visor ? id : Visor, Color);
    public HeroCostumeSelection WithColor(string color) => new(Skin, Hat, Visor, color);
    public bool SameAs(HeroCostumeSelection other) => Skin == other.Skin && Hat == other.Hat && Visor == other.Visor && Color == other.Color;
    public string Encode() => Skin + "|" + Hat + "|" + Visor + "|" + Color;
    public static HeroCostumeSelection Decode(HeroKind kind, string? value)
    {
        if (value == null || value.Length > 320) return Default(kind);
        var fields = value.Split('|');
        return fields.Length == 4 ? FromWire(kind, fields[0], fields[1], fields[2], fields[3]) : Default(kind);
    }
    public static HeroCostumeSelection Default(HeroKind kind) => new(HeroCostumeCatalog.DefaultId(kind),
        HeroCostumeCatalog.DefaultId(kind, HeroCostumeSlot.Hat), HeroCostumeCatalog.DefaultId(kind, HeroCostumeSlot.Visor));
    // Keep valid unknown IDs on the wire; each receiving peer resolves missing packs locally.
    public static HeroCostumeSelection FromWire(HeroKind kind, string skin, string hat, string visor, string color = "") => new(
        HeroCostumeCatalog.ValidId(skin) ? skin : HeroCostumeCatalog.DefaultId(kind),
        HeroCostumeCatalog.ValidId(hat) ? hat : HeroCostumeCatalog.DefaultId(kind, HeroCostumeSlot.Hat),
        HeroCostumeCatalog.ValidId(visor) ? visor : HeroCostumeCatalog.DefaultId(kind, HeroCostumeSlot.Visor), color);
}

/// <summary>A player-owned appearance. Implementations restore their changes on Dispose.</summary>
public interface IHeroTransformationCostume : IDisposable { void Update(); void LateUpdate(); }

internal sealed class HeroSpritePart
{
    private readonly Func<Sprite?> loader;
    private Sprite? cached;
    internal readonly float X, Y, Scale;
    internal readonly bool Adaptive;
    internal HeroSpritePart(Func<Sprite?> loader, float x, float y, float scale, bool adaptive)
    { this.loader = loader; X = x; Y = y; Scale = scale; Adaptive = adaptive; }
    internal Sprite? Sprite => cached != null ? cached : cached = loader();
}

public sealed class HeroCostumeOption
{
    public string Id { get; }
    public HeroKind Kind { get; }
    public HeroCostumeSlot Slot { get; }
    public string DisplayName { get; }
    public string? PreviewHatProductId { get; }
    internal HeroSpritePart? SpritePart { get; set; }
    internal Func<PlayerControl, IHeroTransformationCostume> Create { get; }
    internal Func<bool> Available { get; }
    internal HeroCostumeOption(HeroKind kind, HeroCostumeSlot slot, string id, string name, Func<PlayerControl, IHeroTransformationCostume> create, Func<bool> available, string? previewHatProductId = null)
    { Slot = slot; PreviewHatProductId = previewHatProductId; Kind = kind; Id = id; DisplayName = name; Create = create; Available = available; }
}

/// <summary>Registration is explicit per hero and slot; cosmetic inventory is not imported.</summary>
public static class HeroCostumeCatalog
{
    public const string DefaultSuper = "tanuki:super-default", DefaultEvil = "tanuki:evil-default";
    private static readonly Dictionary<string, HeroCostumeOption> entries = new(StringComparer.Ordinal);
    static HeroCostumeCatalog()
    {
        foreach (var kind in new[] { HeroKind.Super, HeroKind.Evil })
        {
            entries.Add(DefaultId(kind), new(kind, HeroCostumeSlot.Skin, DefaultId(kind), "", player => new HeroCostume(player, kind), () => true,
                CosmicHat.IdToProductId("TanukiBCL_" + (kind == HeroKind.Super ? "SuperHero" : "EvilHero"))));
            foreach (var slot in new[] { HeroCostumeSlot.Hat, HeroCostumeSlot.Visor })
                entries.Add(DefaultId(kind, slot), new(kind, slot, DefaultId(kind, slot), "", player => new HeroDefaultPart(player, kind, slot), () => true));
        }
    }
    public static string DefaultId(HeroKind kind) => kind == HeroKind.Super ? DefaultSuper : DefaultEvil;
    public static string DefaultId(HeroKind kind, HeroCostumeSlot slot) => slot == HeroCostumeSlot.Skin ? DefaultId(kind)
        : "tanuki:" + (kind == HeroKind.Super ? "super" : "evil") + (slot == HeroCostumeSlot.Hat ? "-hat-default" : "-visor-default");
    // Existing full-body registrations are skins, including previously saved preferences.
    public static bool Register(HeroKind kind, string id, string displayName, Func<PlayerControl, IHeroTransformationCostume> create, Func<bool>? available = null)
        => Register(kind, id, displayName, create, available, null);
    public static bool Register(HeroKind kind, string id, string displayName, Func<PlayerControl, IHeroTransformationCostume> create, Func<bool>? available, string? previewHatProductId)
        => RegisterPart(kind, HeroCostumeSlot.Skin, id, displayName, create, available, previewHatProductId);
    public static bool RegisterPart(HeroKind kind, HeroCostumeSlot slot, string id, string displayName, Func<PlayerControl, IHeroTransformationCostume> create,
        Func<bool>? available = null, string? previewHatProductId = null)
    {
        if (previewHatProductId != null && (slot != HeroCostumeSlot.Skin || string.IsNullOrWhiteSpace(previewHatProductId) || previewHatProductId.Length > 256 || previewHatProductId.Any(char.IsControl))) return false;
        if (kind is not (HeroKind.Super or HeroKind.Evil) || slot is not (HeroCostumeSlot.Hat or HeroCostumeSlot.Skin or HeroCostumeSlot.Visor) ||
            !ValidId(id) || string.IsNullOrWhiteSpace(displayName) || displayName.Length > 64 || displayName.Any(c => char.IsControl(c) || c is '<' or '>') ||
            create == null || entries.Count >= 128 || entries.ContainsKey(id)) return false;
        entries.Add(id, new(kind, slot, id, displayName, create, available ?? (() => true), previewHatProductId));
        return true;
    }
    /// <summary>A dedicated static hat/visor overlay. Offsets are relative to the hero's full-body hat node, in Unity units.</summary>
    public static bool RegisterSpritePart(HeroKind kind, HeroCostumeSlot slot, string id, string displayName, Func<Sprite?> sprite,
        float offsetX, float offsetY, float scale = 1f, bool adaptive = false)
    {
        if (slot is not (HeroCostumeSlot.Hat or HeroCostumeSlot.Visor) || sprite == null || !float.IsFinite(offsetX) || !float.IsFinite(offsetY) ||
            Math.Abs(offsetX) > 4 || Math.Abs(offsetY) > 4 || !float.IsFinite(scale) || scale < .01f || scale > 8f) return false;
        var part = new HeroSpritePart(sprite, offsetX, offsetY, scale, adaptive);
        if (!RegisterPart(kind, slot, id, displayName, player => new HeroCostumeOverlay(player, slot, part), () => part.Sprite != null)) return false;
        entries[id].SpritePart = part;
        return true;
    }
    public static bool RegisterMoreCosmic(HeroKind kind, string id, string displayName, string cosmicHatProductId)
    {
        if (string.IsNullOrWhiteSpace(cosmicHatProductId) || cosmicHatProductId.Length > 256 || cosmicHatProductId.Any(char.IsControl)) return false;
        return Register(kind, id, displayName, player => new HeroCostume(player, kind, cosmicHatProductId),
            () => MoreCosmic.AllHats.TryGetValue(cosmicHatProductId, out var hat) && hat.Main?.GetSprite(0) != null, cosmicHatProductId);
    }
    public static bool ValidId(string? id) => id is { Length: > 0 and <= 96 } && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-' or ':');
    private static bool Available(HeroCostumeOption option) { try { return option.Available(); } catch { return false; } }
    public static HeroCostumeOption[] For(HeroKind kind) => For(kind, HeroCostumeSlot.Skin);
    public static HeroCostumeOption[] For(HeroKind kind, HeroCostumeSlot slot) => entries.Values.Where(e => e.Kind == kind && e.Slot == slot && Available(e))
        .OrderBy(e => e.Id == DefaultId(kind, slot) ? 0 : 1).ThenBy(e => e.Id, StringComparer.Ordinal).ToArray();
    public static HeroCostumeOption Resolve(HeroKind kind, string? id) => Resolve(kind, HeroCostumeSlot.Skin, id);
    public static HeroCostumeOption Resolve(HeroKind kind, HeroCostumeSlot slot, string? id) => ValidId(id) && entries.TryGetValue(id!, out var option) &&
        option.Kind == kind && option.Slot == slot && Available(option) ? option : entries[DefaultId(kind, slot)];
    public static string Name(HeroCostumeOption option) => option.Id == DefaultId(option.Kind, option.Slot)
        ? NebulaAPI.Language.Translate("tanuki.heroCostume." + (option.Kind == HeroKind.Super ? "defaultSuper" : "defaultEvil")) : option.DisplayName;
    public static IHeroTransformationCostume Create(PlayerControl player, HeroKind kind, string? id) => CreatePart(player, kind, HeroCostumeSlot.Skin, id);
    private static IHeroTransformationCostume CreatePart(PlayerControl player, HeroKind kind, HeroCostumeSlot slot, string? id, bool splitDefault = false)
    {
        var option = Resolve(kind, slot, id);
        try { return splitDefault && option.Id == DefaultId(kind, slot) ? new HeroDefaultPart(player, kind, slot) : option.Create(player) ?? throw new InvalidOperationException("Costume factory returned null."); }
        catch (Exception ex) when (option.Id != DefaultId(kind, slot))
        {
            NebulaAPI.Logging.NebulaLogger("TanukiHero").Error("Costume " + option.Id + " failed; using slot default. " + ex);
            return splitDefault ? new HeroDefaultPart(player, kind, slot) : entries[DefaultId(kind, slot)].Create(player);
        }
    }
    public static IHeroTransformationCostume CreateAppearance(PlayerControl player, HeroKind kind, HeroCostumeSelection selection)
    {
        var made = new List<IHeroTransformationCostume>();
        var color = HeroAppearanceColor.Begin(player, selection.Color);
        try
        {
            made.Add(color);
            foreach (var slot in new[] { HeroCostumeSlot.Skin, HeroCostumeSlot.Hat, HeroCostumeSlot.Visor }) made.Add(CreatePart(player, kind, slot, selection.Id(slot), true));
            return new HeroCompositeCostume(made.ToArray());
        }
        catch { for (int i = made.Count - 1; i >= 0; i--) try { made[i].Dispose(); } catch { } color.Dispose(); throw; }
    }
    /// <summary>The owner's selected transformation color (#RRGGBB), or empty for the role's original colors. Available to dedicated costume factories.</summary>
    public static string TransformationColor(PlayerControl player) => HeroAppearanceColor.Get(player);
}

internal sealed class HeroCompositeCostume : IHeroTransformationCostume
{
    private readonly IHeroTransformationCostume[] parts;
    private bool disposed;
    internal HeroCompositeCostume(IHeroTransformationCostume[] parts) { this.parts = parts; }
    public void Update() { if (!disposed) foreach (var part in parts) part.Update(); }
    public void LateUpdate() { if (!disposed) foreach (var part in parts) part.LateUpdate(); }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        // A failing external part must not prevent restoring the remaining parts.
        for (int i = parts.Length - 1; i >= 0; i--)
            try { parts[i].Dispose(); } catch (Exception ex) { NebulaAPI.Logging.NebulaLogger("TanukiHero").Error("Costume cleanup: " + ex); }
    }
}
