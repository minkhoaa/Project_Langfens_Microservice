using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shared.Security.Roles;
using speaking_service.Domains.Entities;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Roleplay;

public static class RoleplayScenarioAdminFeature
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] ValidDifficulties = ["BEGINNER", "INTERMEDIATE", "ADVANCED"];
    private static readonly string[] ValidIeltsParts = ["PART_1", "PART_2", "PART_3", "SITUATIONAL"];

    public static void MapRoleplayScenarioAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/speaking/admin/scenarios")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Admin));
        admin.MapGet("", ListAll);
        admin.MapGet("/{id:guid}", GetById);
        admin.MapPost("", Create);
        admin.MapPut("/{id:guid}", Update);
        admin.MapDelete("/{id:guid}", Delete);

        // Active CMS scenarios for ai-service and learner catalog
        app.MapGet("/api/speaking/roleplay/scenarios", ListActive).AllowAnonymous();
    }

    private static async Task<IResult> ListAll(SpeakingDbContext db, CancellationToken ct)
    {
        var rows = await db.RoleplayScenarios.AsNoTracking()
            .OrderBy(s => s.Difficulty).ThenBy(s => s.Title).ThenBy(s => s.Slug)
            .ToListAsync(ct);
        return Results.Ok(new { scenarios = rows.Select(ToDto), total = rows.Count });
    }

    private static async Task<IResult> ListActive(SpeakingDbContext db, CancellationToken ct)
    {
        var rows = await db.RoleplayScenarios.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Difficulty).ThenBy(s => s.Title).ThenBy(s => s.Slug)
            .ToListAsync(ct);
        return Results.Ok(new { scenarios = rows.Select(ToDto), total = rows.Count });
    }

    private static async Task<IResult> GetById(Guid id, SpeakingDbContext db, CancellationToken ct)
    {
        var row = await db.RoleplayScenarios.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
        return row is null ? Results.NotFound() : Results.Ok(ToDto(row));
    }

    private static async Task<IResult> Create(ScenarioUpsertInput input, SpeakingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!ValidateInput(input, out var error))
            return Results.BadRequest(error);

        var slug = input.Slug.Trim().ToLowerInvariant();
        if (await db.RoleplayScenarios.AnyAsync(s => s.Slug == slug, ct))
            return Results.Conflict($"Scenario with slug '{slug}' already exists.");

        var now = clock.GetUtcNow();
        var row = new RoleplayScenario
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Title = input.Title.Trim(),
            Difficulty = input.Difficulty.Trim().ToUpperInvariant(),
            IeltsPart = input.IeltsPart.Trim().ToUpperInvariant(),
            Context = input.Context.Trim(),
            UserRole = input.UserRole.Trim(),
            AgentRole = input.AgentRole.Trim(),
            OpeningPrompt = input.OpeningPrompt.Trim(),
            TargetVocabularyJson = JsonSerializer.Serialize(input.TargetVocabulary ?? [], Json),
            TargetGrammarJson = JsonSerializer.Serialize(input.TargetGrammar ?? [], Json),
            SuggestedTopicsJson = JsonSerializer.Serialize(input.SuggestedTopics ?? [], Json),
            DurationMin = input.DurationMin,
            TurnCountTarget = input.TurnCountTarget,
            IsActive = input.IsActive ?? true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.RoleplayScenarios.Add(row);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/speaking/admin/scenarios/{row.Id}", ToDto(row));
    }

    private static async Task<IResult> Update(Guid id, ScenarioUpsertInput input, SpeakingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!ValidateInput(input, out var error))
            return Results.BadRequest(error);

        var row = await db.RoleplayScenarios.SingleOrDefaultAsync(s => s.Id == id, ct);
        if (row is null)
            return Results.NotFound();

        var slug = input.Slug.Trim().ToLowerInvariant();
        if (!string.Equals(row.Slug, slug, StringComparison.OrdinalIgnoreCase) &&
            await db.RoleplayScenarios.AnyAsync(s => s.Slug == slug && s.Id != id, ct))
            return Results.Conflict($"Scenario with slug '{slug}' already exists.");

        row.Slug = slug;
        row.Title = input.Title.Trim();
        row.Difficulty = input.Difficulty.Trim().ToUpperInvariant();
        row.IeltsPart = input.IeltsPart.Trim().ToUpperInvariant();
        row.Context = input.Context.Trim();
        row.UserRole = input.UserRole.Trim();
        row.AgentRole = input.AgentRole.Trim();
        row.OpeningPrompt = input.OpeningPrompt.Trim();
        row.TargetVocabularyJson = JsonSerializer.Serialize(input.TargetVocabulary ?? [], Json);
        row.TargetGrammarJson = JsonSerializer.Serialize(input.TargetGrammar ?? [], Json);
        row.SuggestedTopicsJson = JsonSerializer.Serialize(input.SuggestedTopics ?? [], Json);
        row.DurationMin = input.DurationMin;
        row.TurnCountTarget = input.TurnCountTarget;
        if (input.IsActive.HasValue)
            row.IsActive = input.IsActive.Value;
        row.UpdatedAt = clock.GetUtcNow();

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(row));
    }

    private static async Task<IResult> Delete(Guid id, SpeakingDbContext db, CancellationToken ct)
    {
        var row = await db.RoleplayScenarios.SingleOrDefaultAsync(s => s.Id == id, ct);
        if (row is null)
            return Results.NotFound();

        db.RoleplayScenarios.Remove(row);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static object ToDto(RoleplayScenario s) => new
    {
        id = s.Id.ToString(),
        slug = s.Slug,
        title = s.Title,
        difficulty = s.Difficulty,
        ielts_part = s.IeltsPart,
        context = s.Context,
        user_role = s.UserRole,
        agent_role = s.AgentRole,
        opening_prompt = s.OpeningPrompt,
        target_vocabulary = ParseStringArray(s.TargetVocabularyJson),
        target_grammar = ParseStringArray(s.TargetGrammarJson),
        suggested_topics = ParseStringArray(s.SuggestedTopicsJson),
        duration_min = s.DurationMin,
        turn_count_target = s.TurnCountTarget,
        is_active = s.IsActive,
        created_at = s.CreatedAt,
        updated_at = s.UpdatedAt,
    };

    private static string[] ParseStringArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<string[]>(json, Json) ?? []; }
        catch { return []; }
    }

    private static bool ValidateInput(ScenarioUpsertInput input, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(input.Slug) || input.Slug.Length > 128)
            error = "Valid slug (1..128 chars) is required.";
        else if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 256)
            error = "Valid title (1..256 chars) is required.";
        else if (!ValidDifficulties.Contains((input.Difficulty ?? "").Trim().ToUpperInvariant()))
            error = "Difficulty must be BEGINNER, INTERMEDIATE, or ADVANCED.";
        else if (!ValidIeltsParts.Contains((input.IeltsPart ?? "").Trim().ToUpperInvariant()))
            error = "IeltsPart must be PART_1, PART_2, PART_3, or SITUATIONAL.";
        else if (string.IsNullOrWhiteSpace(input.Context) || string.IsNullOrWhiteSpace(input.UserRole) ||
                 string.IsNullOrWhiteSpace(input.AgentRole) || string.IsNullOrWhiteSpace(input.OpeningPrompt))
            error = "Context, UserRole, AgentRole, and OpeningPrompt are required.";
        else if (input.DurationMin is < 1 or > 60 || input.TurnCountTarget is < 1 or > 50)
            error = "DurationMin (1..60) and TurnCountTarget (1..50) must be within valid bounds.";
        return error.Length == 0;
    }

    public sealed record ScenarioUpsertInput(
        string Slug,
        string Title,
        string Difficulty,
        string IeltsPart,
        string Context,
        string UserRole,
        string AgentRole,
        string OpeningPrompt,
        string[]? TargetVocabulary = null,
        string[]? TargetGrammar = null,
        string[]? SuggestedTopics = null,
        int DurationMin = 6,
        int TurnCountTarget = 8,
        bool? IsActive = true);
}
