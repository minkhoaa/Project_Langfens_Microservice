using Whisper.net.Ggml;

namespace speaking_service.Features.Helper;

public static class WhisperModelHelper
{
    public static (string Name, GgmlType Type) ResolveModel(string? configured = null) =>
        (configured ?? Environment.GetEnvironmentVariable("WHISPER_MODEL"))?.Trim().ToLowerInvariant() switch
        {
            "tiny.en" => ("tiny.en", GgmlType.TinyEn),
            "small.en" => ("small.en", GgmlType.SmallEn),
            "medium.en" => ("medium.en", GgmlType.MediumEn),
            _ => ("base.en", GgmlType.BaseEn),
        };

    public static async Task<string> EnsureModelDownloadedAsync()
    {
        var (name, type) = ResolveModel();
        var modelDir = Path.Combine(AppContext.BaseDirectory, "Models");
        Directory.CreateDirectory(modelDir);
        var modelPath = Path.Combine(modelDir, $"ggml-{name}.bin");
        if (!File.Exists(modelPath))
        {
            var tempPath = $"{modelPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                Console.WriteLine($"Downloading {modelPath}");
                await using var modelStream = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(type);
                await using (var fileWriter = File.Create(tempPath))
                    await modelStream.CopyToAsync(fileWriter);
                File.Move(tempPath, modelPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                throw;
            }
        }

        return modelPath;
    }
}

