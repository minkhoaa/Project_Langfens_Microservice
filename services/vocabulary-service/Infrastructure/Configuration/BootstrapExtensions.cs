using Shared.Security.Helper;
using Shared.Security.Roles;
using Shared.Security.Scopes;

namespace Microsoft.Extensions.DependencyInjection;

// ── Bootstrap extensions (vocabulary-service specific) ──────────────────────

public static class VocabularyBootstrapExtensions
{
    // ── Authorization policies (vocabulary-service specific) ────────────────────

    public static IServiceCollection AddVocabularyAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser().Build();
            options.AddPolicy(Roles.User, p => p.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            options.AddPolicy("LearnerAccess", p => p.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            options.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));

            options.AddPolicy(VocabScope.VocabRead, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(VocabScope.VocabRead)
                || c.User.IsInRole(Roles.User)
                || c.User.IsInRole(Roles.ContentReviewer)
                || c.User.IsInRole(Roles.Admin)));
            options.AddPolicy(VocabScope.VocabManage, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(VocabScope.VocabManage) || c.User.IsInRole(Roles.Admin)));
        });
        return services;
    }
}
