using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Warcrown.Sim.Net;
using FileAccess = System.IO.FileAccess;

namespace Warcrown.Net;

/// <summary>Persists the host's network match until the match ends.</summary>
public static class MatchSaveStore
{
    private static string FilePath => ProjectSettings.GlobalizePath("user://netmatch.save");

    public static SavedMatch? TryLoad()
    {
        if (!File.Exists(FilePath))
            return null;

        try
        {
            using var stream = File.OpenRead(FilePath);
            var save = MatchSave.Read(stream);

            return save is { Frames.Count: > 0 } && save.Version == GameVersion.Current ? save : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Cannot read the network match: {e.Message}");
            return null;
        }
    }

    public static FileStream? Create(StartMessage start, IEnumerable<SavedPlayer> players) =>
        OpenSave(FileMode.Create, stream => MatchSave.WriteHeader(stream, GameVersion.Current, start, players));

    public static FileStream? Resume(SavedMatch save) =>
        OpenSave(FileMode.Open, stream =>
        {
            if (!MatchSave.PrepareAppend(stream, save))
                throw new IOException("The save changed since the network menu opened.");
        });

    private static FileStream? OpenSave(FileMode mode, Action<FileStream> prepare)
    {
        FileStream? stream = null;

        try
        {
            stream = new FileStream(FilePath, mode, FileAccess.ReadWrite, FileShare.Read);
            prepare(stream);
            return stream;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stream?.Dispose();
            GD.PushWarning($"Cannot save the network match: {e.Message}");
            return null;
        }
    }

    public static void Delete()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Cannot remove the finished network match: {e.Message}");
        }
    }
}
