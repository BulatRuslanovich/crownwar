using System.Collections.Generic;
using System.IO;
using Warcrown.Sim.Net;

namespace Warcrown.Net;

/// <summary>The host's save of the match, frame by frame, so a crashed game can be brought back.</summary>
public sealed partial class NetMatchDriver
{
    private FileStream? _save;
    private readonly List<FrameMessage> _unsaved = new();
    private double _sinceSave;
    private const double SaveIntervalSeconds = 1.0;

    /// <summary>Writes the frames made since the last save (about once a second).</summary>
    private void SaveNow()
    {
        if (_save == null || _unsaved.Count == 0)
            return;

        try
        {
            MatchSave.AppendFrames(_save, _unsaved);
            _save.Flush(flushToDisk: true);
        }
        catch (IOException e)
        {
            // Later ticks cannot be replayed across a gap in the stream.
            _save?.Dispose();
            _save = null;
            Godot.GD.PushWarning($"Saving the network match failed: {e.Message}");
        }

        _unsaved.Clear();
    }

    /// <summary>The match is over: its save is of no use any more.</summary>
    public void DiscardSave()
    {
        _unsaved.Clear();

        if (!IsHost && _session.Room is { } room)
            RejoinStore.Forget(room);

        if (_save == null)
            return;

        _save.Dispose();
        _save = null;
        MatchSaveStore.Delete();
    }

    /// <summary>Writes what is left and closes the save file (see <see cref="Dispose"/>).</summary>
    private void CloseSave()
    {
        SaveNow();
        _save?.Dispose();
        _save = null;
    }
}
