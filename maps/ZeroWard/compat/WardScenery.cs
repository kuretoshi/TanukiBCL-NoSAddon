using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ZeroWard.Compat;

// City and mast ship at native resolution. Only the distant skyline has
// a low-density source. Never allocate an enlarged copy of the street.
internal static class WardScenery
{
    private static readonly List<Object> generated = new();
    private static IntPtr owner;

    internal static void Release(ShipStatus ship)
    {
        if (owner != ship.Pointer) return;
        foreach (var item in generated)
            if (item != null) Object.Destroy(item);
        generated.Clear();
        owner = IntPtr.Zero;
    }

    internal static void Apply(ShipStatus ship, Transform root, ManualLogSource log)
    {
        owner = ship.Pointer;
        int max = SystemInfo.maxTextureSize;
        foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            string id = renderer.name;
            // The use trigger stays at the foot of each panel. Sort at its
            // screen so the player in front stays visible even at close range.
            if (id.StartsWith("Console_", StringComparison.Ordinal) &&
                renderer.sprite != null && renderer.sprite.name.Contains("images_panel"))
            {
                var p = renderer.transform.position;
                renderer.transform.position = new Vector3(p.x, p.y, (p.y + .45f) / 1000f);
            }
            if (id != "Object_o-jps9ze" || renderer.sprite == null) continue;
            var source = renderer.sprite.texture;
            if (Math.Max(source.width, source.height) > max / 2) continue;
            try { Replace(renderer, 2, log); }
            catch (Exception error) { log.LogWarning($"Keeping original {id}: {error.Message}"); }
        }
    }

    private static void Replace(SpriteRenderer renderer, int factor, ManualLogSource log)
    {
        var original = renderer.sprite;
        var source = original.texture;
        int width = source.width, height = source.height;
        if (!source.isReadable || width * (long)height > 2_000_000) return;
        var rgba = source.GetPixels32(0);
        var data = MemoryMarshal.Cast<Color32, uint>(rgba.AsSpan()).ToArray();
        GC.KeepAlive(rgba);
        uint[] filtered = StreetFilter.Render(data, width, height, factor);
        int tw = width*factor, th = height*factor;
        var texture = new Texture2D(tw, th, TextureFormat.RGBA32, false);
        generated.Add(texture);
        texture.name = source.name + "_wardHD";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var handle = GCHandle.Alloc(filtered, GCHandleType.Pinned);
        try { texture.LoadRawTextureData(handle.AddrOfPinnedObject(), filtered.Length * 4); }
        finally { handle.Free(); }
        texture.Apply(false, true);
        var pivot = new Vector2(original.pivot.x / width, original.pivot.y / height);
        var sprite = Sprite.Create(texture, new Rect(0,0,tw,th), pivot,
            original.pixelsPerUnit * factor, 0, SpriteMeshType.FullRect);
        generated.Add(sprite);
        renderer.sprite = sprite;
        log.LogInfo($"Ward detail {renderer.name}: {tw}x{th}, {sprite.pixelsPerUnit:F1} px/unit");
    }
}
