using Shared.Security.Roles;

namespace Microsoft.Extensions.DependencyInjection;

// ── Bootstrap extensions (gamification-service specific) ────────────────────

public static class GamificationBootstrapExtensions
{
    // ── Authorization (gamification-service specific) ─────────────────────────

    public static IServiceCollection AddGamificationAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(opts =>
        {
            opts.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser().Build();
            opts.AddPolicy(Roles.User,  p => p.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            opts.AddPolicy("LearnerAccess", p => p.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            opts.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));
        });
        return services;
    }
}
