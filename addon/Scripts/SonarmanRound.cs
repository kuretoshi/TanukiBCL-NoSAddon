using System;
using System.Collections.Generic;

namespace TanukiBCL.Roles;

public readonly record struct SonarmanSignal(double Time, bool Speaking);
public readonly record struct SonarmanMark(double X, double Y, byte Source, double Expires);

public sealed class SonarmanRound
{
    // A missing heartbeat must not leave the microphone stuck on.
    public const double SignalLifetime = .3;
    private readonly Dictionary<byte, SonarmanSignal> voices = new();
    private readonly Dictionary<byte, (double Time, double Bearing)> positions = new();
    private readonly List<SonarmanMark> marks = new();
    private int sequence;
    private double previous, current, cooldown;
    public bool Running { get; private set; }
    public double Started { get; private set; }
    public double Ends { get; private set; }
    public double ReadyAt { get; private set; }
    public double Period { get; private set; }
    public IReadOnlyList<SonarmanMark> Marks => marks;
    public bool Active(double now) => Running && now < Ends;
    public double Remaining(double now) => Running ? Math.Max(0,Ends-now) : 0;
    public double Phase(double now) => !Running || Period <= 0 ? 0 : (Math.Max(0,now-Started) % Period) / Period;
    public bool Activate(int id, double now, double duration, double recharge, double period)
    {
        if (id <= sequence || Running || now < ReadyAt || !double.IsFinite(now) ||
            !double.IsFinite(duration) || duration < 1 || duration > 120 ||
            !double.IsFinite(recharge) || recharge < 0 || recharge > 180 ||
            !double.IsFinite(period) || period < .5 || period > 10) return false;
        sequence = id; Started = now; Ends = now + duration; cooldown = recharge;
        Period = period; Running = true;
        previous = current = now;
        ResetScan();
        return true;
    }

    private void ResetScan() { voices.Clear(); positions.Clear(); marks.Clear(); }

    // Advance the same clock used by the rendered needle. Only the ping waits for north.
    public bool Advance(double now)
    {
        if (!Active(now) || now < current) return false;
        previous = current;
        current = now;
        for (int i = marks.Count - 1; i >= 0; --i)
            if (marks[i].Expires <= now) marks.RemoveAt(i);
        return Math.Floor((current - Started) / Period) > Math.Floor((previous - Started) / Period);
    }

    // Clockwise turns from twelve o'clock, matching SonarmanVisual.Angle.
    internal static double Bearing(double dx, double dy)
    {
        double turns = Math.Atan2(dx, dy) / (2 * Math.PI);
        return turns < 0 ? turns + 1 : turns;
    }

    public void Scan(byte source, byte self, double dx, double dy, double range, SonarmanSignal? update)
    {
        if (!Active(current) || source == self) return;
        voices.TryGetValue(source, out var prior);
        var voice = prior;
        if (update is { } sample && sample.Time >= Started && sample.Time <= current && sample.Time >= prior.Time)
            voices[source] = voice = sample;

        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (!double.IsFinite(distance) || !double.IsFinite(range) || distance < .01 || distance > range)
        {
            positions.Remove(source);
            return;
        }

        double bearing = Bearing(dx, dy);
        double before = bearing;
        // Unwrap a moving target across north. A missing frame or teleport is not a path.
        if (positions.TryGetValue(source, out var last) && last.Time == previous && current - previous < .15)
        {
            double motion = Math.IEEERemainder(bearing - last.Bearing, 1);
            if (Math.Abs(motion) < .25) before -= motion;
        }
        positions[source] = (current, bearing);
        double from = (previous - Started) / Period - before;
        double to = (current - Started) / Period - bearing;
        // Crossing an integer means that the beam and the target have the same bearing.
        double crossing = to >= from ? Math.Floor(to) : Math.Ceiling(to);
        if (to >= from ? crossing <= from : crossing >= from) return;
        double hit = previous + (current - previous) * ((crossing - from) / (to - from));
        // A transition received after the crossing cannot change what was heard at it.
        if (voice.Time > hit) voice = prior;
        if (!voice.Speaking || voice.Time > hit || hit - voice.Time > SignalLifetime) return;

        for (int i = marks.Count - 1; i >= 0; --i)
            if (marks[i].Source == source) marks.RemoveAt(i);
        double angle = Phase(hit) * 2 * Math.PI;
        marks.Add(new(Math.Sin(angle), Math.Cos(angle), source, hit + Period));
    }
    public bool Stop(double now)
    {
        if (!Running) return false;
        ReadyAt = Math.Min(now,Ends) + cooldown;
        Running = false; ResetScan();
        return true;
    }
    public void Clear() { Running = false; ReadyAt = 0; ResetScan(); }
}
