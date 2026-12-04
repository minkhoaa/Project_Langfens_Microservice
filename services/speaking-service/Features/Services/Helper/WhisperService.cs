using System.Net.WebSockets;
using System.Text.Json;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Services.User;

namespace speaking_service.Features.Services.Helper;

public interface IWhisperService
{
    Task<string> Transcript(IFormFile request, CancellationToken token);
    Task HandleWebsocketAsync(HttpContext context, CancellationToken token);
}

public class WhisperService(IPronunciationTranscriber transcriber, ISpeakingService speaking, IUserContext user,
    ILogger<WhisperService> logger) : IWhisperService
{
    private const int ControlLimit = 32 * 1024;
    private const int PreviewWindowBytes = 8 * AudioNormalizer.BytesPerSecond;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record Control(string? Action, Guid? ExamId, string? Mode, string? Reference,
        int? TimeSpentSeconds, bool Grade);

    public Task<string> Transcript(IFormFile request, CancellationToken token) =>
        TranscribeAsync(request, preview: false, token);

    public async Task HandleWebsocketAsync(HttpContext context, CancellationToken token)
    {
        if (user.UserId == Guid.Empty)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var format = context.Request.Query["format"].ToString();
        var rawPcm = format == "pcm16";
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var previewCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var sendLock = new SemaphoreSlim(1);
        using var audio = new MemoryStream();
        var buffer = new byte[64 * 1024];
        var nextPreview = DateTimeOffset.UtcNow.AddSeconds(2);
        var preview = Task.CompletedTask;

        async Task SendAsync(object message, CancellationToken ct)
        {
            await sendLock.WaitAsync(ct);
            try
            {
                if (socket.State == WebSocketState.Open)
                    await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions).AsMemory(),
                        WebSocketMessageType.Text, true, ct);
            }
            finally { sendLock.Release(); }
        }

        async Task SendPreviewAsync(byte[] snapshot, CancellationToken ct)
        {
            try
            {
                using var source = new MemoryStream(snapshot, writable: false);
                using var recording = OpenRecording(source, rawPcm);
                var text = await TranscribeAsync(AsFormFile(recording), preview: true, ct);
                if (!string.IsNullOrWhiteSpace(text))
                    await SendAsync(new { type = "partial_transcript", text }, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                // A container may be incomplete until finalization. A later snapshot can be decodable.
                logger.LogDebug("Speaking preview skipped ({ErrorType})", ex.GetType().Name);
            }
        }

        try
        {
            if (format is not ("" or "container" or "pcm16"))
                throw new SpeakingPipelineException(422, "unsupported_audio_format", "Use container audio or format=pcm16.");

            while (socket.State == WebSocketState.Open)
            {
                using var control = new MemoryStream();
                ValueWebSocketReceiveResult frame;
                do
                {
                    frame = await socket.ReceiveAsync(buffer.AsMemory(), token);
                    if (frame.MessageType == WebSocketMessageType.Close)
                    {
                        await previewCancellation.CancelAsync();
                        await preview;
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token);
                        return;
                    }

                    var binary = frame.MessageType == WebSocketMessageType.Binary;
                    var destination = binary ? audio : control;
                    if (destination.Length + frame.Count > (binary ? AudioNormalizer.MaxBytes : ControlLimit))
                    {
                        if (binary) throw SpeakingPipelineException.AudioTooLarge();
                        throw new SpeakingPipelineException(422, "control_too_large", "The control message exceeds 32 KiB.");
                    }
                    if (binary && rawPcm && destination.Length + frame.Count > AudioNormalizer.MaxSeconds * AudioNormalizer.BytesPerSecond)
                        throw SpeakingPipelineException.InvalidAudio("Recording exceeds 180 seconds.");
                    destination.Write(buffer, 0, frame.Count);
                } while (!frame.EndOfMessage);

                if (frame.MessageType == WebSocketMessageType.Binary)
                {
                    if (preview.IsCompleted && audio.Length >= AudioNormalizer.BytesPerSecond / 4 &&
                        DateTimeOffset.UtcNow >= nextPreview)
                    {
                        nextPreview = DateTimeOffset.UtcNow.AddSeconds(2);
                        preview = SendPreviewAsync(audio.ToArray(), previewCancellation.Token);
                    }
                    continue;
                }

                var command = ReadControl(control);
                await previewCancellation.CancelAsync();
                await preview;
                if (command.Action == "cancel")
                {
                    await SendAsync(new { type = "cancelled" }, token);
                    break;
                }

                using var recording = OpenRecording(audio, rawPcm);
                var result = await speaking.FinalizeAsync(AsFormFile(recording), command.ExamId, command.Mode!,
                    command.Reference!, command.TimeSpentSeconds, command.Grade, token);
                await SendAsync(new
                {
                    type = "final_result", result.SubmissionId, result.PronunciationAnalysisId, result.PronunciationStatus,
                    result.Transcript, result.Grade, result.Pronunciation,
                }, token);
                break;
            }
        }
        catch (SpeakingPipelineException ex)
        {
            await previewCancellation.CancelAsync();
            await preview;
            await SendAsync(new { type = "error", ex.Code, ex.Message }, token);
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "Invalid audio payload on speaking websocket");
            await SendAsync(new { type = "error", code = "invalid_audio", message = "Invalid or unsupported audio recording." }, token);
        }
        catch (WebSocketException) { return; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Speaking stream finalization failed");
            await SendAsync(new { type = "error", code = "speaking_unavailable", message = "Speaking analysis is unavailable. Please retry." }, token);
        }
        finally
        {
            await previewCancellation.CancelAsync();
            await preview;
        }

        if (socket.State == WebSocketState.Open)
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token);
    }

    private static Control ReadControl(MemoryStream stream)
    {
        Control? command;
        try
        {
            command = JsonSerializer.Deserialize<Control>(stream.GetBuffer().AsSpan(0, (int)stream.Length), JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new SpeakingPipelineException(422, "invalid_control", "Send a valid JSON finalize or cancel control message.", ex);
        }
        if (command?.Action == "cancel") return command;
        var mode = command?.Mode ?? "free_speech";
        var reference = command?.Reference?.Trim() ?? "";
        if (command?.Action != "finalize" || mode is not ("free_speech" or "read_aloud") ||
            (mode == "read_aloud" ? reference.Length is 0 or > 6000 : reference.Length > 0) ||
            command.TimeSpentSeconds < 0 || command.ExamId == Guid.Empty)
            throw new SpeakingPipelineException(422, "invalid_control", "Finalize requires a valid mode, reference, exam ID and elapsed time.");
        return command with { Mode = mode, Reference = reference };
    }

    private static MemoryStream OpenRecording(MemoryStream source, bool pcm)
    {
        source.Position = 0;
        if (!pcm) return source;

        var length = (int)source.Length;
        AudioNormalizer.ValidatePcmLength(length);
        var wav = new MemoryStream(length + AudioNormalizer.WaveHeaderSize);
        AudioNormalizer.WriteWaveHeader(wav, length);
        source.CopyTo(wav);
        wav.Position = 0;
        return wav;
    }

    private static IFormFile AsFormFile(MemoryStream recording) =>
        new FormFile(recording, 0, recording.Length, "speech", "recording");

    private async Task<string> TranscribeAsync(IFormFile request, bool preview, CancellationToken token)
    {
        if (request.Length is <= 0 or > AudioNormalizer.MaxBytes)
            throw new InvalidDataException("Provide a non-empty recording up to 25 MiB.");
        var input = Path.GetTempFileName();
        var normalized = input + ".wav";
        try
        {
            await using (var target = File.OpenWrite(input))
                await request.CopyToAsync(target, token);
            await AudioNormalizer.NormalizeTo16KWavAsync(input, normalized, token);
            await using var wav = File.OpenRead(normalized);
            if (!preview || wav.Length <= PreviewWindowBytes + AudioNormalizer.WaveHeaderSize)
                return (await transcriber.TranscribeAsync(wav, token)).Text;

            using var tail = new MemoryStream(PreviewWindowBytes + AudioNormalizer.WaveHeaderSize);
            AudioNormalizer.WriteWaveHeader(tail, PreviewWindowBytes);
            wav.Position = wav.Length - PreviewWindowBytes;
            await wav.CopyToAsync(tail, token);
            tail.Position = 0;
            return (await transcriber.TranscribeAsync(tail, token)).Text;
        }
        finally
        {
            File.Delete(input);
            File.Delete(normalized);
        }
    }
}
