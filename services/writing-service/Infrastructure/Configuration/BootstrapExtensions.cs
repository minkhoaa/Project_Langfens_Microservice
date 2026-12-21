using Shared.Security.Roles;

namespace writing_service.Infrastructure.Configuration;

public static class WritingBootstrapExtensions
{
    public static IServiceCollection AddWritingAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(opts =>
        {
            opts.AddPolicy(Roles.User,  o => o.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            opts.AddPolicy("LearnerAccess", o => o.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            opts.AddPolicy(Roles.Admin, o => o.RequireRole(Roles.Admin));
            opts.AddPolicy("WritingEditorial", o => o.RequireRole(Roles.Admin, Roles.ContentReviewer));
        });
        return services;
    }
}
