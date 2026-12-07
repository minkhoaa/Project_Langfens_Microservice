using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace speaking_service.Features.Storage;

public sealed record StoredObjectInfo(
    string StorageObjectKey,
    string ContentType,
    long Bytes,
    DateTimeOffset ExpiresAtUtc,
    string Provider);

public interface ISpeakingObjectStorage
{
    bool IsS3Configured { get; }
    string BucketName => "langfens-audio";
    string EndpointBasePath => "";
    bool IsAllowedInternalEndpoint(Uri uri);
    bool IsAllowedInternalHostPort(string host, int port) => false;
    Task<StoredObjectInfo> UploadAsync(IFormFile file, Guid userId, CancellationToken ct);
    Task<StoredObjectInfo> SaveStreamAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream> OpenAsync(string storageObjectKey, CancellationToken ct);
    Task DeleteAsync(string storageObjectKey, CancellationToken ct);
    Task<int> DeleteByPrefixAsync(string prefix, CancellationToken ct) => Task.FromResult(0);
    Task PruneExpiredAsync(DateTimeOffset now, CancellationToken ct);
}

/// <summary>
/// Private audio object storage backed by MinIO/S3 (SigV4, 24h TTL) or private local disk fallback (0700).
/// Never exposes public unauthenticated URLs.
/// </summary>
public sealed partial class SpeakingObjectStorage : ISpeakingObjectStorage
{
    private const int MaxBytes = 25 * 1024 * 1024;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);
    private readonly HttpClient _http;
    private readonly ILogger<SpeakingObjectStorage> _logger;
    private readonly string _localRoot;
    private readonly Uri? _s3Endpoint;
    private readonly string _bucket;
    private readonly string _accessKey;
    private readonly string _secretKey;
    private readonly string _region;
    private readonly bool _enableSseAes256;

    public SpeakingObjectStorage(
        HttpClient http,
        IConfiguration config,
        IWebHostEnvironment env,
        ILogger<SpeakingObjectStorage> logger)
    {
        _http = http;
        _logger = logger;

        var endpointRaw = FirstNonEmpty(
            config["Minio:Endpoint"],
            config["Storage:S3Endpoint"],
            config["MINIO_ENDPOINT"],
            Environment.GetEnvironmentVariable("Minio__Endpoint"),
            Environment.GetEnvironmentVariable("MINIO__ENDPOINT"),
            Environment.GetEnvironmentVariable("STORAGE__S3_ENDPOINT"));

        if (Uri.TryCreate(endpointRaw, UriKind.Absolute, out var parsed) &&
            parsed.Scheme is "http" or "https")
        {
            _s3Endpoint = parsed;
        }

        _bucket = FirstNonEmpty(
            config["Minio:Bucket"],
            config["Storage:S3Bucket"],
            config["MINIO_BUCKET"],
            Environment.GetEnvironmentVariable("Minio__Bucket"),
            Environment.GetEnvironmentVariable("STORAGE__S3_BUCKET"))
            ?? "langfens-audio";
        _accessKey = FirstNonEmpty(
            config["Minio:AccessKey"],
            config["Storage:S3AccessKey"],
            config["MINIO_ACCESS_KEY"],
            Environment.GetEnvironmentVariable("Minio__AccessKey"),
            Environment.GetEnvironmentVariable("STORAGE__S3_ACCESS_KEY"),
            Environment.GetEnvironmentVariable("MINIO_ROOT_USER"))
            ?? "";
        _secretKey = FirstNonEmpty(
            config["Minio:SecretKey"],
            config["Storage:S3SecretKey"],
            config["MINIO_SECRET_KEY"],
            Environment.GetEnvironmentVariable("Minio__SecretKey"),
            Environment.GetEnvironmentVariable("STORAGE__S3_SECRET_KEY"),
            Environment.GetEnvironmentVariable("MINIO_ROOT_PASSWORD"))
            ?? "";
        _region = FirstNonEmpty(
            config["Minio:Region"],
            config["Storage:S3Region"],
            Environment.GetEnvironmentVariable("STORAGE__S3_REGION"))
            ?? "us-east-1";

        var sseSetting = FirstNonEmpty(
            config["Minio:EnableServerSideEncryption"],
            config["Storage:S3EnableSse"],
            Environment.GetEnvironmentVariable("Minio__EnableServerSideEncryption"),
            Environment.GetEnvironmentVariable("STORAGE__S3_ENABLE_SSE"));
        _enableSseAes256 = !string.Equals(sseSetting, "false", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(sseSetting, "0", StringComparison.OrdinalIgnoreCase);

        _localRoot = Path.GetFullPath(
            config["Storage:LocalRoot"]
            ?? config["Pronunciation:StoragePath"]
            ?? Path.Combine(env.ContentRootPath, ".speaking-object-store"));
        Directory.CreateDirectory(_localRoot);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_localRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public bool IsS3Configured =>
        _s3Endpoint is not null && !string.IsNullOrWhiteSpace(_accessKey) && !string.IsNullOrWhiteSpace(_secretKey);

    public bool IsAllowedInternalEndpoint(Uri uri)
    {
        if (_s3Endpoint is null) return false;
        return string.Equals(uri.Host, _s3Endpoint.Host, StringComparison.OrdinalIgnoreCase)
            && uri.Port == _s3Endpoint.Port
            && string.Equals(uri.Scheme, _s3Endpoint.Scheme, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsAllowedInternalHostPort(string host, int port)
    {
        if (_s3Endpoint is null || string.IsNullOrWhiteSpace(host)) return false;
        return string.Equals(host, _s3Endpoint.Host, StringComparison.OrdinalIgnoreCase)
            && port == _s3Endpoint.Port;
    }

    public string BucketName => _bucket;
    public string EndpointBasePath => _s3Endpoint?.AbsolutePath.TrimEnd('/') ?? "";
    public bool IsServerSideEncryptionEnabled => _enableSseAes256;

    private static string? FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    public async Task<StoredObjectInfo> UploadAsync(IFormFile file, Guid userId, CancellationToken ct)
    {
        if (file is null || file.Length <= 0 || file.Length > MaxBytes)
            throw new InvalidDataException("Audio file must be non-empty and at most 25 MiB.");

        var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? ".webm";
        if (string.IsNullOrWhiteSpace(ext) || !ValidExtRegex().IsMatch(ext))
            ext = ".webm";

        var ownerPrefix = userId == Guid.Empty ? "anon" : userId.ToString("N");
        var key = $"speaking/{ownerPrefix}/{DateTime.UtcNow:yyyyMMdd}/{Guid.NewGuid():N}{ext}";
        var contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "audio/webm" : file.ContentType;

        await using var stream = file.OpenReadStream();
        return await SaveStreamAsync(key, stream, contentType, ct);
    }

    public async Task<StoredObjectInfo> SaveStreamAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        var safeKey = ValidateAndNormalizeKey(key);
        var expiresAt = DateTimeOffset.UtcNow.Add(Retention);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length <= 0 || buffer.Length > MaxBytes)
            throw new InvalidDataException("Audio payload must be non-empty and at most 25 MiB.");
        var bytes = buffer.ToArray();

        if (IsS3Configured)
        {
            await PutS3ObjectAsync(safeKey, bytes, contentType, expiresAt, ct);
            return new StoredObjectInfo(safeKey, contentType, bytes.Length, expiresAt, "minio_s3_private");
        }

        var localPath = ResolveLocalPath(safeKey);
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
        await File.WriteAllBytesAsync(localPath, bytes, ct);
        return new StoredObjectInfo(safeKey, contentType, bytes.Length, expiresAt, "local_private");
    }

    public async Task<Stream> OpenAsync(string storageObjectKey, CancellationToken ct)
    {
        var safeKey = ValidateAndNormalizeKey(storageObjectKey);
        if (IsS3Configured)
        {
            using var req = BuildSignedS3Request(HttpMethod.Get, safeKey, Array.Empty<byte>(), null);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
                throw new FileNotFoundException($"Object '{safeKey}' could not be retrieved from private storage.");
            if (resp.Content.Headers.ContentLength > MaxBytes)
                throw new InvalidDataException("Audio exceeds 25 MiB.");

            var ms = new MemoryStream();
            await using var body = await resp.Content.ReadAsStreamAsync(ct);
            await CopyBoundedAsync(body, ms, MaxBytes, ct);
            ms.Position = 0;
            return ms;
        }

        var localPath = ResolveLocalPath(safeKey);
        if (!File.Exists(localPath))
            throw new FileNotFoundException("Stored audio object not found.", localPath);
        return File.OpenRead(localPath);
    }

    public async Task DeleteAsync(string storageObjectKey, CancellationToken ct)
    {
        var safeKey = ValidateAndNormalizeKey(storageObjectKey);
        if (IsS3Configured)
        {
            using var req = BuildSignedS3Request(HttpMethod.Delete, safeKey, Array.Empty<byte>(), null);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode && resp.StatusCode != System.Net.HttpStatusCode.NotFound)
            {
                _logger.LogWarning("S3 delete for {Key} returned HTTP {Status}", safeKey, (int)resp.StatusCode);
                throw new HttpRequestException($"Private S3/MinIO delete for '{safeKey}' failed with HTTP {(int)resp.StatusCode}.", null, resp.StatusCode);
            }
            return;
        }

        var localPath = ResolveLocalPath(safeKey);
        if (File.Exists(localPath))
            File.Delete(localPath);
    }

    public async Task<int> DeleteByPrefixAsync(string prefix, CancellationToken ct)
    {
        var safePrefix = ValidateAndNormalizeKey(prefix);
        if (!safePrefix.EndsWith('/'))
            safePrefix += "/";

        var deleted = 0;
        if (IsS3Configured)
        {
            string? continuationToken = null;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var query = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["list-type"] = "2",
                    ["prefix"] = safePrefix,
                };
                if (!string.IsNullOrEmpty(continuationToken))
                    query["continuation-token"] = continuationToken;

                using var req = BuildSignedS3Request(HttpMethod.Get, null, Array.Empty<byte>(), null, queryParams: query);
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                    throw new HttpRequestException($"Private S3/MinIO list-prefix failed with HTTP {(int)resp.StatusCode}.", null, resp.StatusCode);

                var xml = await resp.Content.ReadAsStringAsync(ct);
                var doc = XDocument.Parse(xml);
                var keys = doc.Descendants()
                    .Where(e => e.Name.LocalName == "Key")
                    .Select(e => e.Value)
                    .Where(k => !string.IsNullOrWhiteSpace(k) && k.StartsWith(safePrefix, StringComparison.Ordinal))
                    .ToList();

                foreach (var key in keys)
                {
                    await DeleteAsync(key, ct);
                    deleted++;
                }

                var isTruncated = string.Equals(
                    doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "IsTruncated")?.Value,
                    "true",
                    StringComparison.OrdinalIgnoreCase);
                continuationToken = doc.Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "NextContinuationToken")?.Value;
                if (!isTruncated || string.IsNullOrEmpty(continuationToken))
                    break;
            }
            return deleted;
        }

        var localDir = ResolveLocalPath(safePrefix.TrimEnd('/'));
        if (!Directory.Exists(localDir))
            return 0;

        foreach (var file in Directory.EnumerateFiles(localDir, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            File.Delete(file);
            deleted++;
        }
        try { Directory.Delete(localDir, recursive: true); }
        catch (IOException) { }
        return deleted;
    }

    public Task PruneExpiredAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (!Directory.Exists(_localRoot))
            return Task.CompletedTask;

        var cutoff = now.UtcDateTime - Retention;
        foreach (var file in Directory.EnumerateFiles(_localRoot, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            if (File.GetLastWriteTimeUtc(file) <= cutoff)
                File.Delete(file);
        }
        return Task.CompletedTask;
    }

    public static string ValidateAndNormalizeKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidDataException("StorageObjectKey is required.");

        var normalized = key.Trim().Replace('\\', '/').TrimStart('/');
        if (normalized.StartsWith("s3://", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[5..];
        else if (normalized.StartsWith("storage://", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[10..];

        if (normalized.Length > 512 || normalized.Contains("..", StringComparison.Ordinal) || !SafeKeyRegex().IsMatch(normalized))
            throw new InvalidDataException("Invalid StorageObjectKey format.");

        return normalized;
    }

    private string ResolveLocalPath(string safeKey)
    {
        var combined = Path.GetFullPath(Path.Combine(_localRoot, safeKey));
        if (!combined.StartsWith(_localRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("StorageObjectKey escapes root.");
        return combined;
    }

    private async Task PutS3ObjectAsync(string safeKey, byte[] payload, string contentType, DateTimeOffset expiresAt, CancellationToken ct)
    {
        using var req = BuildSignedS3Request(HttpMethod.Put, safeKey, payload, contentType, expiresAt);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Private S3/MinIO upload failed with HTTP {(int)resp.StatusCode}.", null, resp.StatusCode);
    }

    private HttpRequestMessage BuildSignedS3Request(
        HttpMethod method,
        string? safeKey,
        byte[] payload,
        string? contentType,
        DateTimeOffset? expiresAt = null,
        IDictionary<string, string>? queryParams = null)
    {
        var baseUri = _s3Endpoint!;
        var basePath = baseUri.AbsolutePath.TrimEnd('/');
        var objectPath = string.IsNullOrEmpty(safeKey)
            ? $"{basePath}/{_bucket}"
            : $"{basePath}/{_bucket}/{safeKey}";

        var canonicalQuery = "";
        if (queryParams is { Count: > 0 })
        {
            canonicalQuery = string.Join('&', queryParams
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        }

        var uriBuilder = new UriBuilder(baseUri) { Path = objectPath, Query = canonicalQuery };
        var targetUri = uriBuilder.Uri;

        var now = DateTimeOffset.UtcNow;
        var amzDate = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        var dateStamp = now.UtcDateTime.ToString("yyyyMMdd");
        var payloadHash = Convert.ToHexStringLower(SHA256.HashData(payload));

        var req = new HttpRequestMessage(method, targetUri);
        if (payload.Length > 0 || method == HttpMethod.Put)
        {
            req.Content = new ByteArrayContent(payload);
            if (!string.IsNullOrWhiteSpace(contentType))
                req.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        }

        var hostHeader = targetUri.IsDefaultPort ? targetUri.Host : $"{targetUri.Host}:{targetUri.Port}";
        var headersToSign = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = hostHeader,
            ["x-amz-content-sha256"] = payloadHash,
            ["x-amz-date"] = amzDate,
        };
        if (expiresAt.HasValue)
            headersToSign["x-amz-meta-expires-at"] = expiresAt.Value.UtcDateTime.ToString("O");
        if (method == HttpMethod.Put && _enableSseAes256)
            headersToSign["x-amz-server-side-encryption"] = "AES256";

        foreach (var kv in headersToSign)
        {
            if (kv.Key != "host")
                req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        }

        var canonicalHeaders = string.Concat(headersToSign.Select(kv => $"{kv.Key}:{kv.Value.Trim()}\n"));
        var signedHeaders = string.Join(';', headersToSign.Keys);
        var canonicalRequest = string.Join('\n',
            method.Method,
            EncodeS3Path(objectPath),
            canonicalQuery,
            canonicalHeaders,
            signedHeaders,
            payloadHash);

        var scope = $"{dateStamp}/{_region}/s3/aws4_request";
        var stringToSign = string.Join('\n',
            "AWS4-HMAC-SHA256",
            amzDate,
            scope,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest))));

        var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + _secretKey), dateStamp);
        var kRegion = HmacSha256(kDate, _region);
        var kService = HmacSha256(kRegion, "s3");
        var kSigning = HmacSha256(kService, "aws4_request");
        var signature = Convert.ToHexStringLower(HmacSha256(kSigning, stringToSign));

        req.Headers.TryAddWithoutValidation(
            "Authorization",
            $"AWS4-HMAC-SHA256 Credential={_accessKey}/{scope}, SignedHeaders={signedHeaders}, Signature={signature}");
        return req;
    }

    private static byte[] HmacSha256(byte[] key, string data) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

    private static string EncodeS3Path(string path) =>
        string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private static async Task CopyBoundedAsync(Stream src, Stream dst, int limit, CancellationToken ct)
    {
        var buf = new byte[65536];
        int read, total = 0;
        while ((read = await src.ReadAsync(buf, ct)) > 0)
        {
            total += read;
            if (total > limit)
                throw new InvalidDataException("Audio exceeds 25 MiB.");
            await dst.WriteAsync(buf.AsMemory(0, read), ct);
        }
    }

    [GeneratedRegex(@"^[a-z0-9/_\.\-]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SafeKeyRegex();

    [GeneratedRegex(@"^\.[a-z0-9]{1,8}$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidExtRegex();
}
