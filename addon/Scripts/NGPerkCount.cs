using Nebula;
using TMPro;
using UnityEngine;

namespace TanukiBCL.Roles;

// The perk bar and meeting shortcut each own their label through the button hierarchy.
internal sealed class NGPerkCount
{
    private readonly Transform parent;
    private TextMeshPro? label;
    private int count;

    internal NGPerkCount(Transform parent) => this.parent = parent;

    internal void Update(int remaining)
    {
        if (remaining == count) return;
        count = remaining;
        if (remaining < 2)
        {
            if (label != null) label.gameObject.SetActive(false);
            return;
        }

        if (label == null)
        {
            label = Object.Instantiate(VanillaAsset.StandardTextPrefab, parent);
            label.gameObject.name = "TanukiNGPerkCount";
            label.gameObject.layer = parent.gameObject.layer;
            // Leave the bottom centre free for the native key guide or the meeting caption.
            label.transform.localPosition = new Vector3(.43f, -.43f, -1f);
            label.transform.localScale = Vector3.one;
            label.rectTransform.sizeDelta = new Vector2(.56f, .40f);
            label.alignment = TextAlignmentOptions.Right;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 1.8f;
            label.fontSizeMax = 3.5f;
            label.fontStyle = FontStyles.Bold;
            label.color = Color.white;
            label.outlineColor = new Color32(0, 0, 0, 255);
            label.outlineWidth = .22f;
            label.raycastTarget = false;
        }
        label.text = remaining.ToString(System.Globalization.CultureInfo.InvariantCulture);
        label.gameObject.SetActive(true);
    }
}
