using System.IO;
using UnityEngine;
using Nebula.Utilities;
using Virial.Media;

namespace TanukiBCL.Roles;

// Distinct PNG artwork, shared by role lists and each modifier's HUD indicator.
public static class VoiceRoleIcons
{
    public static readonly Image Bibiri = new WrapSpriteLoader(() => Get(0));
    public static readonly Image Talkative = new WrapSpriteLoader(() => Get(1));
    public static readonly Image LimitSpeech = new WrapSpriteLoader(() => Get(2));
    public static readonly Image NGWord = new WrapSpriteLoader(() => Get(3));
    public static readonly Image SuperHero = new WrapSpriteLoader(() => Get(4));
    public static readonly Image EvilHero = new WrapSpriteLoader(() => Get(5));
    public static readonly Image Interviewer = new WrapSpriteLoader(() => Get(6));
    public static readonly Image VoiceJamminger = new WrapSpriteLoader(() => Get(7));
    public static readonly Image VoiceStone = new WrapSpriteLoader(() => Get(8));
    public static readonly Image DyingVoiceMessage = new WrapSpriteLoader(() => Get(9));
    public static readonly Image MegaphoneLaser = new WrapSpriteLoader(() => Get(10));
    public static readonly Image PortableMegaphone = new WrapSpriteLoader(() => Get(11));
    public static readonly Image WallEar = new WrapSpriteLoader(() => Get(12));
    public static readonly Image ParrotTrainer = new WrapSpriteLoader(() => Get(13));
    public static readonly Image Sonarman = new WrapSpriteLoader(() => Get(14));
    public static readonly WrapSpriteLoader NGShuffle = new(() => Get(16));
    public static readonly WrapSpriteLoader NGHint = new(() => Get(17));
    public static readonly WrapSpriteLoader NGMeeting = new(() => Get(18));
    public static readonly WrapSpriteLoader NGDiscard = new(() => Get(19));
    public static readonly WrapSpriteLoader NGAddTask = new(() => Get(20));
    public static readonly WrapSpriteLoader NGReactor = new(() => Get(21));
    public static readonly WrapSpriteLoader NGComms = new(() => Get(22));
    public static readonly WrapSpriteLoader NGOxygen = new(() => Get(23));
    public static readonly WrapSpriteLoader NGBurger = new(() => Get(24));
    public static readonly WrapSpriteLoader NGRadio = new(() => Get(25));
    public static readonly WrapSpriteLoader NGOkWord = new(() => Get(26));
    public static Sprite InterviewerSprite => Get(6);
    public static Sprite VoiceJammingerSprite => Get(7);
    public static Sprite DyingVoiceSprite => Get(9);
    public static Sprite BibiriSprite => Get(0);
    public static Sprite TalkativeSprite => Get(1);
    public static Sprite LimitSpeechSprite => Get(2);
    public static Sprite SuperHeroSprite => Get(4);
    public static Sprite EvilHeroSprite => Get(5);
    public static Sprite HeroWardrobeSprite => Get(15);
    private static readonly string[] Names = { "Bibiri", "Talkative", "LimitSpeech", "NGWord", "SuperHero", "EvilHero",
        "Interviewer", "VoiceJamminger", "VoiceStone", "DyingVoiceMessage",
        "MegaphoneLaser", "PortableMegaphone", "WallEar", "ParrotTrainer", "Sonarman", "HeroWardrobe",
        "NGShuffle", "NGHint", "NGMeeting", "NGDiscard",
        "NGAddTask", "NGReactor", "NGComms", "NGOxygen", "NGBurger", "NGRadio", "NGOkWord" };
    private static readonly Sprite?[] Cache = new Sprite?[Names.Length];
    private static readonly float[] CanvasWidths = {
        256f / 175f, 256f / 175f, 256f / 175f, 256f / 175f, 256f / 175f, 256f / 175f,
        256f / 200f, 128f / 85f, 96f / 75f, 256f / 200f,
        256f / 175f, 256f / 175f, 1f, 1f, 256f / 175f, 256f / 175f,
        1.46f, 1.46f, 1.46f, 1.46f,
        1.46f, 1.46f, 1.46f, 1.46f, 1.46f, 1.46f, 1.46f
    };

    // Unity may unload a native sprite or its texture between matches while
    // the managed reference still exists. A CLR null check misses that case.
    internal static bool IsAlive(Sprite? sprite) => sprite != null && sprite.texture != null;

    internal static WrapSpriteLoader Cached(string resource, float width)
    {
        Sprite? sprite = null;
        return new WrapSpriteLoader(() =>
        {
            if (!IsAlive(sprite)) sprite = Load(resource, width);
            return sprite!;
        });
    }

    private static Sprite Get(int index)
    {
        if (IsAlive(Cache[index])) return Cache[index]!;
        string resource = "RoleIcons/" + Names[index] + ".png";
        return Cache[index] = Load(resource, CanvasWidths[index]);
    }

    private static Sprite Load(string resource, float width)
    {
        using var stream = Virial.NebulaAPI.GetAddon("tanuki.bcl.roles")?.GetResource(resource)?.AsStream()
            ?? throw new FileNotFoundException("Missing role icon: " + resource);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        GraphicsHelper.LoadImage(texture, bytes.ToArray(), false);
        // Preserve each previous icon canvas so HUD buttons and map markers retain their size.
        return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(.5f, .5f), texture.width / width);
    }
}
