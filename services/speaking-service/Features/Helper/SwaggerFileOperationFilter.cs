using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace speaking_service.Features.Helper;

/// <summary>
/// Prevents Swashbuckle 10.1.7 from throwing 500 when generating OpenAPI schemas
/// for Minimal API endpoints accepting [FromForm] IFormFile / multipart/form-data.
/// </summary>
public sealed class MultipartFormFileOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var formParams = context.ApiDescription.ParameterDescriptions
            .Where(p => p.Source == BindingSource.Form || p.Source == BindingSource.FormFile
                || p.Type == typeof(IFormFile) || p.Type == typeof(IFormFileCollection))
            .ToList();

        if (formParams.Count == 0)
            return;

        // Remove any form parameters that Swashbuckle may have added as query/form duplicates
        if (operation.Parameters is not null)
        {
            var formNames = new HashSet<string>(formParams.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            var toRemove = operation.Parameters.Where(p => p.Name is not null && formNames.Contains(p.Name)).ToList();
            foreach (var p in toRemove)
                operation.Parameters.Remove(p);
        }

        var properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal);

        foreach (var param in formParams)
        {
            var isFile = param.Type == typeof(IFormFile) || param.Type == typeof(IFormFileCollection);
            properties[param.Name] = isFile
                ? new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" }
                : new OpenApiSchema { Type = JsonSchemaType.String };

            if (param.IsRequired)
                required.Add(param.Name);
        }

        operation.RequestBody = new OpenApiRequestBody
        {
            Required = required.Count > 0,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["multipart/form-data"] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Properties = properties,
                        Required = required,
                    },
                },
            },
        };
    }
}
