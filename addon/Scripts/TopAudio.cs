using System.IO;
using AmongUs.Data;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TanukiBCL.Roles;

internal sealed class TopAudio
{
    private static AudioClip? launch, spin, hit;
    private AudioSource? sweep, rotor;
    private int revision = -1;
    private static float Level => Constants.ShouldPlaySfx() ? DataManager.Settings.Audio.SfxVolume : 0f;

    private static AudioClip Load(string name, int length)
    {
        using var stream = Virial.NebulaAPI.GetAddon("tanuki.bcl.roles")?.GetResource("Audio/" + name + ".pcm")?.AsStream()
            ?? throw new FileNotFoundException(name);
        var data = TopCues.Read(stream, length);
        var clip = AudioClip.Create(name, length, 1, TopCues.Rate, false);
        if (clip.SetData(data, 0)) return clip;
        Object.Destroy(clip);
        throw new InvalidDataException("Cannot load " + name);
    }

    private static AudioSource Source(GameObject owner)
    {
        var audio = owner.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;
        return audio;
    }

    internal void Stop()
    {
        if (sweep != null && sweep.isPlaying) sweep.Stop();
        if (rotor != null && rotor.isPlaying) rotor.Stop();
    }

    internal void Spin(GameObject owner, TopRound round, float distance)
    {
        double now = TopGame.Now;
        if (round.State != TopState.Spinning || round.Meeting || round.Remaining(now) <= 0 ||
            Nebula.Game.NebulaGameManager.Instance?.EndState != null)
        {
            Stop();
            return;
        }
        if (rotor == null || sweep == null)
        {
            if (!launch) launch = Load("top-launch", TopCues.LaunchSamples);
            if (!spin) spin = Load("top-spin", TopCues.LoopSamples);
            if (!hit) hit = Load("top-impact", TopCues.HitSamples);
            rotor = Source(owner);
            rotor.clip = spin;
            rotor.loop = true;
            sweep = Source(owner);
            sweep.clip = launch;
            sweep.loop = false;
        }
        float level = Level;
        sweep.volume = level * TopCues.Gain(round, now, distance);
        rotor.volume = level * TopCues.SpinGain(round, now, distance);
        bool newShot = revision != round.Revision;
        if (!newShot && rotor.isPlaying) return;

        int sample = TopCues.PlaybackSample(now - round.Started);
        if (newShot)
        {
            revision = round.Revision;
            Stop();
            if (sample < TopCues.LaunchSamples)
            {
                sweep.timeSamples = sample;
                sweep.Play();
            }
        }
        rotor.timeSamples = sample % TopCues.LoopSamples;
        rotor.Play();
    }

    internal static void Impact(ref AudioSource? audio)
    {
        if (Level <= 0) return;
        if (!hit) hit = Load("top-impact", TopCues.HitSamples);
        if (audio == null) audio = Source(new GameObject("TanukiTopHit"));
        audio.PlayOneShot(hit, Level);
    }
}
