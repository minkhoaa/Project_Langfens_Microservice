using System.Security.Claims;
using course_service.Contracts;
using course_service.Domains.Entities;
using course_service.Infrastructure;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Course.Enums;
using Shared.PublicContracts.Events;
using Shared.Security.Claims;
using Shared.Security.Roles;

namespace course_service.Features.UserEndpoint
{
    public interface IUserEndpointService
    {
        public Task<IResult> EnrollCourse(
            CancellationToken token,
            Guid courseId,
            Guid userId
        );

        public Task<IResult> CompleteCourse(
            CancellationToken token,
            Guid lessonId,
            Guid userId
        );
        public Task<IResult> GetMyProgress(
            Guid userId,
            CancellationToken token
        );
    }
    public class UserEndpointService(
        CourseDbContext context,
        IPublishEndpoint publishEndpoint,
        IHttpContextAccessor? httpContextAccessor = null) : IUserEndpointService
    {
        private bool IsAuthorizedForUser(Guid targetUserId)
        {
            var principal = httpContextAccessor?.HttpContext?.User;
            if (principal?.Identity?.IsAuthenticated != true)
                return false;

            if (principal.IsInRole(Roles.Admin))
                return true;

            var sub = principal.FindFirstValue(CustomClaims.Sub)
                ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(sub, out var currentUserId) && currentUserId == targetUserId;
        }

        public async Task<IResult> CompleteCourse(CancellationToken token, Guid lessonId, Guid userId)
        {
            if (!IsAuthorizedForUser(userId))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var lesson = await context.Lessons.AsNoTracking()
                            .Where(x => x.Id == lessonId)
                            .Select(x => new { x.Id, x.CourseId })
                            .FirstOrDefaultAsync(token);
            if (lesson is null)
                return Results.NotFound(new ApiResultDto(false, "Lesson not found", null!));
            var enrolled = await context.Enrollments.AsNoTracking()
                .AnyAsync(x => x.UserId == userId
                               && x.CourseId == lesson.CourseId
                               && x.Status == EnrollmentStatus.Active, token
                            );
            if (!enrolled)
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            var existed = await context.LessonCompletions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == userId && x.LessonId == lessonId, token);
            if (existed != null)
                return Results.Ok(new ApiResultDto(true, "Success",
                    new CompleteResponse(existed.Id, existed.CompletedAt)));
            var record = new LessonCompletion
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                LessonId = lessonId,
                CompletedAt = DateTime.UtcNow,
            };
            context.LessonCompletions.Add(record);

            // Publish gamification event (staged in EF Core Outbox atomically with LessonCompletion)
            await publishEndpoint.Publish(new LessonCompletedEvent(
                userId,
                lessonId,
                lesson.CourseId
            ), token);

            await context.SaveChangesAsync(token);
            
            return Results.Ok(new ApiResultDto(true, "Success",
                new CompleteResponse(record.Id, record.CompletedAt)));
        }
        public async Task<IResult> GetMyProgress(Guid userId, CancellationToken token)
        {
            if (!IsAuthorizedForUser(userId))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var existedEnrollmentIds = await context.Enrollments.AsNoTracking()
                                .Where(x => x.UserId == userId && x.Status == EnrollmentStatus.Active)
                                .Select(x => x.CourseId)
                                .Distinct()
                                .ToListAsync(token);
            if (existedEnrollmentIds.Count <= 0)
                return Results.Ok(new ApiResultDto(true, "Ok",
                    new MyProgressDto([])
                ));
            var courseInfo = await context.Courses.AsNoTracking()
                                .Where(x => existedEnrollmentIds.Contains(x.Id))
                                .Select(x => new { x.Id, x.Slug, x.Title })
                                .ToListAsync(token);
            var lessonPerCourse = await context.Lessons.AsNoTracking()
                .Where(x => existedEnrollmentIds.Contains(x.CourseId))
                .GroupBy(x => x.CourseId)
                .Select(x => new
                {
                    CourseId = x.Key,
                    Total = x.Count()
                })
                .ToListAsync(token);
            // Completed lessons per course
            var completedLessons = await context.LessonCompletions
                .AsNoTracking()
                .Where(x => x.UserId == userId)
                .Join(context.Lessons.AsNoTracking(),
                    comp => comp.LessonId,
                    les => les.Id,
                    (comp, les) => new { les.CourseId, comp.LessonId })
                .Where(x => existedEnrollmentIds.Contains(x.CourseId))
                .ToListAsync(token);
            var totalMap = lessonPerCourse.ToDictionary(x => x.CourseId, x => x.Total);
            var completedIdsMap = completedLessons
                .GroupBy(x => x.CourseId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(x => x.LessonId).Distinct().ToList());

            var items = courseInfo.Select(x =>
            {
                totalMap.TryGetValue(x.Id, out var total);
                var completedIds = completedIdsMap.TryGetValue(x.Id, out var ids) ? ids : Array.Empty<Guid>();
                var done = completedIds.Count;
                var percent = total == 0 ? 0 : Math.Round(done * 100.0 / total, 2);
                return new CourseProgressItem(x.Id, x.Slug, x.Title, total, done, percent, completedIds);
            })
            .OrderBy(x => x.Title)
            .ToList();
            return Results.Ok(new ApiResultDto(true, "Success", new MyProgressDto(items)));
        }

        public async Task<IResult> EnrollCourse(
                                CancellationToken token,
                                Guid courseId,
                                Guid userId
                                )
        {
            if (!IsAuthorizedForUser(userId))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var existedCourse = await context.Courses.AsNoTracking()
                            .AnyAsync(x => x.Id == courseId, token);
            if (!existedCourse)
                return Results.NotFound(new ApiResultDto(false, "Course not found", null!));
            var enrollment = await context.Enrollments
                            .FirstOrDefaultAsync(x => x.UserId == userId && x.CourseId == courseId, token);
            if (enrollment is null)
            {
                enrollment = new Enrollment
                {
                    Id = Guid.NewGuid(),
                    CourseId = courseId,
                    EnrolledAt = DateTime.UtcNow,
                    UserId = userId,
                    Status = EnrollmentStatus.Active,
                };
                context.Enrollments.Add(enrollment);
            }
            else
            {
                if (enrollment.Status != EnrollmentStatus.Active)
                    enrollment.Status = EnrollmentStatus.Active;
            }
            try
            {
                await context.SaveChangesAsync(token);
            }
            catch (DbUpdateException)
            {
                var again = await context.Enrollments.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.UserId == userId && x.CourseId == courseId, token);
                if (again is not null)
                    return Results.Ok(new
                        ApiResultDto(true, "Success", new EnrollResponse(again.Id, again.Status)));
            }
            return Results.Ok(new ApiResultDto(true, "Enroll successfully",
                new EnrollResponse(enrollment.Id, enrollment.Status)));
        }


    }
}
