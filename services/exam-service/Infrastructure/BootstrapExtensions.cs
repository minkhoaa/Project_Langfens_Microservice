using Microsoft.AspNetCore.Authorization;
using exam_service.Features.Exams.InternalEndpoint;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Shared.Security.Helper;
using Shared.Security.Roles;
using Shared.Security.Scopes;

namespace Microsoft.Extensions.DependencyInjection;

// Bootstrap extensions (exam-service specific)

public static class ExamBootstrapExtensions
{
    // Authorization policies (exam-service specific)

    public static IServiceCollection AddExamAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, InternalExamAccess>();
        services.AddAuthorization(opts =>
        {
            // No FallbackPolicy: endpoints opt in to auth via .RequireAuthorization(...) or
            // [Authorize] on the endpoint, which lets ServiceDefaults' /health and /alive
            // (mapped with .AllowAnonymous()) bypass the JwtBearer challenge cleanly.

            opts.AddPolicy(InternalExamAccess.Policy, p => p.AddRequirements(new InternalExamAccess.Requirement()));

            opts.AddPolicy(Roles.User,  p => p.RequireRole(Roles.User));
            opts.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));

            opts.AddPolicy(ExamScope.ExamRead, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(ExamScope.ExamRead) || c.User.IsInRole(Roles.User)));
            opts.AddPolicy(ExamScope.ExamManage, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(ExamScope.ExamManage) || c.User.IsInRole(Roles.Admin)));
        });
        return services;
    }

    // Kestrel HTTP + gRPC ports

    public static void ConfigureLangfensKestrel(this WebApplicationBuilder builder, int httpPort = 8080, int grpcPort = 8081)
    {
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.ListenAnyIP(httpPort, lo => lo.Protocols = HttpProtocols.Http1);
            o.ListenAnyIP(grpcPort, lo => lo.Protocols = HttpProtocols.Http2);
        });
    }
}
