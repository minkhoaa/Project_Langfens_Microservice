using Shared.Security.Roles;

namespace writing_service.Infrastructure.Configuration;

public static class WritingBootstrapExtensions
{
    public static IServiceCollection AddWritingAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(opts =>
        {
            opts.AddPolicy(Roles.User,  o => o.RequireRole(Roles.User));
            opts.AddPolicy(Roles.Admin, o => o.RequireRole(Roles.Admin));
        });
        return services;
    }
}
