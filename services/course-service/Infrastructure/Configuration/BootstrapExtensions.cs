using Shared.Security.Helper;
using Shared.Security.Roles;
using Shared.Security.Scopes;

namespace Microsoft.Extensions.DependencyInjection;

// ── Bootstrap extensions (course-service specific) ──────────────────────────

public static class CourseBootstrapExtensions
{
    // ── Authorization policies (course-service specific) ────────────────────────

    public static IServiceCollection AddCourseAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(Roles.User, p => p.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            options.AddPolicy("LearnerAccess", p => p.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            options.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));

            options.AddPolicy(CourseScope.CourseRead, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(CourseScope.CourseRead)
                || c.User.IsInRole(Roles.User)
                || c.User.IsInRole(Roles.ContentReviewer)
                || c.User.IsInRole(Roles.Admin)));
            options.AddPolicy(CourseScope.CourseEnroll, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(CourseScope.CourseEnroll)
                || c.User.IsInRole(Roles.User)
                || c.User.IsInRole(Roles.ContentReviewer)
                || c.User.IsInRole(Roles.Admin)));
            options.AddPolicy(CourseScope.CourseComplete, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(CourseScope.CourseComplete)
                || c.User.IsInRole(Roles.User)
                || c.User.IsInRole(Roles.ContentReviewer)
                || c.User.IsInRole(Roles.Admin)));
            options.AddPolicy(CourseScope.CourseManage, p => p.RequireAssertion(c =>
                c.User.HasAnyScope(CourseScope.CourseManage) || c.User.IsInRole(Roles.Admin)));
        });
        return services;
    }
}
