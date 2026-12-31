using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using exam_service.Application.Common;
using exam_service.Domains.Entities;
using exam_service.Features.Exams.AdminEndpoint.QuestionEndpoint;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;

public sealed record DraftImportRequest(JsonElement Artifact, string? Domain = null,
    string? SourceRunId = null, string? ArtifactSha256 = null);

internal static partial class AdminDraftImport
{
    private static readonly JsonSerializerOptions ReceiptJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        NewLine = "\n",
    };

    private static readonly JsonSerializerOptions CompactReceiptJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    public static async Task<IResult> ImportDraftAsync(DraftImportRequest request, ExamDbContext db, HttpContext? httpContext, CancellationToken ct)
    {
        Exam exam;
        try
        {
            var artifact = request.Artifact;
            var artifactDomain = OptionalText(artifact, "domain")?.ToLowerInvariant();
            var domain = request.Domain?.ToLowerInvariant() ?? artifactDomain;
            Require(artifactDomain == null || domain == artifactDomain, "The artifact domain does not match the request.");
            exam = domain switch
            {
                "reading" => ReadReading(artifact, QuestionSkill.Reading),
                "listening" => ReadReading(artifact, QuestionSkill.Listening),
                "grammar" => ReadGrammar(artifact),
                _ => throw new FormatException("Choose the reading, listening, or grammar artifact domain.")
            };
            var sourceRunId = request.SourceRunId?.Trim();
            Require(sourceRunId is null or { Length: > 0 and <= 128 }, "sourceRunId must contain 1–128 characters.");
            exam.SourceRunId = sourceRunId;
            exam.ArtifactSha256 = ArtifactDigest(artifact, request.ArtifactSha256);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or ArgumentException)
        {
            return Results.BadRequest(new ApiResultDto(false,
                ex is FormatException ? ex.Message : "Malformed canonical exam artifact.", null!));
        }

        var existing = await FindAsync(db, exam.ArtifactSha256, ct);
        if (existing != null) return Imported(existing, true);

        var slug = SlugHelper.ToSlug(exam.Title);
        exam.Slug = $"{(string.IsNullOrEmpty(slug) ? "generated-exam" : slug)}-{exam.ArtifactSha256}";
        try
        {
            // The new row is not visible to editors until commit. Hash the persisted
            // graph (including PostgreSQL JSONB normalization) in this transaction,
            // so the import receipt cannot accidentally describe a concurrent edit.
            var importedRevision = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                db.Exams.Add(exam);
                AdminExamReview.AddAuditLog(db, httpContext, "IMPORT_DRAFT", exam.Id, "EXAM", exam.Id.ToString(), exam.ArtifactSha256,
                    new { exam.Category, exam.Level, exam.SourceRunId, Sections = exam.Sections.Count });

                await using var transaction = db.Database.IsRelational()
                    ? await db.Database.BeginTransactionAsync(ct)
                    : null;
                try
                {
                    await db.SaveChangesAsync(ct);
                    var rev = await ExamRevision.ComputeExamRevisionHashAsync(db, exam.Id, ct)
                        ?? throw new InvalidOperationException("Imported revision could not be verified.");
                    if (transaction != null) await transaction.CommitAsync(ct);
                    return rev;
                }
                catch
                {
                    db.ChangeTracker.Clear();
                    throw;
                }
            });
            return Imported(exam, false, importedRevision);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_exams_ArtifactSha256" or "IX_exams_Slug" })
        {
            db.ChangeTracker.Clear();
            existing = await FindAsync(db, exam.ArtifactSha256, ct);
            if (existing == null) throw;
            return Imported(existing, true);
        }
    }

    private static Task<Exam?> FindAsync(ExamDbContext db, string hash, CancellationToken ct) =>
        db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.ArtifactSha256 == hash, ct);

    private static IResult Imported(Exam exam, bool alreadyImported, string? importedRevisionSha256 = null) => Results.Ok(new
    {
        Exam = AdminExamReview.Summary(exam),
        AlreadyImported = alreadyImported,
        // Only a newly created graph represents the exact artifact just inspected.
        // Existing drafts may have been edited and must be reviewed in the editor.
        ImportedRevisionSha256 = alreadyImported ? null : importedRevisionSha256
    });

    private static string ArtifactDigest(JsonElement artifact, string? supplied)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteCanonical(writer, artifact);
        // Receipt and request encodings can differ; deduplicate on the canonical artifact alone.
        var canonical = ExamRevision.Digest(stream.ToArray());
        if (supplied == null) return canonical;
        Require(supplied.Length == 64 && supplied.All(Uri.IsHexDigit), "artifactSha256 must contain 64 hex digits.");
        var digest = supplied.ToLowerInvariant();
        var indentedBytes = JsonSerializer.SerializeToUtf8Bytes(artifact, ReceiptJson);
        var indentedLfBytes = indentedBytes.Concat([(byte)'\n']).ToArray();
        var compactBytes = JsonSerializer.SerializeToUtf8Bytes(artifact, CompactReceiptJson);
        var compactLfBytes = compactBytes.Concat([(byte)'\n']).ToArray();
        var rawBytes = Encoding.UTF8.GetBytes(artifact.GetRawText());
        if (digest == canonical
            || digest == ExamRevision.Digest(indentedBytes)
            || digest == ExamRevision.Digest(indentedLfBytes)
            || digest == ExamRevision.Digest(compactBytes)
            || digest == ExamRevision.Digest(compactLfBytes)
            || digest == ExamRevision.Digest(rawBytes))
            return canonical;
        throw new FormatException("artifactSha256 does not match the artifact.");
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                string? previous = null;
                foreach (var property in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    Require(property.Name != previous, "Duplicate artifact property.");
                    previous = property.Name;
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static Exam ReadGrammar(JsonElement artifact)
    {
        OnlyProperties(artifact, "version", "domain", "title", "targetCEFR", "theme", "instructions", "itemCount", "items", "kcTag", "evidence");
        Require(Text(artifact, "version") is "1.0.0" or "2.0.0", "Unsupported Grammar artifact version.");
        _ = Text(artifact, "theme", 3, 100);
        var level = Text(artifact, "targetCEFR");
        Require(level is "B1" or "B2" or "C1" or "C2" or "B2-C1" or "C1-C2", "Invalid Grammar CEFR level.");
        var items = Items(artifact, "items");
        Require(Number(artifact, "itemCount") == 10 && items.Length == 10, "Grammar artifacts must have 10 items.");

        var exam = new Exam
        {
            Title = Text(artifact, "title", 5, 150), Category = ExamCategory.GRAMMAR,
            Level = level.Split('-')[0], DurationMin = 15
        };
        var section = new ExamSection
        {
            Idx = 1, Title = exam.Title, InstructionsMd = Text(artifact, "instructions", 10)
        };
        exam.Sections.Add(section);

        var itemIds = new HashSet<string>(StringComparer.Ordinal);
        var types = new HashSet<string>(StringComparer.Ordinal);
        ExamQuestionGroup? group = null;
        string? previousType = null;
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            OnlyProperties(item, "id", "type", "rule", "prompt", "options", "key", "acceptableAlternatives", "explanation", "kcTag", "evidence");
            var id = Text(item, "id");
            Require(GrammarItemId().IsMatch(id) && itemIds.Add(id), "Grammar item IDs must be unique and match q-N.");
            var type = Text(item, "type");
            types.Add(type);
            var rule = Text(item, "rule", 5);
            var key = Text(item, "key");
            var prompt = Text(item, "prompt", 10);
            var explanation = Text(item, "explanation", 15);
            var answers = new[] { key }.Concat(Texts(item, "acceptableAlternatives") ?? [])
                .Distinct(StringComparer.Ordinal).ToArray();
            var question = new ExamQuestion
            {
                Idx = i + 1, Skill = QuestionSkill.Grammar, Difficulty = 2,
                PromptMd = prompt, ExplanationMd = $"**Rule**\n\n{rule}\n\n{explanation}",
                KcTag = OptionalText(item, "kcTag"),
                EvidenceJson = OptionalJsonRaw(item, "evidence")
            };

            switch (type)
            {
                case "MULTIPLE_CHOICE":
                    question.Type = QuestionType.MultipleChoiceSingle;
                    var options = Texts(item, "options") ?? [];
                    Require(options.Count == 4 && options.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4,
                        $"{id}: expected four distinct multiple-choice options.");
                    var correct = options.FindIndex(option => string.Equals(option, key, StringComparison.OrdinalIgnoreCase));
                    if (correct < 0 && key.Length == 1) correct = char.ToUpperInvariant(key[0]) - 'A';
                    Require(correct is >= 0 and < 4, $"{id}: key must match an option or its letter.");
                    question.Options = options.Select((option, idx) => new ExamOption
                    {
                        Idx = idx + 1, ContentMd = option, IsCorrect = idx == correct
                    }).ToList();
                    break;
                case "GAP_FILL":
                    question.Type = QuestionType.SentenceCompletion;
                    question.PromptMd = GrammarBlank().Replace(prompt, "[1]");
                    Require(BlankMarker().Matches(question.PromptMd!).Count == 1
                        && question.PromptMd!.Contains("[1]", StringComparison.Ordinal), $"{id}: expected one gap marker.");
                    question.BlankAcceptTexts = new() { ["1"] = answers };
                    break;
                case "SENTENCE_TRANSFORMATION":
                case "ERROR_CORRECTION":
                    question.Type = QuestionType.ShortAnswer;
                    question.ShortAnswerAcceptTexts = answers.ToList();
                    var acceptRegex = Texts(item, "acceptRegex");
                    if (acceptRegex is { Count: > 0 })
                        question.ShortAnswerAcceptRegex = acceptRegex.ToList();
                    break;
                default:
                    throw new FormatException($"{id}: unsupported Grammar question type.");
            }
            Require(type == "MULTIPLE_CHOICE" || !item.TryGetProperty("options", out _), $"{id}: unexpected options.");

            if (group == null || type != previousType)
            {
                group = new() { Idx = section.QuestionGroups.Count + 1, StartIdx = i + 1, InstructionMd = "" };
                section.QuestionGroups.Add(group);
                previousType = type;
            }
            group.EndIdx = i + 1;
            group.Questions.Add(question);
            section.Questions.Add(question);
        }
        Require(types.Count == 4, "Grammar artifacts must contain all four question types.");
        return exam;
    }

    private static Exam ReadReading(JsonElement artifact, string defaultSkill = QuestionSkill.Reading)
    {
        var level = OptionalText(artifact, "level") switch
        {
            "A1" => ExamLevel.A1, "A2" => ExamLevel.A2, "B1" => ExamLevel.B1, "C1" or "C1-C2" => ExamLevel.C1,
            "C2" => ExamLevel.C2, _ => ExamLevel.B2
        };
        var sections = Items(artifact, "sections");
        Require(sections.Length >= 1 && artifact.TryGetProperty("complete", out var complete) && complete.GetBoolean(),
            "Exam imports require at least one complete section.");
        var durationMin = artifact.TryGetProperty("durationMin", out var durEl) && durEl.TryGetInt32(out var dur) && dur > 0
            ? dur
            : (sections.Length >= 3 ? 60 : (defaultSkill == QuestionSkill.Listening ? 30 : 20));
        var exam = new Exam
        {
            Title = Text(artifact, "title"),
            Category = ExamCategory.IELTS,
            Level = level,
            DurationMin = durationMin,
            DescriptionMd = OptionalText(artifact, "descriptionMd"),
            ImageUrl = OptionalText(artifact, "imageUrl")
        };
        var next = 1;
        foreach (var source in sections.OrderBy(s => Number(s, "idx")))
        {
            var audioUrl = OptionalText(source, "audioUrl");
            var passageMd = OptionalText(source, "passageMd");
            Require(!string.IsNullOrWhiteSpace(passageMd) || !string.IsNullOrWhiteSpace(audioUrl),
                "Section requires passageMd or audioUrl.");
            var section = new ExamSection
            {
                Idx = Number(source, "idx"),
                Title = Text(source, "title"),
                PassageMd = passageMd,
                AudioUrl = audioUrl,
                TranscriptMd = OptionalText(source, "transcriptMd"),
                InstructionsMd = OptionalText(source, "instructionsMd")
            };
            Require(section.Idx == exam.Sections.Count + 1, "Exam sections must have consecutive indices.");
            Require(!source.TryGetProperty("questions", out var ungrouped) || ungrouped.GetArrayLength() == 0,
                "Questions must belong to groups.");
            exam.Sections.Add(section);
            var groups = Items(source, "questionGroups");
            foreach (var entry in groups.OrderBy(g => Number(g, "idx")))
            {
                var group = new ExamQuestionGroup
                {
                    Idx = Number(entry, "idx"), StartIdx = Number(entry, "startIdx"), EndIdx = Number(entry, "endIdx"),
                    InstructionMd = Text(entry, "instructionMd")
                };
                Require(group.Idx == section.QuestionGroups.Count + 1 && group.StartIdx == next, "Invalid question group order or bounds.");
                section.QuestionGroups.Add(group);
                var questions = Items(entry, "questions");
                foreach (var data in questions.OrderBy(q => Number(q, "idx")))
                {
                    var question = ReadReadingQuestion(data, defaultSkill);
                    Require(question.Idx == next++, "Question indices must be consecutive across the paper.");
                    group.Questions.Add(question);
                    section.Questions.Add(question);
                }
                Require(group.EndIdx == next - 1, "Question group end index must match its last question.");
            }
        }
        var totalQuestions = next - 1;
        Require(totalQuestions > 0 && (!artifact.TryGetProperty("expectedQuestionCount", out _) || Number(artifact, "expectedQuestionCount") == totalQuestions),
            "Exam question count does not match expectedQuestionCount.");
        return exam;
    }

    private static ExamQuestion ReadReadingQuestion(JsonElement data, string defaultSkill = QuestionSkill.Reading)
    {
        var rawSkill = OptionalText(data, "skill");
        Require(rawSkill is null or QuestionSkill.Reading or QuestionSkill.Listening,
            $"Question {Number(data, "idx")}: expected Reading or Listening skill.");
        var question = new ExamQuestion
        {
            Idx = Number(data, "idx"), Type = Text(data, "type"), Skill = rawSkill ?? defaultSkill,
            Difficulty = data.TryGetProperty("difficulty", out _) ? Number(data, "difficulty") : 2,
            PromptMd = Text(data, "promptMd"), ExplanationMd = OptionalText(data, "explanationMd"),
            ImageUrl = OptionalText(data, "imageUrl"),
            BlankAcceptTexts = Map(data, "blankAcceptTexts"), BlankAcceptRegex = Map(data, "blankAcceptRegex"),
            MatchPairs = Map(data, "matchPairs"), OrderCorrects = Texts(data, "orderCorrects"),
            ShortAnswerAcceptTexts = Texts(data, "shortAnswerAcceptTexts"), ShortAnswerAcceptRegex = Texts(data, "shortAnswerAcceptRegex"),
            ModelAnswers = Texts(data, "modelAnswers"), WordList = Texts(data, "wordList"),
            EvidenceJson = OptionalJsonRaw(data, "evidence"),
            KcTag = OptionalText(data, "kcTag")
        };
        if (data.TryGetProperty("options", out var options))
            question.Options = options.EnumerateArray().Select(option => new ExamOption
            {
                Idx = Number(option, "idx"), ContentMd = OptionalText(option, "contentMd") ?? "",
                IsCorrect = option.TryGetProperty("isCorrect", out var correct)
                    ? correct.GetBoolean() : throw new FormatException("Option isCorrect is required."),
                ImageUrl = OptionalText(option, "imageUrl"), AltText = OptionalText(option, "altText")
            }).OrderBy(option => option.Idx).ToList();

        Require(question.Options.Select(o => o.Idx).SequenceEqual(Enumerable.Range(1, question.Options.Count))
            && question.Options.All(o => !string.IsNullOrWhiteSpace(o.ContentMd) || !string.IsNullOrWhiteSpace(o.ImageUrl)),
            $"Question {question.Idx}: invalid options.");
        var correctCount = question.Options.Count(o => o.IsCorrect);
        var valid = question.Type switch
        {
            QuestionType.TrueFalseNotGiven => correctCount == 1 && IsTruthSet(question.Options, "True", "False"),
            QuestionType.YesNoNotGiven => correctCount == 1 && IsTruthSet(question.Options, "Yes", "No"),
            QuestionType.MultipleChoiceSingle or QuestionType.MultipleChoiceSingleImage => correctCount == 1 && question.Options.Count >= 2,
            QuestionType.MultipleChoiceMultiple => correctCount >= 2 && question.Options.Count >= 3 && correctCount < question.Options.Count,
            QuestionType.SummaryCompletion or QuestionType.TableCompletion or QuestionType.NoteCompletion
                or QuestionType.FormCompletion or QuestionType.SentenceCompletion or QuestionType.DiagramLabel or QuestionType.MapLabel
                => correctCount == 0 && question.BlankAcceptTexts is { Count: >= 1 }
                    && question.BlankAcceptTexts.All(pair => NumericBlank(pair.Key) && pair.Value is { Length: > 0 })
                    && (question.BlankAcceptRegex?.Keys.All(question.BlankAcceptTexts.ContainsKey) ?? true),
            QuestionType.MatchingHeading or QuestionType.MatchingInformation or QuestionType.MatchingFeatures
                or QuestionType.MatchingEndings or QuestionType.Classification => correctCount == 0 && question.MatchPairs is { Count: >= 1 },
            QuestionType.FlowChart => correctCount == 0 && question.OrderCorrects is { Count: >= 2 },
            QuestionType.ShortAnswer => correctCount == 0,
            _ => false
        };
        Require(valid && AdminQuestionService.ValidatePayload(question.Type, question.PromptMd, question.BlankAcceptTexts,
            question.MatchPairs, question.OrderCorrects, question.ShortAnswerAcceptTexts,
            blankAcceptRegex: question.BlankAcceptRegex, shortAnswerAcceptRegex: question.ShortAnswerAcceptRegex) == null,
            $"Question {question.Idx}: invalid question type or answer key.");
        return question;
    }

    private static bool IsTruthSet(List<ExamOption> options, string yes, string no) => options.Count == 3
        && new HashSet<string>(options.Select(o => o.ContentMd.Trim()), StringComparer.OrdinalIgnoreCase).SetEquals([yes, no, "Not Given"]);

    private static bool NumericBlank(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number > 0 && value == number.ToString(CultureInfo.InvariantCulture);

    private static string Text(JsonElement owner, string name, int min = 1, int max = int.MaxValue)
    {
        var value = OptionalText(owner, name);
        Require(!string.IsNullOrWhiteSpace(value) && value!.Length >= min && value.Length <= max, $"Invalid or missing {name}.");
        return value!;
    }

    private static string? OptionalText(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;

    private static string? OptionalJsonRaw(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined
            ? value.GetRawText()
            : null;

    private static int Number(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
            ? number : throw new FormatException($"Invalid or missing {name}.");

    private static JsonElement[] Items(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var array) && array.GetArrayLength() > 0
            ? array.EnumerateArray().ToArray() : throw new FormatException($"Invalid or empty {name}.");

    private static List<string>? Texts(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var array) ? array.EnumerateArray().Select(RequiredListText).ToList() : null;

    private static string RequiredListText(JsonElement element) =>
        element.GetString()?.Trim() is { Length: > 0 } text ? text : throw new FormatException("Empty answer or option.");

    private static Dictionary<string, string[]?>? Map(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var map) ? map.EnumerateObject().ToDictionary(
            pair => pair.Name, pair => (string[]?)pair.Value.EnumerateArray().Select(RequiredListText).ToArray()) : null;

    private static void OnlyProperties(JsonElement owner, params string[] properties) =>
        Require(owner.EnumerateObject().All(p => properties.Contains(p.Name, StringComparer.Ordinal)), "Unexpected Grammar artifact property.");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new FormatException(message);
    }

    [GeneratedRegex(@"^q-[0-9]+$")]
    private static partial Regex GrammarItemId();

    [GeneratedRegex(@"_{3,}|\[blank\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GrammarBlank();

    [GeneratedRegex(@"\[\d+\]")]
    private static partial Regex BlankMarker();
}
