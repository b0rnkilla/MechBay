using System.IO.Pipes;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MechBay;

/// <summary> Freigabe vom Nexus-Browserfenster. Der zeitlich begrenzte Schlüssel bleibt ausschließlich im Speicher. </summary>
internal sealed class Nxm
{
    private const string PIPE = "MechBay.MW5.Download";

    public int ModId { get; private init; }
    public int FileId { get; private init; }
    public long Expires { get; private init; }
    public string Key { get; private init; } = "";

    /// <summary> Fremde Spiele, unvollständige und abgelaufene Tickets werden abgelehnt. </summary>
    public static Nxm? Parse(string input)
    {
        if (input.Length > 4096 || !Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "nxm" ||
            uri.Host != "mechwarrior5mercenaries" || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
            return null;

        var match = Regex.Match(uri.AbsolutePath, @"^/mods/(\d+)/files/(\d+)/?$");
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (!int.TryParse(match.Groups[1].Value, out int mod) || !int.TryParse(match.Groups[2].Value, out int file) ||
            !long.TryParse(query["expires"], out long expiry) || expiry <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
            query["key"] is not { Length: > 0 and < 1024 } key)
            return null;

        return new() { ModId = mod, FileId = file, Expires = expiry, Key = key };
    }

    /// <summary> Nur an eine laufende Instanz desselben Windows-Benutzerkontos weitergeben. </summary>
    public static async Task ForwardAsync(string link)
    {
        using var pipe = new NamedPipeClientStream(".", PIPE, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(1600);
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(link));
    }

    /// <summary> Pro Verbindung genau ein begrenztes, kurzlebiges Ticket verarbeiten. </summary>
    public static async Task ListenAsync(Action<Nxm> received, CancellationToken token)
    {
        byte[] buffer = new byte[4097];
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PIPE, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                int total = 0, count;
                while (total < buffer.Length && (count = await pipe.ReadAsync(buffer.AsMemory(total), timeout.Token)) > 0)
                    total += count;
                if (total < buffer.Length && Parse(Encoding.UTF8.GetString(buffer, 0, total)) is { } ticket)
                    received(ticket);
            }
            catch (OperationCanceledException) { }
            catch (IOException) { await Task.Delay(500); }
            catch (UnauthorizedAccessException) { return; }
            finally { Array.Clear(buffer); }
        }
    }
}
