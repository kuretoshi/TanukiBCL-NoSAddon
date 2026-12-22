using System.Collections.Generic;

namespace TanukiBCL.Roles;

internal sealed class HeroAppearanceColor : IHeroTransformationCostume
{
    private static readonly Dictionary<int, HeroAppearanceColor> active = new();
    private readonly int playerId;
    private readonly string color;
    private readonly HeroAppearanceColor? previous;
    private bool disposed;
    private HeroAppearanceColor(PlayerControl player, string value)
    {
        playerId = player.GetInstanceID(); color = HeroCostumeColor.Normalize(value);
        active.TryGetValue(playerId, out previous); active[playerId] = this;
    }
    internal static HeroAppearanceColor Begin(PlayerControl player, string color) => new(player, color);
    internal static string Get(PlayerControl player) => active.TryGetValue(player.GetInstanceID(), out var scope) ? scope.color : "";
    public void Update() { }
    public void LateUpdate() { }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        if (!active.TryGetValue(playerId, out var scope) || !ReferenceEquals(scope,this)) return;
        var prior = previous;
        while (prior != null && prior.disposed) prior = prior.previous;
        if (prior == null) active.Remove(playerId); else active[playerId] = prior;
    }
}
