namespace Warcrown.MusicStudio.Pieces;

/// <summary>
/// The day, in three versions the game crossfades between by how hot the fighting is. A Dorian in 7/8 (eighths
/// grouped 2 + 2 + 3) at 240 eighths a minute: 80 bars, 140 s, ten blocks of eight bars on two chord rows —
/// X (Am9 – Cmaj7♯11 – D6/9 – Am9 – Fmaj7 – G6 – Em7 – Am9) and Y (Fmaj9 – G6 – Em7 – Am9 – Fmaj9 – G6 – Esus4 – E7♭9).
/// Calm: harp and piano alternate under a dialogue between flute and violin.
/// Tension adds hand drum, plucks, a low piano pulse and brief violin tremolo.
/// Battle trades those for horn calls, drums and short string strokes.
/// </summary>
public static class Day
{
    private static readonly Chord Am9 = new(33, new[] { 67, 71, 72, 76 });
    private static readonly Chord Cmaj7Sharp11 = new(36, new[] { 66, 67, 71, 76 });
    private static readonly Chord D69 = new(38, new[] { 66, 69, 71, 76 });
    private static readonly Chord Fmaj7 = new(41, new[] { 64, 69, 72, 76 });
    private static readonly Chord G6 = new(43, new[] { 64, 67, 71, 74 });
    private static readonly Chord Em7 = new(40, new[] { 67, 71, 74, 78 });
    private static readonly Chord Fmaj9 = new(41, new[] { 67, 69, 72, 76 });
    private static readonly Chord Esus4 = new(40, new[] { 64, 69, 71, 76 });
    private static readonly Chord E7Flat9 = new(40, new[] { 62, 65, 68, 71 });

    private static readonly Chord[] X = { Am9, Cmaj7Sharp11, D69, Am9, Fmaj7, G6, Em7, Am9 };
    private static readonly Chord[] Y = { Fmaj9, G6, Em7, Am9, Fmaj9, G6, Esus4, E7Flat9 };

    private enum Block { X, XTheme, XAnswer, Y, YLine }

    private static readonly Block[] Form =
        { Block.X, Block.X, Block.XTheme, Block.XAnswer, Block.Y, Block.YLine, Block.XTheme, Block.XAnswer, Block.Y, Block.X };

    /// <summary>The theme over X: (bar, eighth, eighths, note).</summary>
    private static readonly (int, double, double, int)[] Theme =
    {
        (0, 0, 2, 69), (0, 2, 2, 72), (0, 4, 3, 76),
        (1, 0, 7, 74),
        (2, 0, 2, 76), (2, 2, 2, 78), (2, 4, 3, 81),
        (3, 0, 7, 79),
        (4, 0, 4, 81), (4, 4, 3, 84),
        (5, 0, 4, 83), (5, 4, 3, 81),
        (6, 0, 4, 79), (6, 4, 3, 78),
        (7, 0, 7, 76),
    };

    /// <summary>Its answer, from the top down to A.</summary>
    private static readonly (int, double, double, int)[] Answer =
    {
        (0, 0, 4, 84), (0, 4, 3, 83),
        (1, 0, 4, 79), (1, 4, 3, 78),
        (2, 0, 7, 81),
        (3, 0, 2, 76), (3, 2, 2, 79), (3, 4, 3, 81),
        (4, 0, 2, 84), (4, 2, 2, 81), (4, 4, 3, 76),
        (5, 0, 4, 74), (5, 4, 3, 76),
        (6, 0, 4, 71), (6, 4, 3, 74),
        (7, 0, 7, 69),
    };

    /// <summary>The violin over Y, ending on the leading note G♯.</summary>
    private static readonly (int, double, double, int)[] YLine =
    {
        (0, 0, 7, 81),
        (1, 0, 4, 83), (1, 4, 3, 86),
        (2, 0, 7, 79),
        (3, 0, 4, 84), (3, 4, 3, 83),
        (4, 0, 2, 81), (4, 2, 2, 79), (4, 4, 3, 76),
        (5, 0, 7, 74),
        (6, 0, 4, 76), (6, 4, 3, 81),
        (7, 0, 7, 80),
    };

    /// <summary>2 + 2 + 3: low, high | middle, top | low, high, top.</summary>
    private static readonly int[] Lilt = { 0, 2, 1, 3, 0, 2, 3 };
    /// <summary>The same, brighter, for Y (5, 6: hand tones an octave up).</summary>
    private static readonly int[] LiltHigh = { 1, 3, 2, 5, 1, 3, 6 };
    private static readonly float[] Groups = { 1f, 0.6f, 0.85f, 0.6f, 0.85f, 0.6f, 0.65f };
    /// <summary>The violin's spiccato figure over a chord's hand tones.</summary>
    private static readonly int[] Fiddle = { 3, 2, 3, 1, 3, 2, 1 };

