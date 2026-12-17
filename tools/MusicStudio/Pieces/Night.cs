namespace Warcrown.MusicStudio.Pieces;

/// <summary>
/// The night, in the same three versions as <see cref="Day"/>. E minor in a slow 4/4 at 66 bpm: 40 bars, 145 s, five
/// blocks of eight bars on two chord rows — N (Em9 – Cmaj7♯11 – Am9 – B7sus4 – Em9 – Cmaj7♯11 – Am9 – B7♭9) and the
/// theme's row M (Gmaj7 – F♯m7♭5 – Em9 – Cmaj7 – Am9 – D6/9 – Bsus4 – B7♭9).
/// Calm: scattered harp and piano over bowed bass, cello then violin over M.
/// Tension adds a heartbeat on hand drum, plucks on 3 and a faint violin tremolo.
/// Battle trades those for broken sixteenths (3 + 3 + 2) in the strings over drum and horn.
/// </summary>
public static class Night
{
    private static readonly Chord Em9 = new(40, new[] { 66, 67, 71, 74 });
    private static readonly Chord Cmaj7Sharp11 = new(36, new[] { 64, 66, 67, 71 });
    private static readonly Chord Am9 = new(33, new[] { 60, 64, 67, 71 });
    private static readonly Chord B7Sus4 = new(35, new[] { 64, 66, 69, 71 });
    private static readonly Chord B7Flat9 = new(35, new[] { 63, 66, 69, 72 });
    private static readonly Chord Gmaj7 = new(43, new[] { 62, 66, 67, 71 });
    private static readonly Chord FSharpHalfDim = new(42, new[] { 64, 66, 69, 72 });
    private static readonly Chord Cmaj7 = new(36, new[] { 64, 67, 71, 72 });
    private static readonly Chord D69 = new(38, new[] { 64, 66, 69, 71 });

    private static readonly Chord[] N = { Em9, Cmaj7Sharp11, Am9, B7Sus4, Em9, Cmaj7Sharp11, Am9, B7Flat9 };
    private static readonly Chord[] M = { Gmaj7, FSharpHalfDim, Em9, Cmaj7, Am9, D69, B7Sus4, B7Flat9 };

    /// <summary>Which blocks are the theme's (row M); the others are row N.</summary>
    private static readonly bool[] Form = { false, false, true, false, true };

    /// <summary>The theme over M: (bar, beat, beats, note).</summary>
    private static readonly (int, double, double, int)[] Theme =
    {
        (0, 0, 3, 83), (0, 3, 1, 81),
        (1, 0, 2, 84), (1, 2, 2, 81),
        (2, 0, 4, 79),
        (3, 0, 2, 76), (3, 2, 1, 79), (3, 3, 1, 83),
        (4, 0, 3, 84), (4, 3, 1, 83),
        (5, 0, 4, 81),
        (6, 0, 2, 76), (6, 2, 2, 78),
        (7, 0, 4, 75),
    };

    private static readonly int[] Quarters = { 1, -1, 3, -1 };
    private static readonly float[] Even = { 1f, 0.8f, 0.9f, 0.8f };
    /// <summary>Sixteenths grouped 3 + 3 + 2 (twice a bar): where the accents fall.</summary>
    private static readonly float[] Broken = { 0.85f, 0.45f, 0.5f, 0.8f, 0.45f, 0.5f, 0.75f, 0.45f };
    /// <summary>The violin's spiccato figure over a chord's hand tones (one per sixteenth of a half bar).</summary>
    private static readonly int[] Figure = { 3, 1, 2, 3, 1, 2, 3, 2 };

    public static Stereo[] Render(string cache) => Ensemble.RenderLayers(level => Compose(cache, level));

    private static Ensemble Compose(string cache, int level)
    {
        var q = new Ensemble(cache, bpm: 66, bars: Form.Length * 8, beatsPerBar: 4, level);
        for (int block = 0; block < Form.Length; block++)
        {
            bool theme = Form[block];
            var row = theme ? M : N;
            int first = block * 8;

            for (int i = 0; i < 8; i++)
            {
                int bar = first + i;
                var chord = row[i];
                int root = chord.PizzBass;

                if (i % 2 == 0)
                    q.PianoBar(bar, chord, theme ? 0.28f : 0.32f, Quarters, Even, step: 1);
                else
                {
                    q.Harp(bar, 0.5, 3, chord.Hand[0] - 12, 0.46f);
                    if (i != 7)
                        q.Harp(bar, 2.5, 2, chord.Hand[3], 0.34f);
                }
                if (i != 7)
                    q.Bow(bar, 0, 3.85, root, 0.34f);
                if (!theme && i == 4)
                    q.CelloLine(bar, 0.31f, new (int, double, double, int)[]
                    {
                        (0, 0.5, 4.5, 59), (1, 1, 2, 55), (1, 3, 1, 54), (2, 0, 3, 52)
                    });

                if (!theme && i is 0 or 2)
                    q.Echo(bar, i == 0 ? 1.5 : 2, chord.Hand[2], 0.32f);

                if (level == 1)
                {
                    q.Drum(bar, 0, 0.41f);
                    q.Drum(bar, 0.4, 0.29f);
                    if (i != 7)
                        q.Pluck(bar, 2, 1.5, root, 0.43f);
                    if (!theme && i is 2 or 6)
                        q.ViolinTrem(bar, 0.5, 3, chord.Hand[1], 0.2f);
                }
                else if (level == 2)
                {
                    if (!theme && i is 0 or 5)
                        q.Horn(bar, 0, 2.5, root + 19, 0.42f);
                    q.Drum(bar, 0, 0.62f);
                    q.Drive(bar, 0, root, 0.54f);
                    if (i == 7)
                        continue;
                    q.Drum(bar, i % 2 == 0 ? 1.5 : 2.75, 0.49f);
                    q.PianoNote(bar, 2, 1.7, root, 0.34f, -0.25f);
                    if (i is 2 or 6)
                        q.Drum(bar, 3.5, 0.36f);
                    // One half-bar of sixteenths, answered by low strings on the next bar.
                    for (int s = 0; s < 8; s++)
                    {
                        if (i % 2 == 1)
                            q.ViolinBounce(bar, 2 + s * 0.25, chord.Hand[Figure[s]], Broken[s] * 0.41f);
                        else if (s is 3 or 6 or 7)
                            q.Drive(bar, s * 0.25, root, Broken[s] * 0.59f);
                    }
                }
            }
            if (block == 2)
                q.CelloLine(first, 0.335f, Theme.Select(n => (n.Item1, n.Item2, n.Item3, n.Item4 - 24)));
            else if (theme)
                q.ViolinLine(first, 0.5f, Theme, swell: 0.1f); // the same in every version, so the crossfade keeps one violin
        }
        return q;
    }
}
