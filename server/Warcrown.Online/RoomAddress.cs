using System.Security.Cryptography;
using System.Text;

namespace Warcrown.Online;

/// <summary>Public invitation. The fragment is parsed locally and never becomes part of the HTTP request.</summary>
public sealed record RoomAddress(Uri Server, string Code)
{
    public const int CodeLength = 10;
    public const int KeySize = 32;

    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public string DisplayCode => Code.Insert(CodeLength / 2, "-");
    public string Invitation => $"{Server.AbsoluteUri}#{DisplayCode}";

    public static RoomAddress FromKey(Uri server, byte[] key) => new(server, CodeFromKey(key));

    public static string CodeFromKey(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeySize)
            throw new ArgumentException("Expected a 32-byte room key.", nameof(key));

        byte[] hash = SHA256.HashData(key);
        return string.Create(CodeLength, hash, (code, bytes) =>
        {
            for (int i = 0; i < code.Length; i++)
                code[i] = Alphabet[bytes[i] & 31];
        });
    }

    public static string? NormalizeCode(string input)
    {
        Span<char> code = stackalloc char[CodeLength];
        int length = 0;

        foreach (char c in input)
        {
            if (c == '-' || char.IsWhiteSpace(c))
                continue;

            char letter = char.ToUpperInvariant(c);
            if (length == CodeLength || !char.IsAscii(c) || !Alphabet.Contains(letter))
                return null;

            code[length++] = letter;
        }

        return length == CodeLength ? new string(code) : null;
    }

    public static Uri? ParseServer(string input)
    {
        string address = input.Trim();
        if (address.Length is 0 or > 400 || address.Any(char.IsWhiteSpace) || address.IndexOfAny(['#', '?', '@', '\\']) >= 0)
            return null;

        if (!address.Contains("://"))
            address = "wss://" + address;

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Host.Length == 0 ||
            uri.Scheme is not ("ws" or "wss" or "http" or "https") || uri.Port == 0)
            return null;

        bool secure = uri.Scheme is "wss" or "https";
        if (!secure && !uri.IsLoopback)
            return null;

        return new UriBuilder(uri)
        {
            Scheme = secure ? "wss" : "ws",
            Path = uri.AbsolutePath == "/" ? "/ws" : uri.AbsolutePath
        }.Uri;
    }

    public static RoomAddress? Parse(string server, string input)
    {
        int split = input.IndexOf('#');
        var uri = ParseServer(split < 0 ? server : input[..split]);
        string? code = NormalizeCode(input[(split + 1)..]);

        return uri == null || code == null ? null : new RoomAddress(uri, code);
    }

    // A resumed host must never submit a saved room key to a different relay.
    public static string ForSave(Uri server, byte[] key) =>
        $"online-{ServerId(server)}-{Convert.ToHexString(key)}";

    public static byte[]? SavedKey(Uri server, string token)
    {
        string prefix = $"online-{ServerId(server)}-";
        if (token.Length != prefix.Length + KeySize * 2 || !token.StartsWith(prefix, StringComparison.Ordinal))
            return null;

        try
        {
            return Convert.FromHexString(token[prefix.Length..]);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string ServerId(Uri server) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(server.AbsoluteUri)));
}
