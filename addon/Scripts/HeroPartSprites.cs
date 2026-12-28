using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nebula.Utilities;
using UnityEngine;

namespace TanukiBCL.Roles;

// Read ordinary MoreCosmic item/pose definitions. Colored frames are shared by
// players; only unused frames can be evicted from the bounded tint cache.
internal static class HeroPartSprites
{
    internal sealed class Frame
    {
        internal HeroKind Kind;
        internal HeroCostumeSlot Slot;
        internal Sprite? original;
        private Texture2D? fallbackTexture;
        internal Func<Sprite?>? NativeSprite;
        internal int Left, Top, CanvasHeight;
        internal Sprite Sprite
        {
            get
            {
                if (!Alive(original))
                {
                    if (original != null) UnityEngine.Object.Destroy(original);
                    if (fallbackTexture != null) UnityEngine.Object.Destroy(fallbackTexture);
                    fallbackTexture = null;
                    var native = NativeSprite?.Invoke();
                    if (Alive(native))
                    {
                        native!.texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                        original = CreateSprite(native.texture,new Rect(native.rect.x+Left,native.rect.y+CanvasHeight-Top-Height,Width,Height));
                    }
                    else
                    {
                        var texture = Texture(Width,Height,Pixels);
                        try { original = CreateSprite(texture,new Rect(0,0,Width,Height)); fallbackTexture = texture; }
                        catch { UnityEngine.Object.Destroy(texture); throw; }
                    }
                }
                return original!;
            }
            set { original = value; original.hideFlags |= HideFlags.DontUnloadUnusedAsset; }
        }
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
            if (variants.TryGetValue(key,out var stale) && (!Alive(stale.Sprite) || stale.Texture == null))
            {
                variants.Remove(key); cachedPixels -= stale.Pixels;
                UnityEngine.Object.Destroy(stale.Sprite); UnityEngine.Object.Destroy(stale.Texture);
            }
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
                var texture = Texture(frame.Width,frame.Height,pixels);
                Sprite? sprite = null;
                try
                {
                    sprite = CreateSprite(texture,new Rect(0,0,frame.Width,frame.Height));
                    value = new Variant { Texture = texture, Sprite = sprite, Pixels = pixels.Length };
                    variants.Add(key,value); cachedPixels += pixels.Length;
                }
                catch { if (sprite != null) UnityEngine.Object.Destroy(sprite); UnityEngine.Object.Destroy(texture); throw; }
            }
            value.Used = ++tick;
            var lease = new Lease(frame,value); Trim(); return lease;
        }
    }
    private static readonly Dictionary<(HeroKind, HeroCostumeSlot, string), Dictionary<int, Frame>> originals = new();
    private static readonly Dictionary<(Frame,string), Variant> variants = new();
    private static long tick;
    private static int cachedPixels;
    // NoS calls UnloadUnusedAssets when changing wardrobe tabs. Managed addon
    // dictionaries alone do not keep their native Unity sprites alive.
    private static bool Alive(Sprite? sprite) => sprite != null && sprite.texture != null;
    private static Texture2D Texture(int width, int height, Color32[] pixels)
    {
        var texture = new Texture2D(width,height,TextureFormat.RGBA32,false) {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset
        };
        try { texture.SetPixels32(pixels); texture.Apply(false,true); return texture; }
        catch { UnityEngine.Object.Destroy(texture); throw; }
    }
    private static Sprite CreateSprite(Texture2D texture, Rect rect)
    {
        var sprite = UnityEngine.Sprite.Create(texture,rect,new Vector2(.5f,.5f),112.875f);
        sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }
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
    private static Dictionary<int, Frame> Load(HeroKind kind, HeroCostumeSlot slot, string pose)
    {
        var key = (kind,slot,pose);
        if (originals.TryGetValue(key,out var loaded)) return loaded;
        var frames = new Dictionary<int,Frame>();
        // Opening the wardrobe only needs Main for the displayed parts. Do not
        // decode walking, ladder, vent or zipline strips until that pose is used.
        var source = HeroNativePartSource.For(kind).FirstOrDefault(s => s.Slot == slot && s.Pose == pose);
        if (source == null) return frames;
        try
        {
            using var stream = HeroNativePartSource.Open(source); using var bytes = new MemoryStream(); stream.CopyTo(bytes);
            var texture = new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                GraphicsHelper.LoadImage(texture,bytes.ToArray(),false);
                int count = source.Image.GetLength();
                if (count < 1) throw new InvalidOperationException("Invalid NoS hero frame count.");
                // Unity property reads cross IL2CPP; never fetch the strip
                // width once per pixel while scanning/copying the frames.
                int stripWidth = texture.width, width = stripWidth/count, height = texture.height;
                if (width < 1 || stripWidth%count != 0 || width > 4096 || height > 4096) throw new InvalidOperationException("Invalid NoS hero image strip.");
                var pixels = texture.GetPixels32().ToArray();
                for (int i = 0; i < count; i++)
                {
                    int left=width,right=-1,bottom=height,top=-1;
                    for (int y=0;y<height;y++) for (int x=0;x<width;x++)
                        if (pixels[y*stripWidth+i*width+x].a > 0) { left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y); }
                    if (right < 0) continue; // Rear ladder visor is transparent.
                    int w=right-left+1,h=top-bottom+1, index=i;
                    var frame = new Frame { Kind=kind,Slot=source.Slot,Width=w,Height=h,Pixels=new Color32[w*h],Left=left,Top=height-top-1,CanvasHeight=height,
                        X=(left+w*.5f-width*.53f)/112.875f,Y=(bottom+h*.5f-height*.575f)/112.875f,NativeSprite=()=>source.Image.GetSprite(index) };
                    for (int y=0;y<h;y++) Array.Copy(pixels,(bottom+y)*stripWidth+i*width+left,frame.Pixels,y*w,w);
                    frames.Add(i,frame);
                }
            }
            finally { UnityEngine.Object.Destroy(texture); }
            originals.Add(key,frames); return frames;
        }
        catch { foreach (var frame in frames.Values) if (frame.original != null) UnityEngine.Object.Destroy(frame.original); throw; }
    }
    internal static Frame? Get(HeroKind kind, HeroCostumeSlot slot, string pose)
    {
        int separator = pose.IndexOf(':');
        if (separator <= 0 || !int.TryParse(pose.AsSpan(separator+1),out int index) || index < 0) return null;
        return Load(kind,slot,pose.Substring(0,separator)).TryGetValue(index,out var frame) ? frame : null;
    }
    internal static Vector2 HeadOffset(HeroKind kind, string pose)
    {
        // Cropped helmet centers already include the MoreCosmic pivot and PPU.
        var idle = Get(kind, HeroCostumeSlot.Hat, "Main:0");
        var move = Get(kind, HeroCostumeSlot.Hat, pose);
        return idle == null || move == null ? default : new Vector2(move.X - idle.X, move.Y - idle.Y);
    }
    internal static Sprite? Thumbnail(HeroCostumeOption option) => Get(option.Kind,option.Slot,"Main:0")?.Sprite;
    internal static Lease Borrow(Frame frame, string color) => color.Length == 0 || frame.Slot == HeroCostumeSlot.Visor
        ? new Lease(frame,frame.Sprite) : Lease.Colored(frame,color);
}
