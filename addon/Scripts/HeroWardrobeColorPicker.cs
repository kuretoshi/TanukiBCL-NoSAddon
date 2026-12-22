using System;
using System.Collections.Generic;
using Nebula;
using Nebula.Behavior;
using Nebula.Modules;
using Nebula.Modules.Cosmetics;
using Nebula.Modules.GUIWidget;
using Nebula.Utilities;
using UnityEngine;
using Virial;
using Virial.Media;
using Virial.Text;

namespace TanukiBCL.Roles;

// Reuse NoS's actual wheel/knob/chip assets and palette math. A NebulaPlayerTab
// instance cannot be reused: its callbacks write MyColor and broadcast ordinary
// player colors. This picker sends changes only to the hero appearance draft.
internal sealed class HeroWardrobeColorPicker : IDisposable
{
    private static readonly Image WheelImage = SpriteLoader.FromResource("Nebula.Resources.Palette.png",100f);
    private static readonly Image TargetImage = SpriteLoader.FromResource("Nebula.Resources.TargetIcon.png",100f);
    private static readonly Image BrightnessImage = SpriteLoader.FromResource("Nebula.Resources.PaletteBrightness.png",100f);
    private static readonly Image KnobImage = SpriteLoader.FromResource("Nebula.Resources.PaletteKnob.png",100f);
    private readonly GameObject root;
    private readonly SpriteRenderer wheel, target, bar, knob, hoverKnob;
    private readonly PassiveButton wheelButton, barButton;
    private readonly Action<string,bool> changed;
    private readonly List<MetaScreen> windows = new();
    private string selected, shown;
    private byte hue, distance = 8;
    private float brightness = 1, lastPreview;
    private bool hasParameters, disposed;
    internal HeroWardrobeColorPicker(Transform parent, float x, float y, float diameter, string color, Action<string,bool> changed)
    {
        this.changed = changed; selected = shown = color;
        root = new GameObject("HeroNoSColorPicker"); root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(parent,false); root.transform.localPosition = new Vector3(x,y,-.2f);
        root.transform.localScale = Vector3.one*(diameter/(HeroColorPickerGeometry.Radius*2));
        wheel = ImageLayer("DynamicPalette",root.transform,WheelImage,new Vector3(0,0,0));
        var circle = wheel.gameObject.AddComponent<CircleCollider2D>(); circle.radius = HeroColorPickerGeometry.Radius; circle.isTrigger = true;
        wheelButton = wheel.gameObject.SetUpButton(); wheelButton.OnClick.AddListener(SelectWheel);
        target = ImageLayer("TargetIcon",wheel.transform,TargetImage,new Vector3(0,0,-.02f));
        bar = ImageLayer("BrightnessPalette",root.transform,BrightnessImage,new Vector3(2.7f,0,0));
        var rect = bar.gameObject.AddComponent<BoxCollider2D>(); rect.size = new Vector2(.31f,HeroColorPickerGeometry.BrightnessHeight); rect.isTrigger = true;
        barButton = bar.gameObject.SetUpButton(true); barButton.OnClick.AddListener(SelectBrightness);
        knob = ImageLayer("BrightnessKnob",bar.transform,KnobImage,new Vector3(0,0,-.02f));
        hoverKnob = ImageLayer("BrightnessPreviewKnob",bar.transform,KnobImage,new Vector3(0,0,-.015f));
        hoverKnob.color = new UnityEngine.Color(0,.6f,1,.5f); hoverKnob.gameObject.SetActive(false);
        Locate(color); PositionTargets();
    }
    private static SpriteRenderer ImageLayer(string name, Transform parent, Image image, Vector3 position)
    {
        var obj = new GameObject(name); obj.layer = LayerMask.NameToLayer("UI"); obj.transform.SetParent(parent,false); obj.transform.localPosition = position;
        var renderer = obj.AddComponent<SpriteRenderer>(); renderer.sprite = image.GetSprite(); renderer.sharedMaterial = HatManager.Instance.DefaultShader;
        return renderer;
    }
    private Vector3 Pointer(Transform relative) => relative.InverseTransformPoint(UnityHelper.ScreenToWorldPoint(Input.mousePosition,root.layer));
    private static string Hex(Virial.Color c) => $"#{(byte)Math.Clamp((int)(c.R*255),0,255):X2}{(byte)Math.Clamp((int)(c.G*255),0,255):X2}{(byte)Math.Clamp((int)(c.B*255),0,255):X2}";
    private string PaletteColor(byte h, byte d, float b) => Hex(DynamicPalette.AllColorPalette[0].GetColor(h,d,b));
    private void Locate(string color)
    {
        hasParameters = false;
        if (HeroCostumeColor.Normalize(color).Length == 0) return;
        var rgb = HeroCostumeColor.Rgb(color);
        double best = double.MaxValue;
        for (int h = 0; h < 64; h++) for (int d = 0; d < 24; d++)
        {
            var c = DynamicPalette.AllColorPalette[0].GetColor((byte)h,(byte)d,1);
            double norm = c.R*c.R+c.G*c.G+c.B*c.B;
            double shade = Math.Clamp((c.R*rgb.r+c.G*rgb.g+c.B*rgb.b)/(255*norm),.5,1);
            double error = Math.Pow(c.R*shade-rgb.r/255d,2)+Math.Pow(c.G*shade-rgb.g/255d,2)+Math.Pow(c.B*shade-rgb.b/255d,2);
            if (error >= best) continue;
            best = error; hue = (byte)h; distance = (byte)d; brightness = (float)(shade*2-1);
        }
        // Arbitrary fixed RGB codes may not lie on NoS's wheel. Keep their
        // exact RGB and omit the cursor, as the native fixed-color editor does.
        hasParameters = best < 3d/(255*255);
    }
    private void PositionTargets()
    {
        var point = HeroColorPickerGeometry.ToPoint(hue,distance);
        target.transform.localPosition = new Vector3(point.x,point.y,-.02f); target.gameObject.SetActive(hasParameters);
        knob.transform.localPosition = new Vector3(0,(brightness-.5f)*HeroColorPickerGeometry.BrightnessHeight,-.02f);
        knob.gameObject.SetActive(hasParameters);
        PaintBar();
    }
    private void PaintBar()
    {
        if (hasParameters) bar.color = DynamicPalette.AllColorPalette[0].GetColor(hue,distance,1).ToUnityColor();
        else if (selected.Length > 0) { var rgb = HeroCostumeColor.Rgb(selected); bar.color = new UnityEngine.Color(rgb.r/255f,rgb.g/255f,rgb.b/255f,1); }
        else bar.color = UnityEngine.Color.white;
    }
    private void Show(string color, bool commit)
    {
        if (disposed) return;
        if (commit) selected = color;
        if (shown == color && !commit) return;
        shown = color; changed(color,commit);
    }
    private void SelectWheel()
    {
        if (disposed) return;
        var p = Pointer(wheel.transform); (hue,distance) = HeroColorPickerGeometry.FromPoint(p.x,p.y);
        if (!hasParameters) brightness = 1;
        hasParameters = true; PositionTargets(); Show(PaletteColor(hue,distance,brightness),true);
    }
    private void SelectBrightness()
    {
        if (disposed || !hasParameters) return;
        brightness = HeroColorPickerGeometry.Brightness(Pointer(bar.transform).y);
        PositionTargets(); Show(PaletteColor(hue,distance,brightness),true);
    }
    internal void Fixed(string color)
    {
        color = HeroCostumeColor.Normalize(color); selected = color; Locate(color); PositionTargets(); Show(color,true);
    }
    internal void Tick()
    {
        if (disposed || root == null || !root.activeInHierarchy) return;
        windows.RemoveAll(w => w == null);
        bool modal = windows.Exists(w => w != null);
        var over = PassiveButtonManager.Instance == null ? null : PassiveButtonManager.Instance.currentOver;
        bool dragging = !modal && over == barButton && Input.GetMouseButton(0) && hasParameters;
        hoverKnob.gameObject.SetActive(dragging);
        if (dragging)
        {
            float b = HeroColorPickerGeometry.Brightness(Pointer(bar.transform).y);
            hoverKnob.transform.localPosition = new Vector3(0,(b-.5f)*HeroColorPickerGeometry.BrightnessHeight,-.015f);
            if (Time.unscaledTime-lastPreview >= .05f) { lastPreview = Time.unscaledTime; Show(PaletteColor(hue,distance,b),false); }
        }
        else if (!modal && over == wheelButton)
        {
            if (Time.unscaledTime-lastPreview < .05f) return;
            lastPreview = Time.unscaledTime;
            var p = Pointer(wheel.transform); var hd = HeroColorPickerGeometry.FromPoint(p.x,p.y);
            bar.color = DynamicPalette.AllColorPalette[0].GetColor(hd.hue,hd.distance,1).ToUnityColor();
            Show(PaletteColor(hd.hue,hd.distance,hasParameters ? brightness : 1),false);
        }
        else { PaintBar(); Show(selected,false); }
    }
    private MetaScreen Window(float width, float height)
    {
        Show(selected,false);
        var parent = UnityHelper.FindCamera(root.layer)?.transform;
        var window = MetaScreen.GenerateWindow(new Vector2(width,height),parent,Vector3.zero,true,true);
        windows.Add(window); return window;
    }
    private static TextAttribute Attr(float width, float height = .35f) => new(HeroCostumeWardrobe.Attribute(width,height)) { FontSize = new(1.8f,1.5f,1.8f) };
    internal void OpenCode(HeroKind kind)
    {
        var window = Window(5.8f,2.2f);
        string value = selected.Length > 0 ? selected : kind == HeroKind.Super ? "#163DFF" : "#45424A", error = "";
        var field = new GUITextField(GUIAlignment.Center,new(4.8f,.4f)) { DefaultText = value, MaxLines = 1, FontSize = 1.8f,
            IsSharpField = false, WithMaskMaterial = false, LostFocusAction = text => value = text,
            TextPredicate = c => c == '#' || c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F' };
        window.SetWidget(NebulaAPI.GUI.VerticalHolder(GUIAlignment.Center,
            NebulaAPI.GUI.LocalizedText(GUIAlignment.Center,Attr(5f),"inventory.palette.colorCode.mainColor"),field,
            NebulaAPI.GUI.RealtimeText(GUIAlignment.Center,Attr(5f),() => error,20),
            NebulaAPI.GUI.HorizontalHolder(GUIAlignment.Center,
                NebulaAPI.GUI.LocalizedButton(GUIAlignment.Center,Attr(2f),"ui.dialog.confirmation",_ => {
                    TextField.LoseAllFocus(); string color = HeroCostumeColor.Normalize(value);
                    if (color.Length == 0) { error = HeroCostumeWardrobe.T("invalidColor"); return; }
                    Fixed(color); window.CloseScreen();
                }),
                NebulaAPI.GUI.RawButton(GUIAlignment.Center,Attr(2f),HeroCostumeWardrobe.T("back"),_ => window.CloseScreen()))),new Virial.Compat.Vector2(.5f,.5f),out _);
        HeroCostumeWardrobe.BindButtons(window.gameObject);
    }
    internal void OpenCatalogue()
    {
        var window = Window(6.7f,4.2f);
        var inner = new MetaWidgetOld();
        foreach (var category in DynamicPalette.ColorCatalogue)
        {
            inner.Append(new MetaWidgetOld.Text(new(TextAttributeOld.BoldAttr) { FontMaterial = VanillaAsset.StandardMaskedFontMaterial }) { TranslationKey = "inventory.catalogue."+category.Key });
            inner.Append(category.Value,col => new MetaWidgetOld.Image(DynamicPalette.colorButtonSprite.GetSprite()) {
                Width = .96f, Alignment = IMetaWidgetOld.AlignmentOption.Left,
                PostBuilder = renderer => {
                    renderer.color = col.MainColor.AsColor.ToUnityColor(); renderer.sortingOrder = 20; renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                    var back = UnityEngine.Object.Instantiate(renderer,renderer.transform.parent); back.sprite = DynamicPalette.colorBackSprite.GetSprite();
                    back.transform.localPosition += new Vector3(0,0,.1f); back.sortingOrder = 10; back.color = col.ShadowColor.AsColor.ToUnityColor();
                    var collider = renderer.gameObject.AddComponent<BoxCollider2D>(); collider.size = new Vector2(.7f,.5f); collider.isTrigger = true;
                    var button = renderer.gameObject.SetUpButton(true);
                    button.OnClick.AddListener(() => { Fixed(Hex(col.MainColor.AsColor)); window.CloseScreen(); });
                    button.OnMouseOver.AddListener(() => NebulaManager.Instance.SetHelpWidget(button,col.DisplayName));
                    button.OnMouseOut.AddListener(() => NebulaManager.Instance.HideHelpWidgetIf(button));
                }
            },6,-1,0,.65f);
        }
        var widget = new MetaWidgetOld(); widget.Append(new MetaWidgetOld.ScrollView(new Vector2(6.7f,3.9f),inner,true)); window.SetWidget(widget);
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        foreach (var window in windows) if (window != null) window.CloseScreen(); windows.Clear();
        if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
    }
}
