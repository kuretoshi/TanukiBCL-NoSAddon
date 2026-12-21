using System.IO;
using Nebula.Utilities;
using UnityEngine;
using Virial.Assignable;
using Virial.Media;

namespace TanukiBCL.Roles;

// Small, distinct assignment marks. Existing full-color HUD illustrations remain separate.
public static class ModifierIcons
{
    public static readonly Image Bibiri = new WrapSpriteLoader(() => Get(0));
    public static readonly Image Talkative = new WrapSpriteLoader(() => Get(1));
    public static readonly Image LimitSpeech = new WrapSpriteLoader(() => Get(2));
    public static readonly Image NGWord = new WrapSpriteLoader(() => Get(3));
    public static readonly Image DyingVoiceMessage = new WrapSpriteLoader(() => Get(4));
    public static readonly Image BitCharacter = new WrapSpriteLoader(() => Get(5));
    private static readonly string[] Names = { "Bibiri", "Talkative", "LimitSpeech", "NGWord", "DyingVoiceMessage", "BitCharacter" };
    private static readonly Sprite?[] Cache = new Sprite?[Names.Length];

    public static string Tag(DefinedAssignable modifier) => Nebula.Roles.RoleIcon.GetRoleIconTagSmall(modifier);

    private static Sprite Get(int index)
    {
        if (Cache[index] != null) return Cache[index]!;
        string resource = "ModifierIcons/" + Names[index] + ".png";
        using var stream = Virial.NebulaAPI.GetAddon("tanuki.bcl.roles")?.GetResource(resource)?.AsStream()
            ?? throw new FileNotFoundException("Missing modifier icon: " + resource);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        { filterMode = index == 5 ? FilterMode.Point : FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        GraphicsHelper.LoadImage(texture, bytes.ToArray(), false);
        Cache[index] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(.5f, .5f), texture.width);
        return Cache[index]!;
    }
}
