using speaking_service.Features.Pronunciation;

namespace speaking_service.Features.Helper;

public interface IAudioDownloader
{
    Task<(IFormFile File, MemoryStream Stream)> GetAudioStreamAsync(
        string url, CancellationToken token, string fileName = "audio/webm");
}

public class AudioDownloader(HttpClient client) : IAudioDownloader
{
    public async Task<(IFormFile File, MemoryStream Stream)> GetAudioStreamAsync(
        string url, CancellationToken token, string fileName = "audio/webm")
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > AudioNormalizer.MaxBytes)
            throw SpeakingPipelineException.AudioTooLarge();

        await using var source = await response.Content.ReadAsStreamAsync(token);
        var audio = new MemoryStream();
        try
        {
            var buffer = new byte[65536];
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                if (audio.Length + read > AudioNormalizer.MaxBytes)
                    throw SpeakingPipelineException.AudioTooLarge();
                await audio.WriteAsync(buffer.AsMemory(0, read), token);
            }
            audio.Position = 0;
            var file = new FormFile(audio, 0, audio.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = response.Content.Headers.ContentType?.ToString() ?? "audio/webm",
            };
            return (file, audio);
        }
        catch
        {
            await audio.DisposeAsync();
            throw;
        }
    }
}