    public static Stereo[] Render(string cache) => Ensemble.RenderLayers(level => Compose(cache, level));

    private static Ensemble Compose(string cache, int level)
    {
        var q = new Ensemble(cache, bpm: 240, bars: Form.Length * 8, beatsPerBar: 7, level);
        for (int block = 0; block < Form.Length; block++)
        {
            var kind = Form[block];
            var row = kind is Block.Y or Block.YLine ? Y : X;
            bool melody = kind is Block.XTheme or Block.XAnswer or Block.YLine;
            int first = block * 8;

            for (int i = 0; i < 8; i++)
            {
                int bar = first + i;
                var chord = row[i];
                int root = chord.PizzBass;

                // Leave the end of each phrase open for the next wind or string entrance.
                if (block is 0 or 9)
                {
                    q.PianoNote(bar, 0, 8, root + 12, 0.4f, -0.24f);
                    if (i % 4 != 3)
                        q.Echo(bar, i % 2 == 0 ? 1 : 2, chord.Hand[i % 3], 0.42f);
                    if (i % 2 == 0)
                        q.Harp(bar, 4, 4, chord.Hand[1], 0.45f);
                }
                else if (block is 2 or 4 or 7)
                {
                    q.Harp(bar, 0, 5, chord.Bass + 12, 0.63f);
                    q.Harp(bar, 1, 3, chord.Hand[0], 0.46f);
                    q.Harp(bar, 2, 3, chord.Hand[2], 0.55f);
                    q.Harp(bar, 4, 3, chord.Hand[1], 0.57f);
                    if (i % 4 != 3)
                        q.Harp(bar, i % 2 == 0 ? 5 : 6, 2, chord.Hand[3], 0.43f);
                }
                else
                    q.PianoBar(bar, chord, melody ? 0.34f : 0.435f, row == Y ? LiltHigh : Lilt, Groups, step: 1);
                if (block is > 0 and < 9)
                    q.Pluck(bar, 0, 3, root, 0.55f);

                if (level == 1)
                {
                    q.Drum(bar, 0, 0.4f);
                    q.Pluck(bar, 4, 2, root + 7 <= 47 ? root + 7 : root - 5, 0.43f);
                    if (i % 2 == 1)
                        q.PianoNote(bar, 2, 4, root, 0.33f, -0.3f);
                    if (!melody && i % 4 == 1)
                        q.ViolinTrem(bar, 1, 8, chord.Hand[0], 0.22f);
                }
                else if (level == 2)
                {
                    // Call and response across two bars, with a break at each cadence.
                    q.Drum(bar, 0, i == 7 ? 0.51f : 0.69f);
                    q.Drive(bar, 0, root, 0.67f);
                    if (i == 7)
                        continue;
                    bool answer = i % 2 == 1;
                    q.Drum(bar, answer ? 2 : 4, 0.55f);
                    q.Drive(bar, 4, root, 0.56f);
                    if (i is 2 or 6)
                    {
                        q.Drum(bar, 5.5, 0.42f);
                        q.Drive(bar, 6, root, 0.45f);
                    }
                    if (!melody && i is 0 or 4)
                        q.Horn(bar, 0, 5, root + 19, 0.47f);
                    if (answer)
                    {
                        q.PianoNote(bar, 0, 4, root, 0.36f, -0.3f);
                        foreach (int e in new[] { 1, 2, 4, 6 })
                            q.ViolinBounce(bar, e, chord.Hand[Fiddle[e]], e == 2 ? 0.42f : 0.31f);
                    }
                }
            }

            switch (kind)
            {
                case Block.X when block == 0:
                    q.FluteLine(first, 0.39f, new (int, double, double, int)[]
                    {
                        (1, 4, 2, 76), (1, 6, 1, 79), (2, 0, 4, 81), (2, 4, 2, 78),
                        (3, 0, 5, 76), (5, 2, 2, 74), (5, 4, 3, 71), (6, 0, 5, 67), (7, 0, 4, 69)
                    });
                    break;
                case Block.XTheme when block == 2: q.FluteLine(first, 0.5f, Theme); break;
                case Block.XAnswer when block == 7: q.FluteLine(first, 0.47f, Answer); break;
                case Block.XTheme: q.ViolinLine(first, 0.41f, Theme, swell: 0.1f); break;
                case Block.XAnswer: q.ViolinLine(first, 0.41f, Answer, swell: 0.1f); break;
                case Block.YLine: q.ViolinLine(first, 0.41f, YLine, swell: 0.1f); break;
            }
        }
        return q;
    }
}
