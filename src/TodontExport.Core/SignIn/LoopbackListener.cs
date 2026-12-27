using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TodontExport.Core.SignIn;

/// <summary>
/// Receives Microsoft's redirect on http://localhost:PORT/ after browser sign-in.
/// A tiny HTTP reader on raw sockets: no admin rights or URL reservations needed on Windows,
/// listens on both IPv4 and IPv6 loopback (browsers may resolve "localhost" to either),
/// and only ever accepts connections from this computer.
/// </summary>
internal sealed class LoopbackListener : IDisposable
{
    private static readonly TimeSpan RequestReadTimeout = TimeSpan.FromSeconds(10);
    private readonly List<TcpListener> listeners;

    private LoopbackListener(List<TcpListener> listeners, int port)
    {
        this.listeners = listeners;
        Port = port;
    }

    public int Port { get; }

    public string RedirectUri => $"http://localhost:{Port}/";

    /// <summary>Starts listening on a free port. Throws <see cref="SocketException"/> if that fails.</summary>
    public static LoopbackListener Start()
    {
        var v4 = new TcpListener(IPAddress.Loopback, 0);
        v4.Start();
        int port = ((IPEndPoint)v4.LocalEndpoint).Port;
        var all = new List<TcpListener> { v4 };
        if (Socket.OSSupportsIPv6)
        {
            try
            {
                var v6 = new TcpListener(IPAddress.IPv6Loopback, port);
                v6.Start();
                all.Add(v6);
            }
            catch (SocketException)
            {
                // IPv6 loopback not available or that port is taken there; IPv4 is enough.
            }
        }
        return new LoopbackListener(all, port);
    }

    /// <summary>
    /// Waits for a request to "/" carrying "code" or "error" in its query, answers it with the
    /// success page when <paramref name="isSuccess"/> says so (else the failure page), and returns
    /// its query values. Other requests (e.g. favicon) get a 404 and are ignored.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> WaitForReplyAsync(
        Func<IReadOnlyDictionary<string, string>, bool> isSuccess, CancellationToken cancellationToken)
    {
        var reply = new TaskCompletionSource<IReadOnlyDictionary<string, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var registration = cancellationToken.Register(() => reply.TrySetCanceled(cancellationToken));
        Task[] loops = listeners.Select(l => AcceptLoopAsync(l, isSuccess, reply, stop.Token)).ToArray();
        try
        {
            return await reply.Task.ConfigureAwait(false);
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(loops).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        foreach (var l in listeners)
        {
            l.Stop();
        }
    }

    private static async Task AcceptLoopAsync(
        TcpListener listener,
        Func<IReadOnlyDictionary<string, string>, bool> isSuccess,
        TaskCompletionSource<IReadOnlyDictionary<string, string>> reply,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && !reply.Task.IsCompleted)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
            using (client)
            {
                var query = await HandleAsync(client, isSuccess, cancellationToken).ConfigureAwait(false);
                if (query is not null)
                {
                    reply.TrySetResult(query);
                }
            }
        }
    }

    private static async Task<IReadOnlyDictionary<string, string>?> HandleAsync(
        TcpClient client, Func<IReadOnlyDictionary<string, string>, bool> isSuccess, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestReadTimeout);
            NetworkStream stream = client.GetStream();
            string? target = await ReadRequestTargetAsync(stream, timeout.Token).ConfigureAwait(false);
            if (target is null)
            {
                await RespondAsync(stream, "400 Bad Request", "", timeout.Token).ConfigureAwait(false);
                return null;
            }
            int q = target.IndexOf('?');
            string path = q < 0 ? target : target[..q];
            var query = ParseQuery(q < 0 ? "" : target[(q + 1)..]);
            if (path != "/" || !(query.ContainsKey("code") || query.ContainsKey("error")))
            {
                await RespondAsync(stream, "404 Not Found", "", timeout.Token).ConfigureAwait(false);
                return null;
            }
            bool ok = isSuccess(query);
            await RespondAsync(stream, "200 OK", ok ? SignInPages.Success : SignInPages.Failure, timeout.Token).ConfigureAwait(false);
            return query;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException)
        {
            return null;
        }
    }

    /// <summary>Reads the request head (max 8 KB) and returns the target of a GET, or null.</summary>
    private static async Task<string?> ReadRequestTargetAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        int length = 0;
        while (length < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }
            length += n;
            if (buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8) >= 0)
            {
                break;
            }
        }
        string head = Encoding.ASCII.GetString(buffer, 0, length);
        int end = head.IndexOf("\r\n", StringComparison.Ordinal);
        string[] parts = (end < 0 ? head : head[..end]).Split(' ');
        return parts.Length >= 3 && parts[0] == "GET" && parts[1].StartsWith('/') ? parts[1] : null;
    }

    private static async Task RespondAsync(NetworkStream stream, string status, string html, CancellationToken cancellationToken)
    {
        byte[] body = Encoding.UTF8.GetBytes(html);
        string head = $"HTTP/1.1 {status}\r\n"
            + "Content-Type: text/html; charset=utf-8\r\n"
            + $"Content-Length: {body.Length}\r\n"
            + "Cache-Control: no-store\r\n"
            + "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static Dictionary<string, string> ParseQuery(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] kv = pair.Split('=', 2);
            values[Unescape(kv[0])] = kv.Length > 1 ? Unescape(kv[1]) : "";
        }
        return values;
    }

    private static string Unescape(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
}
