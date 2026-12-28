using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace TanukiBCL.Roles;

// Use the TMP shader to rasterize the real glyph (including Japanese fallback fonts),
// then keep the stone surface as a sprite. No atlas read permission or full SDF shader is required.
internal sealed class VoiceStoneRockGlyph : IDisposable
{
    private sealed record Entry(Texture2D Texture, Sprite Sprite) { public int Users; }
    private static readonly Dictionary<string, Entry> cache = new();
    private static int users;
    private readonly Entry entry;
    private bool disposed;
    public Sprite Sprite => entry.Sprite;
    private VoiceStoneRockGlyph(Entry entry) { this.entry = entry; entry.Users++; users++; }
    public static VoiceStoneRockGlyph Acquire(TextMeshPro template, string letter)
    {
        string key = template.font.GetInstanceID() + ":" + letter;
        if (!cache.TryGetValue(key, out var entry))
        {
            if (cache.Count >= 128)
            {
                var idle = cache.FirstOrDefault(pair => pair.Value.Users == 0);
                if (idle.Key != null) { Destroy(idle.Value); cache.Remove(idle.Key); }
            }
            entry = Bake(template, letter); cache.Add(key, entry);
        }
        return new(entry);
    }
    private static Entry Bake(TextMeshPro template, string letter)
    {
        const int size = 128;
        var root = new GameObject("TanukiRockGlyphBake");
        root.hideFlags = HideFlags.HideAndDontSave;
        root.transform.position = new Vector3(1024, 1024, 0);
        RenderTexture? target = null;
        Texture2D? readback = null, texture = null;
        Material? material = null;
        Camera? camera = null;
        var previous = RenderTexture.active;
        try
        {
            var text = UnityEngine.Object.Instantiate(template, root.transform);
            for (int i = text.transform.childCount - 1; i >= 0; i--)
            { text.transform.GetChild(i).gameObject.SetActive(false); UnityEngine.Object.Destroy(text.transform.GetChild(i).gameObject); }
            material = new Material(template.fontSharedMaterial);
            if (material.HasProperty("_FaceColor")) material.SetColor("_FaceColor", Color.white);
            if (material.HasProperty("_OutlineWidth")) material.SetFloat("_OutlineWidth", 0);
            if (material.HasProperty("_StencilComp")) material.SetFloat("_StencilComp", 8);
            if (material.HasProperty("_ColorMask")) material.SetFloat("_ColorMask", 15);
            if (material.HasProperty("_FaceTex")) material.SetTexture("_FaceTex", Texture2D.whiteTexture);
            material.DisableKeyword("UNDERLAY_ON"); material.DisableKeyword("GLOW_ON"); material.DisableKeyword("BEVEL_ON");
            material.DisableKeyword("UNITY_UI_CLIP_RECT"); material.DisableKeyword("MASK_SOFT"); material.DisableKeyword("MASK_HARD");
            text.fontSharedMaterial = material;
            text.transform.localPosition = Vector3.zero; text.transform.localRotation = Quaternion.identity; text.transform.localScale = Vector3.one;
            text.text = letter; text.richText = false; text.color = Color.white; text.enableVertexGradient = false;
            text.fontStyle = FontStyles.Bold; text.fontSize = 5; text.enableAutoSizing = false; text.enableWordWrapping = false;
            text.alignment = TextAlignmentOptions.Center; text.rectTransform.sizeDelta = new Vector2(2, 2);
            text.overflowMode = TextOverflowModes.Overflow; text.enabled = true; text.gameObject.SetActive(true); text.ForceMeshUpdate();
            int layer = LayerMask.NameToLayer("UI");
            foreach (var transform in text.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = layer;
            foreach (var renderer in text.GetComponentsInChildren<Renderer>(true)) renderer.enabled = true;
            var bounds = text.textBounds;
            var center = text.transform.TransformPoint(bounds.center);
            var cameraObject = new GameObject("GlyphCamera"); cameraObject.transform.SetParent(root.transform, false);
            camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false; camera.orthographic = true;
            camera.aspect = 1; camera.useOcclusionCulling = false;
            camera.orthographicSize = Math.Max(.02f, Math.Max(bounds.size.x, bounds.size.y) * .55f);
            camera.transform.position = new Vector3(center.x, center.y, center.z - 5);
            camera.transform.rotation = Quaternion.identity; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << layer; camera.allowHDR = false; camera.allowMSAA = false;
            target = RenderTexture.GetTemporary(size, size, 16, RenderTextureFormat.ARGB32);
            camera.targetTexture = target; camera.Render();
            RenderTexture.active = target;
            readback = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            readback.ReadPixels(new Rect(0, 0, size, size), 0, 0); readback.Apply();
            var source = readback.GetPixels32().ToArray();
            // The player's TMP renderer can be masked while a menu is open.
            // Use the glyph selected by TMP (including its Japanese fallback font)
            // when the camera did not draw it. Only read the single glyph's UVs.
            bool visible = false;
            for (int i = 0; i < source.Length && !visible; i++) visible = source[i].a >= 128;
            if (!visible && text.textInfo.characterCount == 1)
            {
                var info = text.textInfo.characterInfo[0];
                var glyph = info.textElement.glyph;
                var atlas = info.fontAsset.atlasTextures[glyph.atlasIndex];
                var rect = glyph.glyphRect;
                const int border = 8;
                float w = rect.width / (float)atlas.width, h = rect.height / (float)atlas.height;
                float pad = border / (float)(size - 2 * border);
                Graphics.Blit(atlas, target, new Vector2(w, h) * (1 + 2 * pad),
                    new Vector2(rect.x / (float)atlas.width - w * pad, rect.y / (float)atlas.height - h * pad));
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                source = readback.GetPixels32().ToArray();
                // Exclude adjacent atlas cells and keep the bevel clear of the texture edge.
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        if (x < border || y < border || x >= size - border || y >= size - border)
                            source[x + size * y] = default;
            }
            var alpha = new byte[size * size];
            int left = size, right = -1, bottom = size, top = -1;
            for (int i = 0; i < alpha.Length; i++)
            {
                alpha[i] = source[i].a;
                if (alpha[i] < 128) continue;
                left = Math.Min(left, i % size); right = Math.Max(right, i % size);
                bottom = Math.Min(bottom, i / size); top = Math.Max(top, i / size);
            }
            if (right < left) throw new InvalidOperationException("Glyph shader produced an empty mask.");
            var rgba = VoiceStoneRockPixels.Generate(alpha, size, size);
            var pixels = new Color32[alpha.Length];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]);
            texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "TanukiRockGlyph", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels); texture.Apply(false, true);
            left = Math.Max(0, left - 4); bottom = Math.Max(0, bottom - 4); right = Math.Min(size - 1, right + 4); top = Math.Min(size - 1, top + 4);
            var sprite = Sprite.Create(texture, new Rect(left, bottom, right - left + 1, top - bottom + 1), new Vector2(.5f, .5f), size, 0, SpriteMeshType.FullRect);
            return new Entry(texture, sprite);
        }
        catch { if (texture != null) UnityEngine.Object.Destroy(texture); throw; }
        finally
        {
            RenderTexture.active = previous;
            if (camera != null) camera.targetTexture = null;
            if (target != null) RenderTexture.ReleaseTemporary(target);
            if (readback != null) UnityEngine.Object.Destroy(readback);
            if (material != null) UnityEngine.Object.Destroy(material);
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
        }
    }
    private static void Destroy(Entry entry) { UnityEngine.Object.Destroy(entry.Sprite); UnityEngine.Object.Destroy(entry.Texture); }
    public void Dispose()
    {
        if (disposed) return; disposed = true; entry.Users--;
        if (--users != 0) return;
        foreach (var value in cache.Values) Destroy(value);
        cache.Clear();
    }
}
