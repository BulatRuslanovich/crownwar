namespace Warcrown.MusicStudio.Pieces;

/// <summary>Short, non-looping calls in the same acoustic space as the score.</summary>
public static class Cues
{
    public static void Render(string cache, string directory)
    {
        Directory.CreateDirectory(directory);
        var horn = new Sampler("horn", cache, Vsco.Horn, octaveShift: 12);
        var harp = new Sampler("harp", cache, Vsco.Harp);
        var piano = new Sampler("piano", cache, Vsco.UprightPiano);
        var drum = new Sampler("drum", cache, Vsco.Drum);

        void Save(string name, Mix mix)
        {
            mix.AddReverb(0.25f);
            mix.Scale(0.65f / mix.Peak());
            var audio = mix.ToStereo();
            int fade = audio.Rate / 5;
            for (int i = 0; i < fade; i++)
            {
                audio.Left[^(i + 1)] *= i / (float)fade;
                audio.Right[^(i + 1)] *= i / (float)fade;
            }
            Wav.Write(Path.Combine(directory, name + ".wav"), audio);
        }

        var alert = new Mix(120, 1.45);
        drum.Play(alert, 0, 0.6, 60, 0.52f);
        horn.Play(alert, 0.01, 0.22, 57, 0.7f, attack: 0.02, skip: 0.07);
        horn.Play(alert, 0.29, 0.44, 62, 0.66f, attack: 0.04, swell: 0.25f);
        Save("Alert", alert);

        var wave = new Mix(120, 2.8);
        horn.Play(wave, 0, 0.83, 43, 0.72f, attack: 0.1, swell: 0.4f);
        horn.Play(wave, 1, 1.05, 50, 0.79f, attack: 0.06, swell: 0.3f);
        Save("Horn", wave);

        void Phrase(string name, Sampler voice, double step, params int[] notes)
        {
            var mix = new Mix(120, step * notes.Length + 1.25);
            for (int i = 0; i < notes.Length; i++)
                voice.Play(mix, i * step, 0.9, notes[i], i == 0 ? 0.57f : 0.49f);
            Save(name, mix);
        }
        Phrase("UnitReady", harp, 0.12, 69, 76);
        Phrase("Promotion", harp, 0.1, 62, 69, 74);
        Phrase("BuildingCompleted", piano, 0.14, 50, 57, 62);
        Phrase("Victory", piano, 0.19, 50, 57, 64, 69, 74);
        Phrase("Defeat", piano, 0.31, 57, 53, 52, 50);
    }
}
