using System;
using System.IO;
using UnityEngine;

namespace TanukiBCL.Roles;

internal sealed class HeroMusic
{
    private const int Rate = 24000;
    private const float Volume = .25f;
    private const double FadeSeconds = .05;
    private AudioSource? duel, alert, sudden;
    private AudioClip? duelClip, alertClip, suddenClip;
    private double? alertAt;

    internal void Start(bool timed)
    {
        if (SoundManager.Instance == null || SoundManager.Instance.MusicChannel == null) return;
        duel = Prepare("hero-duel", 64, out duelClip);
        // Decode before the fight so entering sudden death needs no ZIP reads.
        if (timed)
        {
            alert = Prepare("hero-sudden-alert", 3, out alertClip, loop: false);
            sudden = Prepare("hero-sudden-death", 48, out suddenClip);
        }
        if (duel == null) return;
        duel.volume = Volume;
        duel.Play();
    }

    private static AudioSource? Prepare(string name, int seconds, out AudioClip? clip, bool loop = true)
    {
        clip = null;
        GameObject? owner = null;
        try
        {
            // Addon resources are non-seekable, headerless mono PCM16-LE.
            using var stream = Virial.NebulaAPI.GetAddon("tanuki.bcl.roles")?.GetResource("Audio/" + name + ".pcm")?.AsStream()
                ?? throw new FileNotFoundException(name);
            using var reader = new BinaryReader(stream);
            int frames = seconds * Rate;
            var raw = reader.ReadBytes(frames * 2);
            if (raw.Length != frames * 2 || stream.ReadByte() != -1)
                throw new InvalidDataException("Unexpected PCM length.");
            var samples = new float[frames];
            for (int i = 0; i < frames; i++)
                samples[i] = unchecked((short)(raw[2 * i] | (raw[2 * i + 1] << 8))) / 32768f;
            clip = AudioClip.Create(name, frames, 1, Rate, false);
            if (!clip.SetData(samples, 0)) throw new InvalidDataException("Cannot load audio samples.");

            owner = new GameObject("TanukiHeroMusic-" + name);
            var source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = SoundManager.Instance.MusicChannel;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.clip = clip;
            return source;
        }
        catch (Exception ex)
        {
            if (owner != null) UnityEngine.Object.Destroy(owner);
            if (clip != null) UnityEngine.Object.Destroy(clip);
            clip = null;
            Virial.NebulaAPI.Logging.NebulaLogger("TanukiHero").Error(name + ": " + ex.Message);
            return null;
        }
    }

    internal void EnterSuddenDeath()
    {
        if (alertAt.HasValue || sudden == null) return;
        // Schedule on the audio clock so the switch does not depend on frame rate.
        double start = AudioSettings.dspTime + FadeSeconds;
        alertAt = start;
        if (duel != null) duel.SetScheduledEndTime(start);
        if (alert != null && alertClip != null)
        {
            alert.volume = Volume;
            alert.PlayScheduled(start);
            start += (double)alertClip.samples / alertClip.frequency;
        }
        sudden.volume = Volume;
        sudden.PlayScheduled(start);
    }

    internal void Update()
    {
        if (alertAt is not double end || duel == null) return;
        double remaining = end - AudioSettings.dspTime;
        if (remaining > 0)
            duel.volume = Volume * Mathf.Clamp01((float)(remaining / FadeSeconds));
        else
            Release(ref duel, ref duelClip);
    }

    private static void Release(ref AudioSource? source, ref AudioClip? clip)
    {
        if (source != null)
        {
            source.Stop();
            source.clip = null;
            UnityEngine.Object.Destroy(source.gameObject);
        }
        if (clip != null) UnityEngine.Object.Destroy(clip);
        source = null;
        clip = null;
    }

    internal void Close()
    {
        alertAt = null;
        Release(ref duel, ref duelClip);
        Release(ref alert, ref alertClip);
        Release(ref sudden, ref suddenClip);
    }
}
