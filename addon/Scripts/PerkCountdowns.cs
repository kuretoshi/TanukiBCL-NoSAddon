using Nebula;
using Nebula.Utilities;
using TMPro;
using UnityEngine;

namespace TanukiBCL.Roles;

// These indicators outlive the spent perk button. The clocks stay with their
// respective effects, including the task timer that pauses during meetings.
internal sealed class PerkCountdowns
{
    private GameObject? root;
    private readonly Indicator?[] rows = new Indicator?[6];
    private int visible;

    internal void Update(int ok, (NGReward kind, int seconds) task, bool paused, (NGReward kind, int seconds) ship)
    {
        if (ok <= 0 && task.seconds <= 0 && ship.seconds <= 0) { Close(); return; }
        if (!Prepare()) return;
        int index = 0;
        if (ok > 0) Show(index++, NGWordPerks.SpriteFor(NGReward.OkWord), ok);
        if (task.seconds > 0) Show(index++, NGWordPerks.SpriteFor(task.kind), task.seconds, paused);
        if (ship.seconds > 0) Show(index++, NGWordPerks.SpriteFor(ship.kind), ship.seconds);
        Finish(index);
    }

    internal void UpdateHero(int boost, int slow, int stop, int sonar, int laser, int mapping)
    {
        if (boost <= 0 && slow <= 0 && stop <= 0 && sonar <= 0 && laser <= 0 && mapping <= 0) { Close(); return; }
        if (!Prepare()) return;
        int index = 0;
        if (boost > 0) Show(index++, HeroPerks.SpriteFor(HeroPerk.SpeedUp), boost);
        if (slow > 0) Show(index++, HeroPerks.SpriteFor(HeroPerk.SpeedDown), slow);
        if (stop > 0) Show(index++, HeroPerks.SpriteFor(HeroPerk.KillStop), stop);
        if (sonar > 0) Show(index++, HeroPerks.SpriteFor(HeroPerk.Sonar), sonar);
        if (laser > 0) Show(index++, HeroPerks.SpriteFor(HeroPerk.Laser), laser);
        if (mapping > 0) Show(index++, HeroPerks.SpriteFor(HeroPerk.Mapping), mapping);
        Finish(index);
    }

    private bool Prepare()
    {
        var parent = HeroSpeechHost.IsPresent(MeetingHud.Instance) ? MeetingHud.Instance.transform : HudManager.Instance?.transform;
        if (parent == null) { Close(); return false; }
        if (root == null || root.transform.parent != parent)
        {
            Close();
            root = new GameObject("TanukiPerkCountdowns") { layer = LayerMask.NameToLayer("UI") };
            root.transform.SetParent(parent, false);
            root.SetAsUIAspectContent(AspectPosition.EdgeAlignments.RightTop, new Vector3(.51f, 1.31f, -70f));
            root.GetComponent<AspectPosition>().updateAlways = true;
        }
        return true;
    }

    private void Finish(int index)
    {
        for (int i = index; i < visible; ++i) rows[i]!.Icon.gameObject.SetActive(false);
        visible = index;
    }

    private void Show(int index, Sprite sprite, int seconds, bool paused = false)
    {
        var row = rows[index] ??= new Indicator(root!, index);
        if (index >= visible) row.Icon.gameObject.SetActive(true);
        row.Update(sprite, seconds, paused);
    }

    internal void Close()
    {
        if (root != null) Object.Destroy(root);
        root = null;
        if (visible != 0) System.Array.Clear(rows, 0, rows.Length);
        visible = 0;
    }

    private sealed class Indicator
    {
        internal readonly SpriteRenderer Icon;
        private readonly TextMeshPro label;
        private Sprite? current;
        private int remaining;
        private bool frozen;

        internal Indicator(GameObject parent, int index)
        {
            var obj = new GameObject("PerkTimer") { layer = parent.layer };
            obj.transform.SetParent(parent.transform, false);
            obj.transform.localPosition = new Vector3(-.8f * (index / 3), -.86f * (index % 3), 0);
            obj.transform.localScale = Vector3.one * .38f;
            Icon = obj.AddComponent<SpriteRenderer>();
            Icon.sortingOrder = 20;
            label = Object.Instantiate(VanillaAsset.StandardTextPrefab, obj.transform);
            label.gameObject.layer = parent.layer;
            label.transform.localPosition = new Vector3(0, -1.02f, -1);
            label.transform.localScale = Vector3.one;
            label.rectTransform.sizeDelta = new Vector2(1.95f, .54f);
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 1.4f;
            label.fontSizeMax = 2.35f;
            label.fontStyle = FontStyles.Bold;
            label.outlineColor = new Color32(0, 0, 0, 255);
            label.outlineWidth = .22f;
            label.raycastTarget = false;
            label.gameObject.SetActive(true);
        }

        internal void Update(Sprite sprite, int seconds, bool paused)
        {
            if (current != sprite)
            {
                Icon.sprite = sprite;
                current = sprite;
            }
            if (remaining == seconds && frozen == paused) return;
            remaining = seconds;
            frozen = paused;
            label.text = string.Format(NGWordPerks.Text("seconds"), seconds);
            label.color = paused ? new Color(.65f, .85f, 1f) : seconds <= 5 ? new Color(1f, .57f, .3f) : Color.white;
        }
    }
}
