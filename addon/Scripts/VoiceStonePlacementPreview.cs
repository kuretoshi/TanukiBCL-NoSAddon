using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace TanukiBCL.Roles;

// Owner-only, collider-free preview. The same sampled points are sent on release.
internal sealed class VoiceStonePlacementPreview : IDisposable
{
    private readonly GameObject root;
    private readonly List<Material> materials = new();
    private VoiceStoneMaterial? stoneMaterial;
    private readonly List<Glyph> glyphs = new();
    private readonly float characterWidth;
    private LineRenderer? line;
    private bool disposed;
    private sealed record Glyph(TextMeshPro Text, float Width, float Height);

    public VoiceStonePlacementPreview(string word, float width)
    {
        characterWidth = width;
        root = new GameObject("TanukiVoiceStonePlacementPreview");
        root.layer = LayerMask.NameToLayer("Ship");
        try { BuildLine(); BuildLetters(word); }
        catch { Dispose(); throw; }
    }
    private void BuildLine()
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) throw new InvalidOperationException("Stone preview shader unavailable.");
        var material = new Material(shader);
        materials.Add(material);
        line = root.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.startWidth = line.endWidth = .045f;
        line.startColor = line.endColor = new Color(.3f, .95f, .5f, .85f);
        line.numCapVertices = line.numCornerVertices = 4;
        line.loop = false;
        line.positionCount = 0;
    }
    private void BuildLetters(string word)
    {
        var template = PlayerControl.LocalPlayer?.cosmetics?.nameText;
        if (template == null || template.font == null) throw new InvalidOperationException("Stone preview text unavailable.");
        stoneMaterial = new VoiceStoneMaterial(template);
        var elements = StringInfo.GetTextElementEnumerator(word);
        while (elements.MoveNext()) AddLetter(template, elements.GetTextElement());
    }
    private void AddLetter(TextMeshPro template, string value)
    {
        var text = UnityEngine.Object.Instantiate(template, root.transform);
        for (int i = text.transform.childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(text.transform.GetChild(i).gameObject);
        text.name = "StonePreviewLetter";
        text.transform.localRotation = Quaternion.identity;
        text.transform.localScale = Vector3.one;
        text.fontSharedMaterial = stoneMaterial!.Face;
        text.text = value;
        text.richText = false;
        text.color = new Color(1f, 1f, 1f, .8f);
        text.enableVertexGradient = true;
        text.colorGradient = new VertexGradient(Color.white, new Color(.86f, .87f, .89f), new Color(.62f, .64f, .67f), new Color(.48f, .5f, .53f));
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.pivot = new Vector2(.5f, .5f);
        text.rectTransform.sizeDelta = Vector2.one;
        text.fontSize = 5f;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.gameObject.SetActive(true);
        text.ForceMeshUpdate();
        glyphs.Add(new Glyph(text, Math.Max(.01f, text.textBounds.size.x), Math.Max(.01f, text.textBounds.size.y)));
        text.enabled = false;
    }
    public void SetPath(IReadOnlyList<VoiceStonePoint> path)
    {
        if (disposed || line == null) return;
        line.positionCount = path.Count;
        for (int i = 0; i < path.Count; i++)
            line.SetPosition(i, new Vector3(path[i].X, path[i].Y, path[i].Y / 1000f - .03f));
        var centers = VoiceStonePath.LetterCenters(path, glyphs.Count);
        float width = centers.Length > 0 ? Math.Min(characterWidth, VoiceStonePath.Length(path) / glyphs.Count) * .9f : 0;
        for (int i = 0; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            glyph.Text.enabled = i < centers.Length;
            if (!glyph.Text.enabled) continue;
            glyph.Text.transform.position = new Vector3(centers[i].X, centers[i].Y, centers[i].Y / 1000f - .05f);
            glyph.Text.transform.localScale = new Vector3(width / glyph.Width, Math.Min(.65f, width) / glyph.Height, 1);
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        UnityEngine.Object.Destroy(root);
        foreach (var material in materials) UnityEngine.Object.Destroy(material);
        materials.Clear(); glyphs.Clear();
        stoneMaterial?.Dispose(); stoneMaterial = null;
    }
}
