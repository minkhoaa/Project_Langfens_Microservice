using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Primitives;
using Shared.ExamDto.Contracts.Speaking;

namespace speaking_service.Features.Services.User
{
    public interface ICloudinaryService
    {
        Task<IResult> Upload(IFormFile formFile);

    }
    public class CloudinaryService : ICloudinaryService
    {
        private readonly Cloudinary _cloudinary;
        private readonly ILogger<CloudinaryService> _logger;
        public CloudinaryService(Cloudinary cloudinary, ILogger<CloudinaryService> logger)
        {
            _cloudinary = cloudinary;
            _logger = logger;
        }

        public async Task<IResult> Upload(IFormFile file)
        {
            if (file is null || file.Length == 0)
                return Results.BadRequest("File is invalid");
            // Accept standard audio MIME types AND common audio extensions as a fallback
            // (some clients send wrong MIME types for .wav/.mp3/.m4a/.ogg)
            var allowedExtensions = new[] { ".mp3", ".wav", ".ogg", ".m4a", ".webm", ".mp4", ".aac" };
            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? "";
            var isAudioMime = file.ContentType.StartsWith("audio/") || file.ContentType == "application/octet-stream";
            if (!isAudioMime && !allowedExtensions.Contains(ext))
                return Results.BadRequest("Only audio files (.mp3, .wav, .ogg, .m4a, .webm, .mp4, .aac) are accepted");
            await using var stream = file.OpenReadStream();
            var uploadParams = new VideoUploadParams
            {
                File = new FileDescription(file.FileName, stream),
                Folder = "audio_uploads",
                PublicId = $"{Path.GetFileNameWithoutExtension(file.FileName)}_{Guid.NewGuid():N}"
            };
            var uploadResult = await _cloudinary.UploadAsync(uploadParams);
            if (uploadResult.Error != null)
            {
                _logger.LogError("Cloudinary audio upload failed: {Error}", uploadResult.Error.Message);
                return Results.Problem("Audio upload failed. Please try again.", statusCode: StatusCodes.Status502BadGateway);
            }
            if (uploadResult.SecureUrl is null)
            {
                _logger.LogError("Cloudinary upload returned no secure URL for {PublicId}", uploadResult.PublicId);
                return Results.Problem("Audio upload failed. Please try again.", statusCode: StatusCodes.Status502BadGateway);
            }
            var res = new SpeakingAudioMeta
            {
                PublicId = uploadResult.PublicId,
                AudioUrl = uploadResult.SecureUrl.ToString(),
                Format = uploadResult.Format,
                DurationSec = uploadResult.Duration,
                Bytes = uploadResult.Bytes
            };
            return Results.Ok(new
            {
                publicId = uploadResult.PublicId,
                audioUrl = uploadResult.SecureUrl.ToString(),
                format = uploadResult.Format,
                duration = uploadResult.Duration,
                bytes = uploadResult.Bytes,
                serializedResponse = JsonSerializer.Serialize<SpeakingAudioMeta>(res)
            });
        }

    }
}