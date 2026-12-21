using System.Text.Json;
using Shared.ExamDto.Contracts.Speaking;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Storage;

namespace speaking_service.Features.Services.User;

public interface ICloudinaryService
{
    Task<IResult> Upload(IFormFile formFile);
}

/// <summary>
/// Private object-storage upload service (replaces public Cloudinary with 24h private MinIO/S3 or local store).
/// </summary>
public class CloudinaryService(
    ISpeakingObjectStorage storage,
    IUserContext user,
    ILogger<CloudinaryService> logger) : ICloudinaryService
{
    private static readonly string[] AllowedExtensions = [".mp3", ".wav", ".ogg", ".m4a", ".webm", ".mp4", ".aac"];

    public async Task<IResult> Upload(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return Results.BadRequest("File is invalid");

        var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? "";
        var isAudioMime = file.ContentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)
            || file.ContentType == "application/octet-stream";
        if (!isAudioMime && !AllowedExtensions.Contains(ext))
            return Results.BadRequest("Only audio files (.mp3, .wav, .ogg, .m4a, .webm, .mp4, .aac) are accepted");

        try
        {
            var stored = await storage.UploadAsync(file, user.UserId, CancellationToken.None);
            var meta = new SpeakingAudioMeta
            {
                PublicId = stored.StorageObjectKey,
                AudioUrl = stored.StorageObjectKey,
                Format = ext.TrimStart('.'),
                Bytes = stored.Bytes,
            };
            return Results.Ok(new
            {
                storageObjectKey = stored.StorageObjectKey,
                publicId = stored.StorageObjectKey,
                audioUrl = stored.StorageObjectKey,
                format = meta.Format,
                bytes = stored.Bytes,
                expiresAtUtc = stored.ExpiresAtUtc,
                provider = stored.Provider,
                serializedResponse = JsonSerializer.Serialize(meta),
            });
        }
        catch (InvalidDataException ex)
        {
            return Results.BadRequest(ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Private audio upload failed");
            return Results.Problem("Audio upload failed. Please try again.", statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
