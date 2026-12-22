using System;
using System.Globalization;
using System.Linq;

namespace TanukiBCL.Roles;

// Empty means the original role artwork. Explicit colors affect the suit only;
// black outlines, capes, emblems, gloves and visor colors remain part of the art.
public static class HeroCostumeColor
{
    public static string Normalize(string? value) => value is { Length: 7 } && value[0] == '#' &&
        value.Skip(1).All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F') ? value.ToUpperInvariant() : "";
    internal static (byte r, byte g, byte b) Rgb(string value) =>
        (byte.Parse(value.Substring(1,2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         byte.Parse(value.Substring(3,2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         byte.Parse(value.Substring(5,2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    internal static (byte r, byte g, byte b) Tint(HeroKind kind, byte r, byte g, byte b, (byte r, byte g, byte b) target)
    {
        int max = Math.Max(r, Math.Max(g,b)), min = Math.Min(r, Math.Min(g,b));
        bool suit = kind == HeroKind.Super ? b > 36 && b > r * 1.2f && b > g * 1.25f : max > 30 && max-min < 15;
        if (!suit) return (r,g,b);
        float shade = Math.Clamp(max / (kind == HeroKind.Super ? 230f : 75f), .16f, 1.25f);
        return ((byte)Math.Min(255, Math.Round(target.r * shade)), (byte)Math.Min(255, Math.Round(target.g * shade)), (byte)Math.Min(255, Math.Round(target.b * shade)));
    }
}
