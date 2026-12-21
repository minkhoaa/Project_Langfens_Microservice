using dictionary_service.Contracts;
using dictionary_service.Features.Service;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace dictionary_service.Features.Handler
{
    public static class DictionaryHandler
    {
        public static Task<IResult> GetSuggestsHandler(string word, string? pos, CancellationToken token, [FromServices] IDictionaryService service) => service.GetSuggests(word, pos, token);
        public static Task<IResult> GetDetailsHandler([FromRoute] int id, CancellationToken token, [FromServices] IDictionaryService service) => service.GetDetails(id, token);
        public static Task<IResult> LookupWordHandler(string word, CancellationToken token, [FromServices] IDictionaryService service) => service.LookupWord(word, token);
        public static Task<IResult> ImportHandler(IFormFile file, int? maxLines, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.Import(file, maxLines, ct);

        public static Task<IResult> ListWordsAdminHandler(string? q, string? pos, int? page, int? pageSize, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.ListWordsAdmin(q, pos, page ?? 1, pageSize ?? 20, ct);
        public static Task<IResult> GetWordAdminHandler([FromRoute] long id, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.GetWordAdmin(id, ct);
        public static Task<IResult> CreateWordAdminHandler([FromBody] AdminWordUpsertRequest req, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.CreateWordAdmin(req, ct);
        public static Task<IResult> UpdateWordAdminHandler([FromRoute] long id, [FromBody] AdminWordUpsertRequest req, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.UpdateWordAdmin(id, req, ct);
        public static Task<IResult> DeleteWordAdminHandler([FromRoute] long id, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.DeleteWordAdmin(id, ct);
        public static Task<IResult> ListImportJobsAdminHandler(int? page, int? pageSize, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.ListImportJobsAdmin(page ?? 1, pageSize ?? 20, ct);
        public static Task<IResult> GetImportJobAdminHandler([FromRoute] Guid id, CancellationToken ct, [FromServices] IDictionaryService service)
            => service.GetImportJobAdmin(id, ct);
    }
}
