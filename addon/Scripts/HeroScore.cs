using System.Collections.Generic;
using Nebula;
using Nebula.Utilities;
using TMPro;
using UnityEngine;

namespace TanukiBCL.Roles;

// A non-interactive scoreboard in the space freed by the task tracker.
internal sealed class HeroScore
{
    private static readonly WrapSpriteLoader Blue = VoiceRoleIcons.Cached("HeroHud/Blue.png", 2f);
    private static readonly WrapSpriteLoader Red = VoiceRoleIcons.Cached("HeroHud/Red.png", 2f);
    private static readonly WrapSpriteLoader Bolt = VoiceRoleIcons.Cached("HeroHud/Bolt.png", .56f);
    private readonly List<SpriteRenderer> images = new(5);
    private readonly GameObject root;
    private readonly TextMeshPro allies, enemies;
    internal bool IsIntact => root != null && images.TrueForAll(image => image != null && VoiceRoleIcons.IsAlive(image.sprite));

    internal HeroScore(Transform parent, HeroKind team)
    {
        root = new GameObject("TanukiHeroSurvivors") { layer = LayerMask.NameToLayer("UI") };
        root.transform.SetParent(parent, false);
        root.SetAsUIAspectContent(AspectPosition.EdgeAlignments.LeftTop, new Vector3(2.20f, .36f, -30f));
        root.GetComponent<AspectPosition>().updateAlways = true;
        bool super = team == HeroKind.Super;
        allies = Side(-1, super);
        enemies = Side(1, !super);
        Art("Clash", Bolt.GetSprite(), 0f, -2f, false);
    }

    private SpriteRenderer Art(string name, Sprite sprite, float x, float z, bool flip)
    {
        var obj = new GameObject(name) { layer = root.layer };
        obj.transform.SetParent(root.transform, false);
        obj.transform.localPosition = new Vector3(x, 0, z);
        var image = obj.AddComponent<SpriteRenderer>();
        image.sprite = sprite;
        image.flipX = flip;
        images.Add(image);
        return image;
    }

    private TextMeshPro Side(int side, bool super)
    {
        var plate = (super ? Blue : Red).GetSprite();
        Art("Plate", plate, side * 1.01f, 0f, side > 0);
        var face = Art("Hero", super ? VoiceRoleIcons.SuperHeroSprite : VoiceRoleIcons.EvilHeroSprite,
            side * 1.76f, -1f, super == (side > 0));
        face.transform.localScale = Vector3.one * .46f;
        var label = Object.Instantiate(VanillaAsset.StandardTextPrefab, root.transform);
        label.gameObject.layer = root.layer;
        label.transform.localPosition = new Vector3(side * .88f, .006f, -1f);
        label.transform.localScale = Vector3.one;
        label.rectTransform.sizeDelta = new Vector2(1.15f, .355f);
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = .88f;
        label.fontSizeMax = 1.65f;
        label.enableWordWrapping = false;
        label.richText = true;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;
        label.outlineColor = new Color32(7, 14, 30, 255);
        label.outlineWidth = .16f;
        label.raycastTarget = false;
        label.gameObject.SetActive(true);
        return label;
    }

    internal void Set(int friendly, int hostile)
    {
        allies.text = string.Format(Virial.NebulaAPI.Language.Translate("tanuki.heroMode.allies"), $"<size=138%>{friendly}</size>");
        enemies.text = string.Format(Virial.NebulaAPI.Language.Translate("tanuki.heroMode.enemies"), $"<size=138%>{hostile}</size>");
    }

    internal void Close() { if (root != null) Object.Destroy(root); }
}
