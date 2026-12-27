using System;
using Nebula;
using Nebula.Utilities;
using TMPro;
using UnityEngine;

namespace TanukiBCL.Roles;

internal sealed class NGWordMeetingButton : IDisposable
{
    private readonly GameObject root;
    private readonly SpriteRenderer icon;
    private readonly TextMeshPro label;
    private readonly string name;
    private int count;
    private bool usable, hovered;

    public NGWordMeetingButton(Transform parent, Sprite sprite, string name, Action click)
    {
        this.name = name;
        root = new GameObject("TanukiNGAbility") { layer = LayerMask.NameToLayer("UI") };
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(-3.35f, 2.42f, -30f);
        root.transform.localScale = Vector3.one * .43f;
        icon = root.AddComponent<SpriteRenderer>();
        icon.sprite = sprite;
        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(1.9f, 1.85f);
        collider.offset = new Vector2(0f, -.12f);
        collider.isTrigger = true;
        var button = root.SetUpButton(true);
        button.OnClick.AddListener(() => { if (usable) click(); });
        button.OnMouseOver.AddListener(() => hovered = true);
        button.OnMouseOut.AddListener(() => hovered = false);
        label = UnityEngine.Object.Instantiate(VanillaAsset.StandardTextPrefab, root.transform);
        label.gameObject.SetActive(true);
        label.transform.localPosition = new Vector3(0, -.86f, -1);
        label.rectTransform.sizeDelta = new Vector2(2.12f, .5f);
        label.alignment = TextAlignmentOptions.Center;
        label.enableWordWrapping = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = .8f;
        label.fontSizeMax = 1.35f;
    }

    public void Update(bool available, int remaining)
    {
        if (root == null) return;
        usable = available;
        icon.color = !usable ? Color.gray : hovered ? new Color(.55f, 1f, 1f) : Color.white;
        label.color = usable ? Color.white : Color.gray;
        if (count == remaining) return;
        count = remaining;
        label.text = name + " ×" + count;
    }

    public void Dispose()
    {
        usable = false;
        if (root != null) UnityEngine.Object.Destroy(root);
    }
}
