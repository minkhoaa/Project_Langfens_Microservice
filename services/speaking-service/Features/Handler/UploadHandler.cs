using Microsoft.AspNetCore.Mvc;
using speaking_service.Features.Services.User;

namespace speaking_service.Features.Handler
{
    public static class UploadHandler
    {
        public static Task<IResult> UploadAudioHandler(
            IFormFile file, [FromServices] ICloudinaryService service
        ) => service.Upload(file);
    }
}