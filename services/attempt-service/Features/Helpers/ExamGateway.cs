using Grpc.Core;
using Shared.Grpc.ExamInternal;

namespace attempt_service.Features.Helpers;

public interface IExamGateway
{
    Task<InternalDeliveryExam> GetExamSnapshotAsync(Guid examId, CancellationToken ct, Guid? requesterUserId = null);
    Task<List<ExamListItem>> GetExamListAsync(CancellationToken ct, Guid? requesterUserId = null);
}

public record ExamListItem(Guid Id, string? Title, string? Category, int QuestionCount);

public class ExamGateway : IExamGateway
{
    private readonly ExamInternal.ExamInternalClient _client;
    public ExamGateway(ExamInternal.ExamInternalClient client) => _client = client;

    public async Task<InternalDeliveryExam> GetExamSnapshotAsync(Guid examId, CancellationToken ct, Guid? requesterUserId = null)
    {
        var req = new GetInternalExamRequest
        {
            ExamId = examId.ToString(),
            ShowAnswers = true,
            RequesterUserId = requesterUserId.HasValue && requesterUserId.Value != Guid.Empty
                ? requesterUserId.Value.ToString()
                : string.Empty
        };
        var callOptions = new CallOptions(deadline: DateTime.UtcNow.AddSeconds(5), cancellationToken: ct);
        return await _client.GetInternalExamAsync(req, callOptions)!;
    }
    
    public async Task<List<ExamListItem>> GetExamListAsync(CancellationToken ct, Guid? requesterUserId = null)
    {
        try
        {
            var callOptions = new CallOptions(deadline: DateTime.UtcNow.AddSeconds(10), cancellationToken: ct);
            var req = new GetExamListRequest
            {
                RequesterUserId = requesterUserId.HasValue && requesterUserId.Value != Guid.Empty
                    ? requesterUserId.Value.ToString()
                    : string.Empty
            };
            var response = await _client.GetExamListAsync(req, callOptions);
            return response.Exams.Select(e => new ExamListItem(
                Guid.TryParse(e.Id, out var id) ? id : Guid.Empty,
                e.Title,
                e.Category,
                e.QuestionCount
            )).Where(e => e.Id != Guid.Empty).ToList();
        }
        catch
        {
            return new List<ExamListItem>();
        }
    }
}

public static class GrpcSnapshotSanitizer
{
    public static InternalDeliveryExam Sanitize(InternalDeliveryExam exam)
    {
        var clone = exam.Clone(); // protobuf implements IDeepCloneable
        foreach (var sec in clone.Sections)
        {
            sec.TranscriptMd = string.Empty;
            foreach (var grp in sec.QuestionGroups)
            foreach (var q in grp.Questions)
            {
                foreach (var o in q.Options)
                {
                    if (o.HasIsCorrect)
                        o.ClearIsCorrect(); // unset optional bool
                }

                q.ExplanationMd = string.Empty;
                q.ModelAnswers.Clear();
                // Slot identities are public rendering metadata; accepted values
                // and regex patterns must never reach the exam-taking client.
                foreach (var blank in q.CompletionAccepts)
                {
                    blank.AcceptedTexts.Clear();
                    blank.AcceptedRegex.Clear();
                }
                foreach (var pair in q.MatchPairs)
                    pair.AcceptedValues.Clear();
                q.OrderCorrects.Clear();
                q.ShortAnswerAcceptTexts.Clear();
                q.ShortAnswerAcceptRegex.Clear();
            }
        }
        return clone;
    }
}
