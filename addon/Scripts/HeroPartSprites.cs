using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nebula.Utilities;
using UnityEngine;

namespace TanukiBCL.Roles;

// One original atlas per role. Colored frames are shared by players and released
// through leases; only unused frames can be evicted from the bounded tint cache.
internal static class HeroPartSprites
{
    internal sealed class Frame
    {
        internal HeroKind Kind;
        internal HeroCostumeSlot Slot;
        internal Sprite Sprite = null!;
        internal Color32[] Pixels = null!;
        internal int Width, Height;
        internal float X, Y;
    }
    private sealed class Variant
    {
        internal Texture2D Texture = null!;
        internal Sprite Sprite = null!;
        internal int References, Pixels;
        internal long Used;
    }
    internal sealed class Lease : IDisposable
    {
        internal readonly Frame Frame;
        internal readonly Sprite Sprite;
        private Variant? variant;
        internal Lease(Frame frame, Sprite sprite) { Frame = frame; Sprite = sprite; }
        private Lease(Frame frame, Variant value) { Frame = frame; Sprite = value.Sprite; variant = value; value.References++; }
        public void Dispose() { if (variant == null) return; variant.References--; variant.Used = ++tick; variant = null; Trim(); }
        internal static Lease Colored(Frame frame, string color)
        {
            var key = (frame,color);
            if (!variants.TryGetValue(key,out var value))
            {
                var rgb = HeroCostumeColor.Rgb(color);
                var pixels = new Color32[frame.Pixels.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    var p = frame.Pixels[i];
                    var c = p.a == 0 ? (p.r,p.g,p.b) : HeroCostumeColor.Tint(frame.Kind,p.r,p.g,p.b,rgb);
                    pixels[i] = new Color32(c.Item1,c.Item2,c.Item3,p.a);
                }
                var texture = new Texture2D(frame.Width, frame.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                Sprite? sprite = null;
                try
                {
                    texture.SetPixels32(pixels); texture.Apply(false,true);
                    sprite = UnityEngine.Sprite.Create(texture, new Rect(0,0,frame.Width,frame.Height), new Vector2(.5f,.5f), 112.875f);
                    value = new Variant { Texture = texture, Sprite = sprite, Pixels = pixels.Length };
                    variants.Add(key,value); cachedPixels += pixels.Length;
                }
                catch { if (sprite != null) UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture); throw; }
            }
            value.Used = ++tick;
            var lease = new Lease(frame,value); Trim(); return lease;
        }
    }
    private static readonly Dictionary<HeroKind, Dictionary<string, Frame>> originals = new();
    private static readonly Dictionary<(Frame,string), Variant> variants = new();
    private static long tick;
    private static int cachedPixels;
    private static void Trim()
    {
        while (variants.Count > 192 || cachedPixels > 3_000_000)
        {
            var unused = variants.Where(e => e.Value.References == 0).OrderBy(e => e.Value.Used).FirstOrDefault();
            if (unused.Value == null) break;
            variants.Remove(unused.Key); cachedPixels -= unused.Value.Pixels;
            UnityEngine.Object.Destroy(unused.Value.Sprite); UnityEngine.Object.Destroy(unused.Value.Texture);
        }
    }
    private static Stream Resource(string name) => Virial.NebulaAPI.GetAddon("tanuki.bcl.roles")?.GetResource("Heroes/Parts/" + name)?.AsStream()
        ?? throw new InvalidOperationException("Hero part asset missing: " + name);
    private static Dictionary<string, Frame> Load(HeroKind kind)
    {
        if (originals.TryGetValue(kind,out var loaded)) return loaded;
        string name = kind == HeroKind.Super ? "Super" : "Evil";
        using var stream = Resource(name + ".png"); using var bytes = new MemoryStream(); stream.CopyTo(bytes);
        var texture = new Texture2D(2,2,TextureFormat.RGBA32,false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var frames = new Dictionary<string,Frame>();
        try
        {
            GraphicsHelper.LoadImage(texture,bytes.ToArray(),false);
            if (texture.width != 1024 || texture.height > 4096) throw new InvalidOperationException("Invalid hero part atlas.");
            var pixels = texture.GetPixels32();
            using var reader = new StreamReader(Resource(name + ".txt"));
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var f = line.Split('|');
                if (f.Length != 8) throw new InvalidOperationException("Invalid hero part frame.");
                var slot = (HeroCostumeSlot)Enum.Parse(typeof(HeroCostumeSlot),f[1]);
                int x=int.Parse(f[2]), y=int.Parse(f[3]), w=int.Parse(f[4]), h=int.Parse(f[5]), left=int.Parse(f[6]), top=int.Parse(f[7]);
                if (w == 0 || h == 0) continue; // Rear ladder poses have no visor.
                if (w > 300 || h > 375 || x < 0 || y < 0 || x+w > texture.width || y+h > texture.height) throw new InvalidOperationException("Hero part bounds invalid.");
                var frame = new Frame { Kind = kind, Slot = slot, Width = w, Height = h, Pixels = new Color32[w*h],
                    X = (left + w*.5f - 159f)/112.875f, Y = (159.375f - top - h*.5f)/112.875f };
                int bottom = texture.height-y-h;
                for (int row = 0; row < h; row++) for (int col = 0; col < w; col++) frame.Pixels[row*w+col] = pixels[(bottom+row)*texture.width+x+col];
                frame.Sprite = Sprite.Create(texture,new Rect(x,bottom,w,h),new Vector2(.5f,.5f),112.875f);
                frames.Add(f[0]+"|"+slot,frame);
            }
            texture.Apply(false,true);
            originals.Add(kind,frames); return frames;
        }
        catch { foreach (var frame in frames.Values) UnityEngine.Object.Destroy(frame.Sprite); UnityEngine.Object.Destroy(texture); throw; }
    }
    internal static Frame? Get(HeroKind kind, HeroCostumeSlot slot, string pose) => Load(kind).TryGetValue(pose+"|"+slot,out var frame) ? frame : null;
    internal static Sprite? Thumbnail(HeroCostumeOption option) => Get(option.Kind,option.Slot,"Main:0")?.Sprite;
    internal static Lease Borrow(Frame frame, string color) => color.Length == 0 || frame.Slot == HeroCostumeSlot.Visor
        ? new Lease(frame,frame.Sprite) : Lease.Colored(frame,color);
}
