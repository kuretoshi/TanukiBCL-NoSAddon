using System;
using UnityEngine;

namespace TanukiBCL.Roles;

// Capture a grid of temporary gameplay renderers for NoS's sprite-only presentations.
// Callers position the grid at z = -512 and deactivate it before another capture.
internal static class GuideSpriteAtlas
{
    internal static Sprite[] Capture(int layer, int side, int tile, float span, int count)
    {
        int size = side * tile;
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(size, size, 16, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Default, 4);
        var cameraObject = new GameObject("TanukiGuideCamera");
        Texture2D? atlas = null;
        var sprites = new Sprite[count];
        try
        {
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = new Vector3(0, 0, -514);
            camera.orthographic = true;
            camera.orthographicSize = span * side / 2;
            camera.aspect = 1;
            camera.nearClipPlane = 1;
            camera.farClipPlane = 3;
            camera.cullingMask = 1 << layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.targetTexture = target;
            try { camera.Render(); }
            finally { camera.targetTexture = null; }
            RenderTexture.active = target;
            atlas = new Texture2D(size, size, TextureFormat.RGBA32, false);
            atlas.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
            // Sprites/Default writes premultiplied RGB. Undo it for the next sprite pass.
            Color32[] pixels = atlas.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                if (c.a == 0 || c.a == 255) continue;
                pixels[i] = new Color32(Straight(c.r,c.a), Straight(c.g,c.a), Straight(c.b,c.a), c.a);
            }
            atlas.SetPixels32(pixels);
            atlas.Apply(false, true);
            for (int i = 0; i < sprites.Length; i++)
                sprites[i] = Sprite.Create(atlas, new Rect(i%side*tile, i/side*tile, tile, tile),
                    new Vector2(.5f,.5f), tile, 0, SpriteMeshType.FullRect);
            return sprites;
        }
        catch
        {
            foreach (var sprite in sprites) if (sprite != null) UnityEngine.Object.Destroy(sprite);
            if (atlas != null) UnityEngine.Object.Destroy(atlas);
            throw;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(cameraObject);
        }
    }

    private static byte Straight(byte value, byte alpha) => (byte)Math.Min(255, (value * 255 + alpha/2) / alpha);
}
