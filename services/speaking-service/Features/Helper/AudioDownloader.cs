using System.Net;
using System.Net.Sockets;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Storage;

namespace speaking_service.Features.Helper;

public interface IAudioDownloader
{
    Task<(IFormFile File, MemoryStream Stream)> GetAudioStreamAsync(
        string storageKeyOrUrl, CancellationToken token, string fileName = "audio/webm");
}

/// <summary>
/// SSRF-safe audio loader: resolves internal StorageObjectKey from private MinIO/local storage,
/// and strictly blocks RFC1918/loopback/link-local IPs and HTTP redirects on URLs.
/// </summary>
public class AudioDownloader(HttpClient client, ISpeakingObjectStorage storage) : IAudioDownloader
{
    public async Task<(IFormFile File, MemoryStream Stream)> GetAudioStreamAsync(
        string storageKeyOrUrl, CancellationToken token, string fileName = "audio/webm")
    {
        if (string.IsNullOrWhiteSpace(storageKeyOrUrl))
            throw SpeakingPipelineException.InvalidAudio("Audio storage key is required.");

        if (!Uri.TryCreate(storageKeyOrUrl.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https"))
        {
            // Treat as internal StorageObjectKey (local or MinIO private bucket)
            var audio = new MemoryStream();
            try
            {
                await using var storedStream = await storage.OpenAsync(storageKeyOrUrl, token);
                await CopyBoundedAsync(storedStream, audio, token);
                audio.Position = 0;
                var file = new FormFile(audio, 0, audio.Length, "file", fileName)
                {
                    Headers = new HeaderDictionary(),
                    ContentType = GuessContentType(storageKeyOrUrl),
                };
                return (file, audio);
            }
            catch
            {
                await audio.DisposeAsync();
                throw;
            }
        }

        // Only explicit configured internal storage endpoint or vetted public HTTPS (never RFC1918/link-local/redirects)
        var allowInternal = storage.IsAllowedInternalEndpoint(uri);
        if (!allowInternal)
        {
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Rejected non-HTTPS external audio URL.");
            await EnsurePublicIpAsync(uri.Host, token);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if ((int)response.StatusCode is >= 300 and < 400)
            throw new InvalidOperationException("HTTP redirects are rejected for audio downloads.");

        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > AudioNormalizer.MaxBytes)
            throw SpeakingPipelineException.AudioTooLarge();

        await using var source = await response.Content.ReadAsStreamAsync(token);
        var ms = new MemoryStream();
        try
        {
            await CopyBoundedAsync(source, ms, token);
            ms.Position = 0;
            var file = new FormFile(ms, 0, ms.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = response.Content.Headers.ContentType?.ToString() ?? "audio/webm",
            };
            return (file, ms);
        }
        catch
        {
            await ms.DisposeAsync();
            throw;
        }
    }

    public static SocketsHttpHandler CreateSsrfSafeHandler(ISpeakingObjectStorage storage)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectCallback = async (context, ct) =>
            {
                var host = context.DnsEndPoint.Host;
                var port = context.DnsEndPoint.Port;

                if (storage.IsAllowedInternalHostPort(host, port))
                {
                    var internalSocket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await internalSocket.ConnectAsync(host, port, ct);
                        return new NetworkStream(internalSocket, ownsSocket: true);
                    }
                    catch
                    {
                        internalSocket.Dispose();
                        throw;
                    }
                }

                var pinnedAddresses = await ResolveAndValidatePublicIpsAsync(host, ct);
                Exception? lastError = null;
                foreach (var ip in pinnedAddresses)
                {
                    var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(ip, port), ct);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        socket.Dispose();
                        lastError = ex;
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }

                throw lastError ?? new InvalidOperationException($"Failed to connect to validated public host '{host}'.");
            }
        };
    }

    public static async Task<IPAddress[]> ResolveAndValidatePublicIpsAsync(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out var literalIp))
        {
            if (IsDisallowedIp(literalIp))
                throw new InvalidOperationException($"SSRF blocked disallowed IP address '{literalIp}'.");
            return [literalIp];
        }

        var addresses = await Dns.GetHostAddressesAsync(host, ct);
        if (addresses.Length == 0 || addresses.Any(IsDisallowedIp))
            throw new InvalidOperationException($"SSRF blocked host '{host}' resolving to private/internal IP.");
        return addresses;
    }

    public static Task EnsurePublicIpAsync(string host, CancellationToken ct) =>
        ResolveAndValidatePublicIpsAsync(host, ct);

    public static bool IsDisallowedIp(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || IPAddress.Any.Equals(ip) || IPAddress.IPv6Any.Equals(ip))
            return true;

        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 0) return true;                                  // 0.0.0.0/8
            if (b[0] == 10) return true;                                 // 10.0.0.0/8 (RFC1918)
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;   // 100.64.0.0/10 (CGNAT)
            if (b[0] == 127) return true;                                // 127.0.0.0/8 (Loopback)
            if (b[0] == 169 && b[1] == 254) return true;                 // 169.254.0.0/16 (Link-local / IMDS)
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;    // 172.16.0.0/12 (RFC1918)
            if (b[0] == 192 && b[1] == 0 && b[2] == 0) return true;      // 192.0.0.0/24 (IETF Protocol Assignments)
            if (b[0] == 192 && b[1] == 168) return true;                 // 192.168.0.0/16 (RFC1918)
            if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) return true;  // 198.18.0.0/15 (Benchmark)
            if (b[0] >= 224) return true;                                // Multicast / Reserved
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal)
                return true;
            var b = ip.GetAddressBytes();
            if ((b[0] & 0xfe) == 0xfc) return true;                      // fc00::/7 (Unique Local)
            // Block NAT64 well-known/local prefixes (64:ff9b::/96, 64:ff9b:1::/48)
            if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b) return true;
            // Block IPv4-compatible IPv6 (::/96) and SIIT IPv4-translated (::ffff:0:0/96)
            var firstTenZero = b[0] == 0 && b[1] == 0 && b[2] == 0 && b[3] == 0 && b[4] == 0
                && b[5] == 0 && b[6] == 0 && b[7] == 0 && b[8] == 0 && b[9] == 0;
            if (firstTenZero && b[10] == 0 && b[11] == 0) return true;
            if (b[0] == 0 && b[1] == 0 && b[2] == 0 && b[3] == 0 && b[4] == 0 && b[5] == 0
                && b[6] == 0 && b[7] == 0 && b[8] == 0xff && b[9] == 0xff && b[10] == 0 && b[11] == 0)
                return true;
            // Block 6to4 (2002::/16) when embedded IPv4 is disallowed
            if (b[0] == 0x20 && b[1] == 0x02)
            {
                var embedded = new IPAddress([b[2], b[3], b[4], b[5]]);
                if (IsDisallowedIp(embedded)) return true;
            }
        }
        return false;
    }

    private static async Task CopyBoundedAsync(Stream source, MemoryStream audio, CancellationToken token)
    {
        var buffer = new byte[65536];
        int read;
        while ((read = await source.ReadAsync(buffer, token)) > 0)
        {
            if (audio.Length + read > AudioNormalizer.MaxBytes)
                throw SpeakingPipelineException.AudioTooLarge();
            await audio.WriteAsync(buffer.AsMemory(0, read), token);
        }
    }

    private static string GuessContentType(string key) => Path.GetExtension(key).ToLowerInvariant() switch
    {
        ".wav" => "audio/wav",
        ".mp3" => "audio/mpeg",
        ".ogg" => "audio/ogg",
        ".m4a" => "audio/mp4",
        ".aac" => "audio/aac",
        _ => "audio/webm",
    };
}
