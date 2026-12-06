using System.IO.Compression;
using System.Text.Json;
using dictionary_service.Contracts;
using dictionary_service.Domains.Entities;
using dictionary_service.Features.Helper;
using dictionary_service.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace dictionary_service.Features.Service
{
    public interface IDictionaryService
    {
        Task<IResult> GetSuggests(string word, string? pos, CancellationToken token);
        Task<IResult> GetDetails(int id, CancellationToken token);
        Task<IResult> LookupWord(string word, CancellationToken token);
        Task<IResult> Import(IFormFile file, int? maxLines, CancellationToken ct);
        Task<IResult> ListWordsAdmin(string? q, string? pos, int page, int pageSize, CancellationToken ct);
        Task<IResult> GetWordAdmin(long id, CancellationToken ct);
        Task<IResult> CreateWordAdmin(AdminWordUpsertRequest req, CancellationToken ct);
        Task<IResult> UpdateWordAdmin(long id, AdminWordUpsertRequest req, CancellationToken ct);
        Task<IResult> DeleteWordAdmin(long id, CancellationToken ct);
        Task<IResult> ListImportJobsAdmin(int page, int pageSize, CancellationToken ct);
        Task<IResult> GetImportJobAdmin(Guid jobId, CancellationToken ct);
    }

    public class DictionaryService : IDictionaryService
    {
        private readonly DictionaryDbContext _context;
        private readonly IDictionaryDtoMapper _mapper;

        public DictionaryService(DictionaryDbContext context, IDictionaryDtoMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        public async Task<IResult> GetDetails(int id, CancellationToken token)
        {
            var entry = await _context.Dictionary.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id, token);

            if (entry is null)
                return Results.NotFound(new { id });

            var doc = DictionaryDoc.FromEntity(entry);
            var dto = await _mapper.ToDetailsDtoAsync(doc, maxSenses: 10, maxExamplesPerSense: 2, token);
            return Results.Ok(dto);
        }

        public async Task<IResult> GetSuggests(string word, string? pos, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(word))
                return Results.BadRequest("word is required");

            var norm = word.Trim().ToLowerInvariant();

            // Prefix and substring search on WordNorm (backed by pg_trgm GIN index).
            IQueryable<DictionaryEntry> q = _context.Dictionary.AsNoTracking()
                .Where(x => x.WordNorm.StartsWith(norm) || x.WordNorm.Contains(norm));

            if (!string.IsNullOrWhiteSpace(pos))
                q = q.Where(x => x.Pos == pos);

            var rows = await q
                .OrderBy(x => x.WordNorm == norm ? 0 : 1)
                .ThenBy(x => x.WordNorm.Length)
                .ThenBy(x => x.WordNorm)
                .Take(string.IsNullOrWhiteSpace(pos) ? 10 : 20)
                .Select(x => new { x.Id, x.Word, x.Pos, score = 1.0 })
                .ToListAsync(token);

            return Results.Ok(rows);
        }

        public async Task<IResult> LookupWord(string word, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(word))
                return Results.BadRequest("word is required");

            var norm = word.Trim().ToLowerInvariant();

            // Exact match first
            var entry = await _context.Dictionary.AsNoTracking()
                .FirstOrDefaultAsync(x => x.WordNorm == norm, token);

            // Fallback to a single best match (prefix preferred, else contains)
            if (entry is null)
            {
                entry = await _context.Dictionary.AsNoTracking()
                    .Where(x => x.WordNorm.StartsWith(norm))
                    .OrderBy(x => x.WordNorm.Length)
                    .FirstOrDefaultAsync(token);
            }

            if (entry is null)
                return Results.NotFound(new { word, message = "Word not found" });

            var doc = DictionaryDoc.FromEntity(entry);
            var dto = await _mapper.ToDetailsDtoAsync(doc, maxSenses: 5, maxExamplesPerSense: 2, token);
            return Results.Ok(dto);
        }

        public async Task<IResult> Import(IFormFile file, int? maxLines, CancellationToken ct)
        {
            if (file is null || file.Length == 0)
                return Results.BadRequest("file is empty");

            var isGz =
                file.FileName.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(file.ContentType, "application/gzip", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(file.ContentType, "application/x-gzip", StringComparison.OrdinalIgnoreCase);

            var job = new DictionaryImportJob
            {
                Id = Guid.NewGuid(),
                FileName = file.FileName,
                Status = "RUNNING",
                StartedAt = DateTimeOffset.UtcNow
            };
            _context.ImportJobs.Add(job);
            await _context.SaveChangesAsync(ct);

            const int batchSize = 100;
            long read = 0, imported = 0, skipped = 0;

            try
            {
                _context.ChangeTracker.AutoDetectChangesEnabled = false;

                await using var uploadStream = file.OpenReadStream();
                Stream baseStream = uploadStream;
                if (isGz) baseStream = new GZipStream(uploadStream, CompressionMode.Decompress);

                using var sr = new StreamReader(baseStream);

                var batch = new List<DictionaryEntry>(batchSize);

                while (!sr.EndOfStream && !ct.IsCancellationRequested)
                {
                    if (maxLines is not null && read >= maxLines.Value) break;

                    var line = await sr.ReadLineAsync();
                    read++;

                    if (string.IsNullOrWhiteSpace(line)) { skipped++; continue; }

                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var root = doc.RootElement;

                        if (!root.TryGetProperty("word", out var wProp)) { skipped++; continue; }
                        var word = wProp.GetString();
                        if (string.IsNullOrWhiteSpace(word)) { skipped++; continue; }

                        var pos = root.TryGetProperty("pos", out var pProp)
                            ? (pProp.GetString() ?? "unknown")
                            : "unknown";

                        batch.Add(new DictionaryEntry
                        {
                            Word = word!,
                            WordNorm = word!.Trim().ToLowerInvariant(),
                            Pos = pos,
                            Data = root.Clone(),
                            ImportedAt = DateTimeOffset.UtcNow
                        });

                        if (batch.Count >= batchSize)
                        {
                            _context.AddRange(batch);
                            await _context.SaveChangesAsync(ct);
                            imported += batch.Count;

                            batch.Clear();
                            _context.ChangeTracker.Clear();
                        }
                    }
                    catch
                    {
                        skipped++;
                    }
                }

                if (batch.Count > 0)
                {
                    _context.AddRange(batch);
                    await _context.SaveChangesAsync(ct);
                    imported += batch.Count;

                    batch.Clear();
                    _context.ChangeTracker.Clear();
                }

                _context.ChangeTracker.AutoDetectChangesEnabled = true;
                var trackedJob = await _context.ImportJobs.FirstOrDefaultAsync(j => j.Id == job.Id, ct);
                if (trackedJob is not null)
                {
                    trackedJob.Status = "COMPLETED";
                    trackedJob.TotalRead = read;
                    trackedJob.ImportedCount = imported;
                    trackedJob.SkippedCount = skipped;
                    trackedJob.CompletedAt = DateTimeOffset.UtcNow;
                    await _context.SaveChangesAsync(ct);
                }

                return Results.Ok(new { jobId = job.Id, status = "COMPLETED", read, imported, skipped, batchSize, file = file.FileName, gzip = isGz });
            }
            catch (Exception ex)
            {
                _context.ChangeTracker.AutoDetectChangesEnabled = true;
                var trackedJob = await _context.ImportJobs.FirstOrDefaultAsync(j => j.Id == job.Id, CancellationToken.None);
                if (trackedJob is not null)
                {
                    trackedJob.Status = "FAILED";
                    trackedJob.TotalRead = read;
                    trackedJob.ImportedCount = imported;
                    trackedJob.SkippedCount = skipped;
                    trackedJob.ErrorMessage = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                    trackedJob.CompletedAt = DateTimeOffset.UtcNow;
                    await _context.SaveChangesAsync(CancellationToken.None);
                }
                throw;
            }
        }

        public async Task<IResult> ListWordsAdmin(string? q, string? pos, int page, int pageSize, CancellationToken ct)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);

            var query = _context.Dictionary.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var norm = q.Trim().ToLowerInvariant();
                query = query.Where(x => x.WordNorm.StartsWith(norm) || x.WordNorm.Contains(norm));
            }
            if (!string.IsNullOrWhiteSpace(pos))
            {
                var posNorm = pos.Trim();
                query = query.Where(x => x.Pos == posNorm);
            }

            var total = await query.CountAsync(ct);
            var items = await query
                .OrderBy(x => x.WordNorm)
                .ThenBy(x => x.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new AdminWordSummaryDto(x.Id, x.Word, x.WordNorm, x.Pos, x.ImportedAt))
                .ToListAsync(ct);

            return Results.Ok(new AdminWordsPageDto(items, total, page, pageSize));
        }

        public async Task<IResult> GetWordAdmin(long id, CancellationToken ct)
        {
            var entry = await _context.Dictionary.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (entry is null) return Results.NotFound(new { id });

            var doc = DictionaryDoc.FromEntity(entry);
            var dto = await _mapper.ToDetailsDtoAsync(doc, maxSenses: 20, maxExamplesPerSense: 5, ct);
            return Results.Ok(dto);
        }

        public async Task<IResult> CreateWordAdmin(AdminWordUpsertRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req.Word))
                return Results.BadRequest(new { message = "word is required" });

            var entry = new DictionaryEntry
            {
                Word = req.Word.Trim(),
                WordNorm = req.Word.Trim().ToLowerInvariant(),
                Pos = string.IsNullOrWhiteSpace(req.Pos) ? "unknown" : req.Pos.Trim(),
                Data = BuildCanonicalEntryJson(req),
                ImportedAt = DateTimeOffset.UtcNow
            };
            _context.Dictionary.Add(entry);
            await _context.SaveChangesAsync(ct);

            var doc = DictionaryDoc.FromEntity(entry);
            var dto = await _mapper.ToDetailsDtoAsync(doc, maxSenses: 10, maxExamplesPerSense: 5, ct);
            return Results.Created($"/api/dictionary/admin/words/{entry.Id}", dto);
        }

        public async Task<IResult> UpdateWordAdmin(long id, AdminWordUpsertRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req.Word))
                return Results.BadRequest(new { message = "word is required" });

            var entry = await _context.Dictionary.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (entry is null) return Results.NotFound(new { id });

            entry.Word = req.Word.Trim();
            entry.WordNorm = req.Word.Trim().ToLowerInvariant();
            entry.Pos = string.IsNullOrWhiteSpace(req.Pos) ? entry.Pos : req.Pos.Trim();
            entry.Data = BuildCanonicalEntryJson(req);
            entry.ImportedAt = DateTimeOffset.UtcNow;

            await _context.SaveChangesAsync(ct);
            var doc = DictionaryDoc.FromEntity(entry);
            var dto = await _mapper.ToDetailsDtoAsync(doc, maxSenses: 10, maxExamplesPerSense: 5, ct);
            return Results.Ok(dto);
        }

        public async Task<IResult> DeleteWordAdmin(long id, CancellationToken ct)
        {
            var entry = await _context.Dictionary.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (entry is null) return Results.NotFound(new { id });

            _context.Dictionary.Remove(entry);
            await _context.SaveChangesAsync(ct);
            return Results.NoContent();
        }

        public async Task<IResult> ListImportJobsAdmin(int page, int pageSize, CancellationToken ct)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);

            var query = _context.ImportJobs.AsNoTracking();
            var total = await query.CountAsync(ct);
            var items = await query
                .OrderByDescending(j => j.StartedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(j => new DictionaryImportJobDto(
                    j.Id, j.FileName, j.Status, j.TotalRead, j.ImportedCount, j.SkippedCount,
                    j.ErrorMessage, j.CreatedByUserId, j.StartedAt, j.CompletedAt))
                .ToListAsync(ct);

            return Results.Ok(new AdminImportJobsPageDto(items, total, page, pageSize));
        }

        public async Task<IResult> GetImportJobAdmin(Guid jobId, CancellationToken ct)
        {
            var job = await _context.ImportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
            if (job is null) return Results.NotFound(new { jobId });

            return Results.Ok(new DictionaryImportJobDto(
                job.Id, job.FileName, job.Status, job.TotalRead, job.ImportedCount, job.SkippedCount,
                job.ErrorMessage, job.CreatedByUserId, job.StartedAt, job.CompletedAt));
        }

        private static JsonElement BuildCanonicalEntryJson(AdminWordUpsertRequest req)
        {
            if (req.RawData.HasValue && req.RawData.Value.ValueKind == JsonValueKind.Object)
                return req.RawData.Value.Clone();

            var sounds = new List<object>();
            if (!string.IsNullOrWhiteSpace(req.Ipa) || !string.IsNullOrWhiteSpace(req.Mp3Url))
            {
                sounds.Add(new
                {
                    ipa = req.Ipa,
                    mp3_url = req.Mp3Url,
                    tags = new[] { "US" }
                });
            }

            var translations = (req.VietnameseTerms ?? new List<string>())
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => new { code = "vi", lang = "Vietnamese", word = v.Trim() })
                .ToList();

            var examples = (req.Examples ?? new List<string>())
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => new { text = e.Trim() })
                .ToList();

            var senses = new List<object>();
            if (!string.IsNullOrWhiteSpace(req.DefinitionEn))
            {
                senses.Add(new
                {
                    id = "1",
                    glosses = new[] { req.DefinitionEn.Trim() },
                    examples,
                    translations
                });
            }

            return JsonSerializer.SerializeToElement(new
            {
                word = req.Word.Trim(),
                pos = string.IsNullOrWhiteSpace(req.Pos) ? "unknown" : req.Pos.Trim(),
                sounds,
                translations,
                senses
            });
        }
    }
}
