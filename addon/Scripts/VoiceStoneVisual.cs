using System;
using System.Collections.Generic;
using System.Globalization;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using Virial;
using Virial.Media;
using Virial.Text;
using Color = UnityEngine.Color;

namespace TanukiBCL.Roles;

// The visible letters and solid segments follow the same validated stroke.
public sealed class VoiceStoneVisual : IDisposable
{
    public static readonly Image Icon = VoiceRoleIcons.VoiceStone;
    private readonly GameObject root;
    private readonly List<BoxCollider2D> colliders = new();
    private readonly double expires;
    private VoiceStoneMaterial? stoneMaterial;
    private readonly List<VoiceStoneRockGlyph> rockGlyphs = new();
    private Collider2D? localCollider;
    private bool? collisionIgnored;
    private bool exitGrace;
    private bool disposed;
    public bool Expired => disposed;

    public VoiceStoneVisual(string word, VoiceStonePoint[] path, float characterWidth, float seconds)
    {
        var template = PlayerControl.LocalPlayer?.cosmetics?.nameText;
        if (template == null || template.font == null) throw new InvalidOperationException("Stone text template unavailable.");
        var centers = VoiceStonePath.LetterCenters(path, VoiceStoneRules.Count(word));
        if (centers.Length == 0)
            throw new ArgumentException("Stone path is too short.", nameof(path));
        var origin = path[0];
        root = new GameObject("TanukiVoiceStone");
        root.layer = LayerMask.NameToLayer("Ship");
        root.transform.position = new Vector3(origin.X, origin.Y, origin.Y / 1000f - .01f);
        expires = Time.unscaledTimeAsDouble + seconds;
        try
        {
            BuildSegments(path, origin);
            float cell = Math.Min(characterWidth, VoiceStonePath.Length(path) / centers.Length);
            BuildLetters(template, word, cell, origin, centers, true);
            foreach (var collider in colliders) collider.enabled = true;
            BindLocalCollider();
            VoiceStoneImpactSound.Play(root, new Vector2(origin.X, origin.Y));
        }
        catch { Dispose(); throw; }
    }
    private void BuildSegments(VoiceStonePoint[] path, VoiceStonePoint origin)
    {
        for (int i = 1; i < path.Length; i++)
        {
            var a = path[i - 1]; var b = path[i];
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float length = MathF.Sqrt(dx * dx + dy * dy);
            if (length < .001f) continue;
            var segment = new GameObject("StoneSegment");
            segment.layer = root.layer;
            segment.transform.SetParent(root.transform, false);
            segment.transform.localPosition = new Vector3((a.X + b.X) / 2f - origin.X, (a.Y + b.Y) / 2f - origin.Y, 0);
            segment.transform.localRotation = Quaternion.Euler(0, 0, MathF.Atan2(dy, dx) * Mathf.Rad2Deg);
            var collider = segment.AddComponent<BoxCollider2D>();
            collider.enabled = false;
            collider.isTrigger = false;
            // Overlap adjacent segment ends slightly so a bend has no seams.
            collider.size = new Vector2(length + .05f, VoiceStoneRules.Thickness);
            colliders.Add(collider);
        }
    }
    private void BuildLetters(TextMeshPro template, string word, float cell, VoiceStonePoint origin, VoiceStonePoint[] centers, bool solid)
    {
        var elements = StringInfo.GetTextElementEnumerator(word);
        int index = 0, layers = solid ? 3 : 0;
        float glyphWidth = cell * .9f;
        // A vertical or curved stroke needs the same cell budget on both axes.
        float glyphHeight = Math.Min(.65f, glyphWidth);
        while (elements.MoveNext())
        {
            string letter = elements.GetTextElement();
            var center = centers[index++];
            float x = center.X - origin.X, y = center.Y - origin.Y;
            float z = y / 1000f;
            try
            {
                var rock = VoiceStoneRockGlyph.Acquire(template, letter);
                rockGlyphs.Add(rock);
                for (int depth = layers; depth >= 1; depth--)
                    RockLetter(rock.Sprite, glyphWidth, glyphHeight, new Vector3(x + depth * .018f, y - depth * .018f, z + depth * .008f), new Color(.3f, .32f, .35f));
                RockLetter(rock.Sprite, glyphWidth, glyphHeight, new Vector3(x, y, z - .01f), Color.white);
                continue;
            }
            catch (Exception ex) { NebulaAPI.Logging.NebulaLogger("TanukiVoiceStone").Error("Rock surface unavailable; using SDF text. " + ex); }
            for (int depth = layers; depth >= 1; depth--)
                Letter(template, letter, glyphWidth, glyphHeight, new Vector3(x + depth * .018f, y - depth * .018f, z + depth * .008f), new Color(.65f, .68f, .7f), true);
            Letter(template, letter, glyphWidth, glyphHeight, new Vector3(x, y, z - .01f), Color.white, false);
        }
    }

    // Render only the letters for the dictionary, without collision, sound or game events.
    private VoiceStoneVisual()
    {
        root = new GameObject("TanukiStoneGuide");
        root.layer = LayerMask.NameToLayer("Objects");
        root.transform.position = new Vector3(0, 0, -512);
    }

