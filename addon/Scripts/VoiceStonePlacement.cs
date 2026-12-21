using System;

namespace TanukiBCL.Roles;

// Recognition is consumed once before this independent drawing deadline begins.
public sealed class VoiceStonePlacement
{
    public const double Duration = 15;
    public bool Pending { get; private set; }
    public int Sequence { get; private set; }
    public string Word { get; private set; } = "";
    public double Expires { get; private set; }

    public bool Begin(int sequence, string word, double now, int maximum)
    {
        if (Pending || sequence <= Sequence || !double.IsFinite(now) || now < 0 || !double.IsFinite(now + Duration) ||
            !VoiceStoneRules.TryWord(word, maximum, out string accepted)) return false;
        Sequence = sequence; Word = accepted; Expires = now + Duration; Pending = true;
        return true;
    }

    public bool TryPlace(int sequence, string word, double now, float[] path, float ownerX, float ownerY, float cellWidth,
        out VoiceStonePoint[] points, double deliveryGrace = 0)
    {
        points = Array.Empty<VoiceStonePoint>();
        if (!Pending || sequence != Sequence || !double.IsFinite(now) || now < 0 ||
            !double.IsFinite(deliveryGrace) || deliveryGrace < 0 || deliveryGrace > 1 || now >= Expires + deliveryGrace ||
            !string.Equals(word, Word, StringComparison.Ordinal) ||
            !VoiceStonePath.TryValidate(path, ownerX, ownerY, VoiceStoneRules.Count(Word), cellWidth, out points)) return false;
        Cancel();
        return true;
    }

    public void Cancel() { Pending = false; Word = ""; Expires = 0; }
}
