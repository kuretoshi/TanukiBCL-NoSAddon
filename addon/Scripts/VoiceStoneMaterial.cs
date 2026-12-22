using System;
using TMPro;
using UnityEngine;
using Color = UnityEngine.Color;

namespace TanukiBCL.Roles;

// Reuse the game's SDF text shader and font atlas. Do not modify the player-name material.
// The grain/normal textures are shared while stones or their previews exist.
internal sealed class VoiceStoneMaterial : IDisposable
{
    public Material Face { get; private set; }
    public Material Side { get; private set; }
    private static Texture2D? grain, normal;
    private static int users;
    private bool disposed;
    private const int Size = 64;

    public VoiceStoneMaterial(TextMeshPro template)
    {
        Face = new Material(template.fontSharedMaterial);
        Side = new Material(template.fontSharedMaterial);
        users++;
        try
        {
            EnsureTextures();
            Configure(Face, false);
            Configure(Side, true);
        }
        catch { Dispose(); throw; }
    }
    private static void Configure(Material material, bool side)
    {
        // Full TMP SDF supports bevel lighting and normal maps; mobile builds
        // may only include the original shader, which still gets the safe outline.
        var shader = Shader.Find("TextMeshPro/Distance Field");
        if (shader != null && shader.isSupported)
        {
            var atlas = material.GetTexture("_MainTex");
            material.shader = shader;
            if (atlas != null) material.SetTexture("_MainTex", atlas);
        }
        Set(material, "_OutlineWidth", .16f);
        Set(material, "_FaceDilate", .12f);
        if (material.HasProperty("_OutlineColor")) material.SetColor("_OutlineColor", new Color(.1f, .115f, .13f, 1));
        if (material.HasProperty("_FaceColor")) material.SetColor("_FaceColor", side ? new Color(.25f, .27f, .29f, 1) : Color.white);
        if (material.HasProperty("_FaceTex"))
        {
            material.SetTexture("_FaceTex", grain);
            material.SetTextureScale("_FaceTex", new Vector2(2f, 2f));
        }
        if (material.HasProperty("_BumpMap")) material.SetTexture("_BumpMap", normal);
        if (material.HasProperty("_Bevel"))
        {
            material.EnableKeyword("BEVEL_ON");
            Set(material, "_Bevel", .48f);
            Set(material, "_BevelWidth", .4f);
            Set(material, "_BevelRoundness", .25f);
            Set(material, "_BevelClamp", .12f);
            Set(material, "_LightAngle", 2.35f);
            Set(material, "_BumpFace", side ? .15f : .3f);
            Set(material, "_BumpOutline", .2f);
            Set(material, "_Diffuse", .65f);
            Set(material, "_Ambient", .55f);
            Set(material, "_SpecularPower", .8f);
            Set(material, "_Reflectivity", 0f);
        }
        material.DisableKeyword("GLOW_ON");
    }
    private static void Set(Material material, string property, float value)
    { if (material.HasProperty(property)) material.SetFloat(property, value); }
    private static float Height(int x, int y)
    {
        // Integer noise wraps exactly at tile boundaries. No per-frame texture work.
        uint n = (uint)((x & (Size - 1)) + (y & (Size - 1)) * Size + 17431);
        n ^= n << 13; n ^= n >> 17; n ^= n << 5;
        float grit = (n & 255) / 255f;
        float seam = MathF.Abs(MathF.Sin((x + 3 * y) * MathF.PI / 16f));
        return .45f + grit * .35f - (seam < .13f ? .25f : 0);
    }
    private static void EnsureTextures()
    {
        if (grain != null && normal != null) return;
        grain = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "TanukiStoneGrain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        normal = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "TanukiStoneNormal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var colors = new Color[Size * Size];
        var normals = new Color[Size * Size];
        for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
        {
            float h = Height(x, y);
            colors[x + y * Size] = new Color(.48f + h * .32f, .49f + h * .32f, .5f + h * .32f, 1);
            var v = new Vector3((Height(x - 1, y) - Height(x + 1, y)) * 1.3f, (Height(x, y - 1) - Height(x, y + 1)) * 1.3f, 1).normalized;
            // R/G and A/G layouts cover the game's desktop/mobile normal unpacking.
            normals[x + y * Size] = new Color(v.x * .5f + .5f, v.y * .5f + .5f, v.z * .5f + .5f, v.x * .5f + .5f);
        }
        grain.SetPixels(colors); grain.Apply(false, true);
        normal.SetPixels(normals); normal.Apply(false, true);
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        UnityEngine.Object.Destroy(Face); UnityEngine.Object.Destroy(Side);
        if (--users != 0) return;
        if (grain != null) UnityEngine.Object.Destroy(grain);
        if (normal != null) UnityEngine.Object.Destroy(normal);
        grain = normal = null;
    }
}
