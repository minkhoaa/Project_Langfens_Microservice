using dictionary_service.Features.Handler;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shared.Security.Roles;

namespace dictionary_service.Features
{
    public static class DictionaryEndpoint
    {
        public static void MapDictionaryEndpoint(this IEndpointRouteBuilder router)
        {
            var app = router.MapGroup("/api/dictionary");
            app.MapGet("/suggest", DictionaryHandler.GetSuggestsHandler).AllowAnonymous();
            app.MapGet("/lookup", DictionaryHandler.LookupWordHandler).AllowAnonymous();
            app.MapGet("/details/{id}", DictionaryHandler.GetDetailsHandler).AllowAnonymous();
            app.MapPost("/import", DictionaryHandler.ImportHandler)
               .RequireAuthorization(Roles.Admin)
               .DisableAntiforgery()
               .WithMetadata(new DisableRequestSizeLimitAttribute())
               .Accepts<IFormFile>("multipart/form-data")
               .WithMetadata(new ConsumesAttribute("multipart/form-data"));

            var admin = app.MapGroup("/admin")
                .RequireAuthorization(Roles.Admin);
            admin.MapGet("/words", DictionaryHandler.ListWordsAdminHandler);
            admin.MapGet("/words/{id:long}", DictionaryHandler.GetWordAdminHandler);
            admin.MapPost("/words", DictionaryHandler.CreateWordAdminHandler);
            admin.MapPut("/words/{id:long}", DictionaryHandler.UpdateWordAdminHandler);
            admin.MapDelete("/words/{id:long}", DictionaryHandler.DeleteWordAdminHandler);
            admin.MapGet("/import-jobs", DictionaryHandler.ListImportJobsAdminHandler);
            admin.MapGet("/import-jobs/{id:guid}", DictionaryHandler.GetImportJobAdminHandler);
            admin.MapPost("/import-jobs", DictionaryHandler.ImportHandler)
               .DisableAntiforgery()
               .WithMetadata(new DisableRequestSizeLimitAttribute())
               .Accepts<IFormFile>("multipart/form-data")
               .WithMetadata(new ConsumesAttribute("multipart/form-data"));
        }
    }
}
