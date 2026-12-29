using System;
using Godot;

namespace Warcrown.Audio;

public sealed partial class SoundBank
{
    // Short mono transients generated once per match. A gallop has a fast pair of hoof strikes between two
    // heavier beats. The ring of a glancing blow uses inharmonic, independently decaying metal resonances.
    private static AudioStreamWav Percussion(Sound sound)
    {
        const int rate = 22050;
        int frames = (int)(rate * (sound == Sound.Hooves ? 0.39 : 0.29));
        var pcm = new byte[frames * 2];
        var random = new Random(710);

        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / rate;
            double noise = random.NextDouble() * 2 - 1;
            double sample = sound == Sound.Hooves
                ? Hoof(t, 121, noise) + 0.68 * Hoof(t - 0.086, 168, noise)
                    + 0.55 * Hoof(t - 0.134, 184, noise) + 0.91 * Hoof(t - 0.213, 116, noise)
                : 0.25 * noise * Math.Exp(-160 * t) + 0.32 * Ring(t, 936, 19)
                    + 0.24 * Ring(t, 1594, 25) + 0.15 * Ring(t, 2871, 38) + 0.08 * Ring(t, 4510, 57);
            short value = (short)(Math.Clamp(sample, -1, 1) * 29500);
            pcm[i * 2] = (byte)value;
            pcm[i * 2 + 1] = (byte)(value >> 8);
        }

        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
    }

    private static double Ring(double t, double pitch, double decay) =>
        Math.Sin(t * Math.Tau * pitch) * Math.Exp(-t * decay);

    private static double Hoof(double t, double pitch, double noise) => t < 0 ? 0 :
        0.61 * Ring(t, pitch * (1 + 0.6 * Math.Exp(-75 * t)), 37) + 0.18 * Ring(t, pitch * 3.2, 67)
            + 0.31 * noise * Math.Exp(-128 * t);
}
