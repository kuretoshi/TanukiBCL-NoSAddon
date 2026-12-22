using System;
using System.Collections.Generic;
using System.Linq;
using Nebula.Modules.Cosmetics;
using Virial;

namespace TanukiBCL.Roles;

/// <summary>A transformation appearance owned by one player. Implementations must restore their changes on Dispose.</summary>
public interface IHeroTransformationCostume : IDisposable
{
    void Update();
    void LateUpdate();
}

public sealed class HeroCostumeOption
{
    public string Id { get; }
    public HeroKind Kind { get; }
    public string DisplayName { get; }
    // Optional full-body hat used only by the wardrobe preview; never equips the player.
    public string? PreviewHatProductId { get; }
    internal Func<PlayerControl, IHeroTransformationCostume> Create { get; }
    internal Func<bool> Available { get; }
    internal HeroCostumeOption(HeroKind kind, string id, string name, Func<PlayerControl, IHeroTransformationCostume> create, Func<bool> available, string? previewHatProductId = null)
    { PreviewHatProductId = previewHatProductId; Kind = kind; Id = id; DisplayName = name; Create = create; Available = available; }
}

/// <summary>Public registration point for this addon and dependent costume addons. IDs are stable across peers.</summary>
public static class HeroCostumeCatalog
{
    public const string DefaultSuper = "tanuki:super-default", DefaultEvil = "tanuki:evil-default";
    private static readonly Dictionary<string, HeroCostumeOption> entries = new(StringComparer.Ordinal);
    static HeroCostumeCatalog()
    {
        entries.Add(DefaultSuper, new(HeroKind.Super, DefaultSuper, "", player => new HeroCostume(player, HeroKind.Super), () => true, CosmicHat.IdToProductId("TanukiBCL_SuperHero")));
        entries.Add(DefaultEvil, new(HeroKind.Evil, DefaultEvil, "", player => new HeroCostume(player, HeroKind.Evil), () => true, CosmicHat.IdToProductId("TanukiBCL_EvilHero")));
    }
    public static string DefaultId(HeroKind kind) => kind == HeroKind.Super ? DefaultSuper : DefaultEvil;
    public static bool Register(HeroKind kind, string id, string displayName, Func<PlayerControl, IHeroTransformationCostume> create, Func<bool>? available = null)
        => Register(kind, id, displayName, create, available, null);
    public static bool Register(HeroKind kind, string id, string displayName, Func<PlayerControl, IHeroTransformationCostume> create, Func<bool>? available, string? previewHatProductId)
    {
        if (previewHatProductId != null && (string.IsNullOrWhiteSpace(previewHatProductId) || previewHatProductId.Length > 256 || previewHatProductId.Any(char.IsControl))) return false;
        if (kind is not (HeroKind.Super or HeroKind.Evil) || !ValidId(id) || string.IsNullOrWhiteSpace(displayName) ||
            displayName.Length > 64 || displayName.Any(c => char.IsControl(c) || c is '<' or '>') || create == null || entries.Count >= 128 || entries.ContainsKey(id)) return false;
        entries.Add(id, new(kind, id, displayName, create, available ?? (() => true), previewHatProductId));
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
    public static HeroCostumeOption[] For(HeroKind kind) => entries.Values.Where(e => e.Kind == kind && Available(e)).OrderBy(e => e.Id == DefaultId(kind) ? 0 : 1).ThenBy(e => e.Id, StringComparer.Ordinal).ToArray();
    public static HeroCostumeOption Resolve(HeroKind kind, string? id) => ValidId(id) && entries.TryGetValue(id!, out var option) && option.Kind == kind && Available(option)
        ? option : entries[DefaultId(kind)];
    public static string Name(HeroCostumeOption option) => option.Id == DefaultId(option.Kind)
        ? NebulaAPI.Language.Translate("tanuki.heroCostume." + (option.Kind == HeroKind.Super ? "defaultSuper" : "defaultEvil")) : option.DisplayName;
    public static IHeroTransformationCostume Create(PlayerControl player, HeroKind kind, string? id)
    {
        var option = Resolve(kind, id);
        try { return option.Create(player) ?? throw new InvalidOperationException("Costume factory returned null."); }
        catch (Exception ex) when (option.Id != DefaultId(kind))
        {
            NebulaAPI.Logging.NebulaLogger("TanukiHero").Error("Costume " + option.Id + " failed; using default. " + ex);
            return entries[DefaultId(kind)].Create(player);
        }
    }
}
