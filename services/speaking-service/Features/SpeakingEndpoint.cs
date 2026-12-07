using Microsoft.AspNetCore.Authentication.JwtBearer;
using speaking_service.Contracts;
using speaking_service.Features.Handler;
using Shared.Security.Roles;

namespace speaking_service.Features;

public static class SpeakingEndpoint
{
    public static IServiceCollection AddSpeakingWebSocketAuthentication(this IServiceCollection services)
    {
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Events.OnMessageReceived = context =>
            {
                var request = context.Request;
                if (request.Path == "/ws/speaking/transcript" && context.HttpContext.WebSockets.IsWebSocketRequest &&
                    !request.Headers.ContainsKey("Authorization") &&
                    request.Query.TryGetValue("access_token", out var token) && token.Count == 1)
                    context.Token = token[0];
                return Task.CompletedTask;
            };
        });
        return services;
    }

    public static void MapSpeakingEndpoint(this IEndpointRouteBuilder route)
    {
        var app = route.MapGroup("/api/speaking");
        app.MapPost("/transcript", WhisperHandler.TranscriptHandler)
            .DisableAntiforgery()
            .RequireAuthorization("LearnerAccess");
        app.MapPost("/grade", SpeakingHandler.SubmitHandler)
            .Accepts<SpeakingSubmitForm>("multipart/form-data")
            .DisableAntiforgery()
            .RequireAuthorization("LearnerAccess");
        app.MapGet("/exams", SpeakingHandler.GetExamListHandler);
        app.MapGet("/exams/{examId:guid}", SpeakingHandler.GetExamHandler);
        app.MapGet("/history", SpeakingHandler.GetHistoryHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/history/{submissionId:guid}", SpeakingHandler.GetHistoryDetailHandler)
            .RequireAuthorization("LearnerAccess");
        app.MapPost("/start/{examId}", SpeakingHandler.StartSpeakingExamHandler)
            .RequireAuthorization("LearnerAccess");
    }

    public static void MapWebsocketSpeaking(this IEndpointRouteBuilder route)
    {
        var app = route.MapGroup("/ws/speaking");
        app.Map("/transcript", WhisperHandler.HandleWebsocketAsync).RequireAuthorization("LearnerAccess");
    }

    public static void MapSpeakingAdminEndpoint(this IEndpointRouteBuilder route)
    {
        var legacy = route.MapGroup("/api/admin/speaking");
        legacy.MapGet("/exams", SpeakingHandler.GetAdminExamsHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        legacy.MapPost("/exams", SpeakingHandler.CreateExamHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        legacy.MapPost("/exams/import", SpeakingHandler.ImportExamsHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        legacy.MapPut("/exams/{examId:guid}", SpeakingHandler.UpdateExamHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        legacy.MapDelete("/exams/{examId:guid}", SpeakingHandler.DeleteExamHandler)
            .RequireAuthorization(Roles.Admin);

        var canonical = route.MapGroup("/api/speaking/admin");
        canonical.MapGet("/exams", SpeakingHandler.GetAdminExamsHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        canonical.MapPost("/exams", SpeakingHandler.CreateExamHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        canonical.MapPost("/exams/import", SpeakingHandler.ImportExamsHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        canonical.MapPut("/exams/{examId:guid}", SpeakingHandler.UpdateExamHandler)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
        canonical.MapDelete("/exams/{examId:guid}", SpeakingHandler.DeleteExamHandler)
            .RequireAuthorization(Roles.Admin);
    }

    public static void MapUploadEndpoint(this IEndpointRouteBuilder route)
    {
        var app = route.MapGroup("/api/upload");
        app.MapPost("/audio", UploadHandler.UploadAudioHandler)
            .DisableAntiforgery()
            .RequireAuthorization("LearnerAccess");
    }
}
