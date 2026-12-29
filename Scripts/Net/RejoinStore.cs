using Godot;
using Warcrown.Online;

namespace Warcrown.Net;

/// <summary>Keep LAN and Internet credentials separate. Never send a key to another server or room.</summary>
public static class RejoinStore
{
    private const string FilePath = "user://rejoin.cfg";

    public static void Save(string token, RoomAddress? room)
    {
        var config = new ConfigFile();
        config.Load(FilePath);

        if (room == null)
            config.SetValue("rejoin", "token", token);
        else
        {
            config.SetValue("online", "invitation", room.Invitation);
            config.SetValue("online", "token", token);
        }

        config.Save(FilePath);
    }

    public static string Load(RoomAddress? room)
    {
        var config = new ConfigFile();
        if (config.Load(FilePath) != Error.Ok)
            return "";

        if (room == null)
            return (string)config.GetValue("rejoin", "token", "");

        return (string)config.GetValue("online", "invitation", "") == room.Invitation
            ? (string)config.GetValue("online", "token", "")
            : "";
    }

    public static void Forget(RoomAddress room)
    {
        var config = new ConfigFile();
        if (config.Load(FilePath) == Error.Ok && (string)config.GetValue("online", "invitation", "") == room.Invitation)
        {
            config.EraseSection("online");
            config.Save(FilePath);
        }
    }

    public static RoomAddress? LastRoom()
    {
        var config = new ConfigFile();
        return config.Load(FilePath) == Error.Ok
            ? RoomAddress.Parse("", (string)config.GetValue("online", "invitation", ""))
            : null;
    }
}
