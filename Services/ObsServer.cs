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
    int MorphMs,
    string MediaUrl,        // kép/videó esetén a /media címe (verzióval), különben üres
    bool VideoPlaying,      // a kezelő szándéka: lejátszás vagy szünet
    int VideoRestart,       // az „Elölről” nyomásainak száma
    double Volume,          // 0–1
    bool Muted);

/// <summary>
/// Helyi webszerver az OBS „Böngésző” forrásához. A szerver csak ezen a gépen érhető el (localhost).
///   /            a megjelenítő oldal (átlátszó háttér; a ?bg=1 paraméterrel a háttérszínnel és háttérképpel)
///   /events      Server-Sent Events: az állapot változásakor azonnal küldi az új állapotot
///   /state       az aktuális állapot JSON-ként
///   /background  a beállított háttérkép fájlja
///   /media       az éppen vetített kép vagy videó (videóhoz tartományos letöltéssel)
/// </summary>
public sealed class ObsServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Func<string?> _backgroundPath;
    private readonly Func<string?> _mediaPath;
    private readonly Func<string, byte[]?>? _imageConverter;
    private readonly object _lock = new();
    private readonly List<Stream> _clients = new();

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Channel<string>? _channel;
    private volatile string _lastJson = "{}";

    /// <param name="backgroundPath">A háttérkép útvonala (vagy null).</param>
    /// <param name="mediaPath">Az éppen vetített kép/videó útvonala (vagy null).</param>
    /// <param name="imageConverter">Opcionális: a böngészők által nem támogatott képformátum (pl. TIFF) PNG-vé alakítása.</param>
    public ObsServer(Func<string?> backgroundPath, Func<string?> mediaPath, Func<string, byte[]?>? imageConverter = null)
    {
        _backgroundPath = backgroundPath;
        _mediaPath = mediaPath;
        _imageConverter = imageConverter;
    }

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

                case "/media":
                    response.Headers["Cache-Control"] = "no-cache";
                    await ServeMediaAsync(context);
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

    private static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".webp" => "image/webp",
        ".mp4" or ".m4v" => "video/mp4",
        ".webm" => "video/webm",
        ".mov" => "video/quicktime",
        ".wmv" => "video/x-ms-wmv",
        ".avi" => "video/x-msvideo",
        _ => "application/octet-stream"
    };

    private enum RangeKind { None, Valid, Unsatisfiable }

    /// <summary>A Range fejléc értelmezése (csak az első tartományt kezeljük).</summary>
    private static RangeKind ParseRange(string? header, long length, out long start, out long end)
    {
        start = 0;
        end = length - 1;
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            return RangeKind.None;

        string spec = header[6..].Split(',')[0].Trim();
        int dash = spec.IndexOf('-');
        if (dash < 0) return RangeKind.None;

        string first = spec[..dash].Trim(), last = spec[(dash + 1)..].Trim();
        if (first.Length == 0)
        {
            // „-N”: az utolsó N bájt
            if (!long.TryParse(last, out long suffix) || suffix <= 0) return RangeKind.Unsatisfiable;
            start = Math.Max(0, length - suffix);
            return length > 0 ? RangeKind.Valid : RangeKind.Unsatisfiable;
        }

        if (!long.TryParse(first, out start) || start < 0) return RangeKind.Unsatisfiable;
        end = last.Length == 0 || !long.TryParse(last, out long parsedEnd) ? length - 1 : Math.Min(parsedEnd, length - 1);
        return start >= length || start > end ? RangeKind.Unsatisfiable : RangeKind.Valid;
    }

    /// <summary>
    /// Az éppen vetített kép vagy videó. A videó tartományos (Range) letöltést is támogat, mert enélkül a böngésző
    /// nem tud tekerni, és az elején lévő információt nem tartalmazó (pl. a fájl végén indexelt) MP4 nem indul el.
    /// </summary>
    private async Task ServeMediaAsync(HttpListenerContext context)
    {
        HttpListenerResponse response = context.Response;
        string? path = _mediaPath();   // csak az aktuális tartalom szolgálható ki
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            response.StatusCode = 404;
            response.Close();
            return;
        }

        string type = ContentTypeFor(path);

        // A böngészők által nem támogatott képformátumok (pl. TIFF) átalakítása.
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".tif" or ".tiff")
        {
            byte[]? png = _imageConverter?.Invoke(path);
            if (png == null)
            {
                response.StatusCode = 415;
                response.Close();
                return;
            }
            await WriteAsync(response, "image/png", png);
            return;
        }

        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long length = file.Length;

        response.ContentType = type;
        response.AddHeader("Accept-Ranges", "bytes");

        long start = 0, end = length - 1;
        RangeKind range = ParseRange(context.Request.Headers["Range"], length, out start, out end);

        if (range == RangeKind.Unsatisfiable)
        {
            response.StatusCode = 416;
            response.AddHeader("Content-Range", $"bytes */{length}");
            response.Close();
            return;
        }
        if (range == RangeKind.Valid)
        {
            response.StatusCode = 206;
            response.AddHeader("Content-Range", $"bytes {start}-{end}/{length}");
        }

        long count = length == 0 ? 0 : end - start + 1;
        response.ContentLength64 = count;

        if (count > 0)
        {
            file.Seek(start, SeekOrigin.Begin);
            byte[] buffer = new byte[64 * 1024];
            long remaining = count;
            while (remaining > 0)
            {
                int read = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)));
                if (read <= 0) break;
                await response.OutputStream.WriteAsync(buffer.AsMemory(0, read));
                remaining -= read;
            }
        }
        response.Close();   // ha a böngésző közben megszakítja a letöltést, a HandleAsync elkapja a kivételt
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
