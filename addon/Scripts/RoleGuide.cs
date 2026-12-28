using System.Collections.Generic;
using Virial;
using Virial.Assignable;
using Virial.Media;
using Virial.Media.Presentations;

namespace TanukiBCL.Roles;

// NoS builds both the dictionary page and its searchable Tips fragment from GetTips.
internal interface IAnimatedRoleDocument : DefinedAssignable, IAssignableDocument
{
    void DrawGuide(RoleGuide guide);
    bool IAssignableDocument.HasTips => true;
    IEnumerable<AssignableDocumentTip> IAssignableDocument.GetTips()
    {
        var guide = new RoleGuide();
        DrawGuide(guide);
        var key = "role." + InternalName;
        return new AssignableDocumentTip[] { (key + ".guide", guide.Animation, 2.53f), key + ".tips" };
    }
}

// Coordinates and text sizes use the same 5.55 x 2.30 canvas as the NoS Chain Shifter.
// Timelines are local to each open page. No game events, microphone or timers are needed.
internal sealed partial class RoleGuide
{
    private static readonly Color Blue = new(102, 218, 255);
    private static readonly Color Gold = new(255, 207, 96);
    private static readonly Color Green = new(112, 255, 132);
    private static readonly Color Red = new(255, 106, 106);
    private static readonly Color Muted = new(185, 193, 209);
    private const int WhiteCrew = 7, BlueCrew = 1, RedCrew = 0, YellowCrew = 5;
    private readonly PresentationLibrary lib = NebulaAPI.GUI.Presentation;
    internal Presentation Animation { get; } = NebulaAPI.GUI.Presentation.Create(new(5.55f, 2.3f), loopInterval: .35f);
    private float start, duration;

    private static string Tr(string key) => NebulaAPI.Language.Translate("tanuki.guide." + key);
    private float At(float seconds) => start + seconds;

    private void Scene(string caption, float seconds)
    {
        start += duration;
        duration = seconds;
        Put(lib.WrappedText(Tr(caption), new(0, .925f), 5.15f, 1.25f));
    }

    // All elements have an explicit end so no ghosts, labels or arrows survive a scene change.
    private T Put<T>(T element, float at = 0, float? until = null) where T : PresentationElement
    {
        Animation.Add(element);
        element.Hidden().At(At(at)).FadeIn(.12f).At(At((until ?? duration) - .15f)).FadeOut(.14f);
        return element.At(At(at));
    }

    private CrewElement Crew(int id, float x, float y = 0, float at = 0, float? until = null, bool left = false)
    {
        var actor = Put(lib.Crew(id, new(x, y), 1f), at, until);
        actor.FlipX.Initial = left;
        return actor;
    }

    private ImageElement Art(Image image, float x, float y, float size, float at = 0, float? until = null)
        => Put(lib.Image(image, new(x, y), size), at, until);

    private TextElement Label(string key, float x, float y, Color color, float at = 0, float? until = null)
        => Put(lib.Text(Tr(key), new(x, y), 1.25f, color), at, until);

    private void Cue(string key, float at, float? until = null, bool? success = null)
    {
        var color = success == null ? Gold : success.Value ? Green : Red;
        var label = Label(key, 0, -.9f, color, at, until);
        if (success == null) return;
        var mark = lib.Mark(success.Value ? MarkType.Check : MarkType.Cross, new(.09f, .015f), 2.15f, color);
        Put(mark.AttachTo(label, ElementCorner.TopRight), at, until).ScaleTo(1.25f, .14f).ScaleTo(1, .17f);
    }

    private RectangleElement Box(float x, float y, float width, float height, Color color, float at = 0, float? until = null)
        => Put(lib.Rectangle(new(x, y), new(width, height), color), at, until);

    private void Arrow(float from, float to, float y, Color color, float at, float? until = null, float travel = .65f)
    {
        var arrow = Put(lib.Arrow(new(from, y), new(to, y), color, .04f), at, until);
        arrow.Progress.Initial = 0;
        arrow.Progress.Add(At(at), travel, 1, Easing.Out);
    }

    private void Voice(float x, float y, float at, float until, Color color)
    {
        for (int i = -2; i <= 2; i++)
        {
            float height = i == 0 ? .28f : (i % 2 == 0 ? .11f : .19f);
            var bar = Box(x + i * .075f, y, .038f, height, color, at, until);
            for (float t = at; t + .4f < until; t += .4f)
                bar.ScaleTo(i % 2 == 0 ? .42f : 1.35f, .2f).ScaleTo(1, .2f);
        }
    }

    private void Wall(float x) => Box(x, 0, .095f, 1.29f, Muted);
}
