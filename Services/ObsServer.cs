using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace HymnProjector.Services;

/// <summary>A vetítés pillanatnyi állapota az OBS böngészőforrásának (JSON-ként megy ki).</summary>
public sealed record ObsState(
    string Kind,            // "verse", "image", "video" vagy "none"
    string Text,
    string Text2,
    string Font,
    double MaxFontFrac,     // a legnagyobb betűméret a vetítés magasságának törtrészében
    string Color,
    string Color2,
    double Scale2,
    string BgColor,
    double BgDim,
    bool HasBgImage,
    int BgVersion,
    double OffsetX,
    double OffsetY,
    double Offset2X,
    double Offset2Y,
    bool Blackout,
    int MorphMs);

/// <summary>
/// Helyi webszerver az OBS „Böngésző” forrásához. A szerver csak ezen a gépen érhető el (localhost).
///   /            a megjelenítő oldal (átlátszó háttér; a ?bg=1 paraméterrel a háttérszínnel és háttérképpel)
///   /events      Server-Sent Events: az állapot változásakor azonnal küldi az új állapotot
///   /state       az aktuális állapot JSON-ként
///   /background  a beállított háttérkép fájlja
/// </summary>
public sealed class ObsServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Func<string?> _backgroundPath;
    private readonly object _lock = new();
    private readonly List<Stream> _clients = new();

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Channel<string>? _channel;
    private volatile string _lastJson = "{}";

    public ObsServer(Func<string?> backgroundPath) => _backgroundPath = backgroundPath;

    public bool IsRunning => _listener?.IsListening == true;
    public int Port { get; private set; }

    /// <summary>Elindítja a szervert. Hibánál (pl. foglalt port) érthető magyar üzenetű kivételt dob.</summary>
    public void Start(int port)
    {
        Stop();

        // Előzetes portpróba: operációs rendszertől függetlenül, érthető üzenettel jelzi a foglalt portot.
        // (Közvetlenül egy korábbi leállítás után a port felszabadulása egy pillanatot késhet, ezért kétszer újrapróbáljuk.)
        for (int attempt = 0; !IsPortFree(port); attempt++)
        {
            if (attempt >= 2)
                throw new HymnFormatException($"A(z) {port}. port már foglalt. Válasszon másik portot.");
            Thread.Sleep(150);
        }

        HttpListener listener;
        try
        {
            try
            {
                listener = CreateListener(port, withIpPrefix: true);
            }
            catch (HttpListenerException ex) when (ex.ErrorCode == 5)
            {
                // Egyes rendszereken az IP-cím előtag jogosultságot kér: csak a localhost előtaggal próbáljuk újra.
                listener = CreateListener(port, withIpPrefix: false);
            }
        }
        catch (HttpListenerException ex) when (ex.ErrorCode is 183 or 32 or 98 or 48
                                               || ex.Message.Contains("conflicts with an existing registration", StringComparison.OrdinalIgnoreCase))
        {
            throw new HymnFormatException($"A(z) {port}. port már foglalt. Válasszon másik portot.");
        }
        catch (HttpListenerException ex) when (ex.ErrorCode == 5)
        {
            throw new HymnFormatException(
                $"Nincs jogosultság a(z) {port}. port megnyitásához. Futtassa egyszer rendszergazdaként: " +
                $"netsh http add urlacl url=http://localhost:{port}/ user=%USERNAME%");
        }
        catch (Exception ex)
        {
            throw new HymnFormatException("Az OBS kimenet nem indítható: " + ex.Message);
        }

        _listener = listener;
        Port = port;
        _cts = new CancellationTokenSource();
        _channel = Channel.CreateBounded<string>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,   // elég a legfrissebb állapot
            SingleReader = true
        });

        CancellationToken token = _cts.Token;
        ChannelReader<string> reader = _channel.Reader;
        _ = Task.Run(() => AcceptLoopAsync(listener, token));
        _ = Task.Run(() => BroadcastLoopAsync(reader, token));
        _ = Task.Run(() => PingLoopAsync(token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts = null;

        try { _listener?.Close(); } catch { }
        _listener = null;

        _channel?.Writer.TryComplete();
        _channel = null;

        lock (_lock)
        {
            foreach (Stream client in _clients)
            {
                try { client.Dispose(); } catch { }
            }
            _clients.Clear();
        }
    }

    /// <summary>Új állapot küldése az összes csatlakozott böngészőforrásnak.</summary>
    public void Publish(ObsState state)
    {
        string json = JsonSerializer.Serialize(state, JsonOptions);
        _lastJson = json;
        _channel?.Writer.TryWrite(json);
    }

    public void Dispose() => Stop();

    private static bool IsPortFree(int port)
    {
        try
        {
            var probe = new TcpListener(IPAddress.Loopback, port);
            probe.Start();
            probe.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static HttpListener CreateListener(int port, bool withIpPrefix)
    {
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        if (withIpPrefix) listener.Prefixes.Add($"http://127.0.0.1:{port}/");

        try
        {
            listener.Start();
        }
        catch
        {
            listener.Close();
            throw;
        }
        return listener;
    }

    // ---------- Kérések kiszolgálása ----------

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch
            {
                break;   // a figyelő leállt
            }
            _ = Task.Run(() => HandleAsync(context));
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        HttpListenerResponse response = context.Response;
        try
        {
            string path = context.Request.Url?.AbsolutePath ?? "/";
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["Access-Control-Allow-Origin"] = "*";

            switch (path)
            {
                case "/":
                case "/index.html":
                    await WriteAsync(response, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(ObsPage.Html));
                    break;

                case "/state":
                    await WriteAsync(response, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(_lastJson));
                    break;

                case "/background":
                    await ServeBackgroundAsync(response);
                    break;

                case "/events":
                    await StartEventStreamAsync(response);   // a kapcsolat nyitva marad
                    break;

                default:
                    response.StatusCode = 404;
                    response.Close();
                    break;
            }
        }
        catch
        {
            try { response.Abort(); } catch { }
        }
    }

    private static async Task WriteAsync(HttpListenerResponse response, string contentType, byte[] data)
    {
        response.ContentType = contentType;
        response.ContentLength64 = data.Length;
        await response.OutputStream.WriteAsync(data);
        response.Close();
    }

    private async Task ServeBackgroundAsync(HttpListenerResponse response)
    {
        string? path = _backgroundPath();   // csak a beállított háttérkép szolgálható ki
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            response.StatusCode = 404;
            response.Close();
            return;
        }

        string type = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".bmp" => "image/bmp",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };
        await WriteAsync(response, type, await File.ReadAllBytesAsync(path));
    }

    private async Task StartEventStreamAsync(HttpListenerResponse response)
    {
        response.ContentType = "text/event-stream";
        response.SendChunked = true;

        Stream stream = response.OutputStream;
        byte[] hello = Encoding.UTF8.GetBytes($"retry: 1000\n\ndata: {_lastJson}\n\n");
        await stream.WriteAsync(hello);
        await stream.FlushAsync();

        lock (_lock) _clients.Add(stream);
    }

    // ---------- Küldés a csatlakozott böngészőknek ----------

    private async Task BroadcastLoopAsync(ChannelReader<string> reader, CancellationToken token)
    {
        try
        {
            await foreach (string json in reader.ReadAllAsync(token))
                WriteToClients(Encoding.UTF8.GetBytes($"data: {json}\n\n"));
        }
        catch (OperationCanceledException) { }
        catch { /* a szerver leállt */ }
    }

    private async Task PingLoopAsync(CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
            while (await timer.WaitForNextTickAsync(token))
                WriteToClients(Encoding.UTF8.GetBytes(": ping\n\n"));   // a lezárt kapcsolatok kiszűrése
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private void WriteToClients(byte[] data)
    {
        lock (_lock)
        {
            for (int i = _clients.Count - 1; i >= 0; i--)
            {
                try
                {
                    _clients[i].Write(data, 0, data.Length);
                    _clients[i].Flush();
                }
                catch
                {
                    try { _clients[i].Dispose(); } catch { }
                    _clients.RemoveAt(i);
                }
            }
        }
    }
}
