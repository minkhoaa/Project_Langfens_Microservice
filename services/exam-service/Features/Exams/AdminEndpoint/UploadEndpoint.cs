using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Shared.ExamDto.Contracts;
using Shared.Security.Roles;
using Shared.Security.Scopes;

namespace exam_service.Features.Exams.AdminEndpoint;

/// <summary>
/// Admin media upload endpoints: images under <c>wwwroot/uploads/images/yyyy/mm</c>
/// and permanent listening audio under <c>EXAM_MEDIA_ROOT</c> (or
/// <c>AppContext.BaseDirectory/media/audio</c>), streamed anonymously at
/// <c>/api/exams/media/audio/{fileName}</c>.
/// </summary>
public static partial class AdminUploadEndpoint
{
    public const int MaxBytes = 5 * 1024 * 1024; // 5 MB
    public const long MaxAudioBytes = 30L * 1024 * 1024; // 30 MiB

    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif", ".webp" };

    private static readonly Dictionary<string, string> AudioMimeTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".mp3"] = "audio/mpeg",
            [".wav"] = "audio/wav",
            [".webm"] = "audio/webm",
            [".ogg"] = "audio/ogg",
            [".m4a"] = "audio/mp4"
        };

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeMediaFileNameRegex();

    public static void MapAdminUploadEndpoint(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/upload");

        group.MapPost("/image", UploadImageHandler)
            .RequireAuthorization(Roles.Admin)
            .DisableAntiforgery()
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType);

        group.MapPost("/audio", UploadAudioHandler)
            .RequireAuthorization(ExamScope.ExamManage)
            .DisableAntiforgery()
            .WithMetadata(
                new RequestSizeLimitAttribute(MaxAudioBytes + 64 * 1024),
                new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxAudioBytes + 64 * 1024 })
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status415UnsupportedMediaType);

        app.MapGet("/api/exams/media/audio/{fileName}", GetAudioMediaHandler)
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static string ResolveAudioStorageDir()
    {
        var mediaRoot = Environment.GetEnvironmentVariable("EXAM_MEDIA_ROOT");
        return !string.IsNullOrWhiteSpace(mediaRoot)
            ? Path.GetFullPath(mediaRoot)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "media", "audio"));
    }

    private static async Task<IResult> UploadAudioHandler(
        HttpRequest request,
        ILoggerFactory loggerFactory,
        CancellationToken token)
    {
        var logger = loggerFactory.CreateLogger("exam_service.AdminUploadEndpoint");
        if (!request.HasFormContentType)
            return Results.BadRequest(new ApiResultDto(false, "Expected multipart/form-data", null!));

        var form = await request.ReadFormAsync(token);
        var file = form.Files["file"] ?? form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
            return Results.BadRequest(new ApiResultDto(false, "Missing 'file' form field", null!));

        if (file.Length > MaxAudioBytes)
            return Results.Json(
                new ApiResultDto(false, $"Audio file too large (max {MaxAudioBytes / 1024 / 1024} MiB)", null!),
                statusCode: StatusCodes.Status413PayloadTooLarge);

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrEmpty(ext) || !AudioMimeTypes.ContainsKey(ext))
        {
            return Results.Json(
                new ApiResultDto(false, $"Unsupported audio extension: '{ext}'. Allowed: {string.Join(", ", AudioMimeTypes.Keys)}", null!),
                statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        if (string.IsNullOrEmpty(file.ContentType) ||
            (!file.ContentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) &&
             !(ext.Equals(".webm", StringComparison.OrdinalIgnoreCase) && file.ContentType.Equals("video/webm", StringComparison.OrdinalIgnoreCase)) &&
             !(ext.Equals(".m4a", StringComparison.OrdinalIgnoreCase) && file.ContentType.Equals("video/mp4", StringComparison.OrdinalIgnoreCase))))
        {
            return Results.Json(
                new ApiResultDto(false, $"Unsupported content-type: '{file.ContentType ?? "<empty>"}'", null!),
                statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        var folder = ResolveAudioStorageDir();
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create audio storage directory {Folder}", folder);
            return Results.Json(
                new ApiResultDto(false, "Failed to store uploaded audio.", null!),
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(folder, fileName);

        try
        {
            await using var stream = File.Create(fullPath);
            await file.CopyToAsync(stream, token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to write uploaded audio {Path}", fullPath);
            return Results.Json(
                new ApiResultDto(false, "Failed to store uploaded audio.", null!),
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var audioUrl = $"/api-exams/exams/media/audio/{fileName}";
        return Results.Ok(new ApiResultDto(true, "Uploaded", new
        {
            audioUrl,
            url = audioUrl,
            fileName,
            contentType = AudioMimeTypes[ext],
            sizeBytes = file.Length
        }));
    }

    private static IResult GetAudioMediaHandler(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName.Contains("..", StringComparison.Ordinal) ||
            Path.GetFileName(fileName) != fileName ||
            !SafeMediaFileNameRegex().IsMatch(fileName))
        {
            return Results.BadRequest(new ApiResultDto(false, "Invalid audio file name", null!));
        }

        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrEmpty(ext) || !AudioMimeTypes.TryGetValue(ext, out var contentType))
            return Results.BadRequest(new ApiResultDto(false, "Unsupported audio format", null!));

        var folder = ResolveAudioStorageDir();
        var fullPath = Path.GetFullPath(Path.Combine(folder, fileName));
        var normalizedFolder = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(normalizedFolder, StringComparison.Ordinal))
            return Results.BadRequest(new ApiResultDto(false, "Invalid audio path", null!));

        if (!File.Exists(fullPath))
            return Results.NotFound(new ApiResultDto(false, "Audio file not found", null!));

        return Results.File(fullPath, contentType, enableRangeProcessing: true);
    }

    private static async Task<IResult> UploadImageHandler(
        HttpRequest request,
        IWebHostEnvironment env,
        ILoggerFactory loggerFactory,
        CancellationToken token)
    {
        var logger = loggerFactory.CreateLogger("exam_service.AdminUploadEndpoint");
        if (!request.HasFormContentType)
            return Results.BadRequest(new ApiResultDto(false, "Expected multipart/form-data", null!));

        var form = await request.ReadFormAsync(token);
        var file = form.Files["file"] ?? form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
            return Results.BadRequest(new ApiResultDto(false, "Missing 'file' form field", null!));

        if (file.Length > MaxBytes)
            return Results.Json(
                new ApiResultDto(false, $"File too large (max {MaxBytes / 1024 / 1024} MB)", null!),
                statusCode: StatusCodes.Status413PayloadTooLarge);

        if (string.IsNullOrEmpty(file.ContentType) ||
            !file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Json(
                new ApiResultDto(false, $"Unsupported content-type: '{file.ContentType ?? "<empty>"}'", null!),
                statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrEmpty(ext) || !AllowedExtensions.Contains(ext))
        {
            return Results.Json(
                new ApiResultDto(false, $"Unsupported file extension: '{ext}'. Allowed: {string.Join(", ", AllowedExtensions)}", null!),
                statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        // Folder layout: wwwroot/uploads/images/<yyyy>/<mm>/<guid>.<ext>
        var webRoot = !string.IsNullOrEmpty(env.WebRootPath)
            ? env.WebRootPath
            : Path.Combine(env.ContentRootPath, "wwwroot");
        var now = DateTime.UtcNow;
        var folder = Path.Combine(
            webRoot,
            "uploads",
            "images",
            now.ToString("yyyy"),
            now.ToString("MM"));

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create upload directory {Folder}", folder);
            return Results.Json(
                new ApiResultDto(false, "Failed to store uploaded file.", null!),
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(folder, fileName);

        try
        {
            await using var stream = File.Create(fullPath);
            await file.CopyToAsync(stream, token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to write uploaded file {Path}", fullPath);
            return Results.Json(
                new ApiResultDto(false, "Failed to store uploaded file.", null!),
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var url = $"/uploads/images/{now:yyyy}/{now:MM}/{fileName}";
        return Results.Ok(new ApiResultDto(true, "Uploaded", new { url }));
    }
}