    internal static class Guide
    {
        internal const float Cell = .6f, Span = .8f;
        private static readonly Dictionary<(int font, string word), Sprite[]> sheets = new();

        internal static Image Letter(string word, int index, bool solid) => new WrapSpriteLoader(() =>
        {
            var template = PlayerControl.LocalPlayer?.cosmetics?.nameText;
            if (template == null || template.font == null) template = Nebula.VanillaAsset.StandardTextPrefab;
            var key = (template.font.GetInstanceID(), word);
            int count = VoiceStoneRules.Count(word);
            int tile = solid ? index + count : index;
            if (!sheets.TryGetValue(key, out var sprites) || !VoiceRoleIcons.IsAlive(sprites[tile]))
                sheets[key] = sprites = Bake(template, word, count);
            return sprites[tile];
        });

        // First row of glyphs is the flat drag preview. The remaining ones include
        // the same three offset layers as the placed letters on the map.
        private static Sprite[] Bake(TextMeshPro template, string word, int count)
        {
            int side = (int)Math.Ceiling(Math.Sqrt(2 * count));
            using var stone = new VoiceStoneVisual();
            try
            {
                var centers = new VoiceStonePoint[count];
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int tile = pass * count + i;
                        centers[i] = new((tile % side - (side - 1) / 2f) * Span,
                            (tile / side - (side - 1) / 2f) * Span);
                    }
                    stone.BuildLetters(template, word, Cell, default, centers, pass == 1);
                }
                // The fallback TMP font can add submeshes on a different layer.
                foreach (var child in stone.root.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = stone.root.layer;
                return GuideSpriteAtlas.Capture(stone.root.layer, side, 192, Span, 2 * count);
            }
            finally { stone.root.SetActive(false); }
        }
    }

    private void RockLetter(Sprite sprite, float width, float height, Vector3 position, Color color)
    {
        var obj = new GameObject("StoneRockLetter"); obj.layer = root.layer;
        obj.transform.SetParent(root.transform, false); obj.transform.localPosition = position;
        obj.transform.localScale = new Vector3(width / sprite.bounds.size.x, height / sprite.bounds.size.y, 1);
        var renderer = obj.AddComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.color = color;
    }
    private void Letter(TextMeshPro template, string value, float width, float height, Vector3 position, Color color, bool side)
    {
        var text = UnityEngine.Object.Instantiate(template, root.transform);
        for (int i = text.transform.childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(text.transform.GetChild(i).gameObject);
        text.name = "StoneLetter";
        text.transform.localPosition = position;
        text.transform.localRotation = Quaternion.identity;
        text.transform.localScale = Vector3.one;
        stoneMaterial ??= new VoiceStoneMaterial(template);
        text.fontSharedMaterial = side ? stoneMaterial.Side : stoneMaterial.Face;
        text.text = value;
        text.richText = false;
        text.color = color;
        text.enableVertexGradient = true;
        text.colorGradient = new VertexGradient(new Color(1, 1, 1), new Color(.86f, .87f, .89f), new Color(.62f, .64f, .67f), new Color(.48f, .5f, .53f));
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.pivot = new Vector2(.5f, .5f);
        text.rectTransform.sizeDelta = new Vector2(1f, 1f);
        text.fontSize = 5f;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enabled = true;
        text.gameObject.SetActive(true);
        text.ForceMeshUpdate();
        var bounds = text.textBounds;
        text.transform.localScale = new Vector3(width / Math.Max(.01f, bounds.size.x), height / Math.Max(.01f, bounds.size.y), 1f);
    }
    private void BindLocalCollider()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || local.Collider == null) return;
        localCollider = local.Collider;
        collisionIgnored = null;
        // Everyone overlapping a newly created word can leave it once. On each
        // client only the locally controlled body needs this collision exception.
        exitGrace = OverlapsLocal(.2f);
        UpdateCollision();
    }
    private bool OverlapsLocal(float padding)
    {
        if (localCollider == null) return false;
        foreach (var collider in colliders)
        {
            var relation = collider.Distance(localCollider);
            if (relation.isOverlapped || relation.distance <= padding * .5f) return true;
        }
        return false;
    }
    private void UpdateCollision()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || localCollider == null) return;
        if (exitGrace && !OverlapsLocal(.15f)) exitGrace = false;
        bool ignore = exitGrace || local.Data?.IsDead == true;
        if (collisionIgnored == ignore) return;
        foreach (var collider in colliders) Physics2D.IgnoreCollision(collider, localCollider, ignore);
        collisionIgnored = ignore;
    }
    public void Update()
    {
        if (disposed) return;
        if (Time.unscaledTimeAsDouble >= expires) { Dispose(); return; }
        if (localCollider == null) BindLocalCollider(); else UpdateCollision();
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var collider in colliders) collider.enabled = false;
        UnityEngine.Object.Destroy(root);
        stoneMaterial?.Dispose(); stoneMaterial = null;
        foreach (var glyph in rockGlyphs) glyph.Dispose(); rockGlyphs.Clear();
    }
}
