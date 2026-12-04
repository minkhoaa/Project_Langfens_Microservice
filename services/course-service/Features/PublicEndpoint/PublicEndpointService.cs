using course_service.Contracts;
using course_service.Domains.Entities;
using course_service.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Course.Enums;
using Shared.Security.Roles;

namespace course_service.Features.PublicEndpoint
{
    public interface IPublicEndpointService
    {
        public Task<IResult> GetPublicCourseService(
            string? category,
            string? level,
            string? status,
            CancellationToken token,
            int page = 1,
            int pageSize = 20);

        public Task<IResult> GetCourseBySlug(
            string slug,
            CancellationToken token
        );
        public Task<IResult> GetLessonBySlug(
            string slug,
            CancellationToken token
        );
        public Task<IResult> GetLessonById(
            Guid lessonId,
            CancellationToken token
        );

    }
    public class PublicEndpointService(CourseDbContext context, IHttpContextAccessor? httpContextAccessor = null) : IPublicEndpointService
    {
        private bool IsAdmin => httpContextAccessor?.HttpContext?.User.IsInRole(Roles.Admin) == true;

        public async Task<IResult> GetCourseBySlug(string slug, CancellationToken token)
        {
            var isAdmin = IsAdmin;
            var course = await context.Courses.AsNoTracking()
                                .Where(a => a.Slug == slug && (isAdmin || a.Status == CourseStatus.Published))
                                .Select(a => new CourseDetailDto(
                                    a.Id,
                                    a.Slug,
                                    a.Title,
                                    a.DescriptionMd,
                                    a.Category,
                                    a.Level,
                                    a.Status,
                                    a.Lessons.Select(x =>
                                        new LessonItemDto(
                                            x.Id,
                                            x.Idx,
                                            x.Title,
                                            x.DurationMin,
                                            x.QuizExamId
                                        )).ToList()
                                )).ToListAsync(token);
            return Results.Ok(new ApiResultDto(true, "Success", course));
        }

        public async Task<IResult> GetLessonBySlug(string slug, CancellationToken token)
        {
            var isAdmin = IsAdmin;
            var courseId = await context.Courses.AsNoTracking()
                                    .Where(x => x.Slug == slug && (isAdmin || x.Status == CourseStatus.Published))
                                    .Select(x => x.Id)
                                    .FirstOrDefaultAsync(token);
            if (courseId == Guid.Empty)
                return Results.NotFound(new ApiResultDto(false, "Course not found", null!));
            var lesson = await context.Lessons.AsNoTracking()
                                .Where(x => x.CourseId == courseId)
                                .Select(x => new LessonItemDto(x.Id, x.Idx, x.Title, x.DurationMin, x.QuizExamId))
                                .ToListAsync(token);
            return Results.Ok(new ApiResultDto(true, "Success", lesson));
        }

        public async Task<IResult> GetLessonById(Guid lessonId, CancellationToken token)
        {
            var isAdmin = IsAdmin;
            var lesson = await context.Lessons.AsNoTracking()
                .Where(x => x.Id == lessonId && (isAdmin || x.Course.Status == CourseStatus.Published))
                .Select(x => new LessonDetailDto(
                    x.Id, x.Idx, x.Title, x.ContentMd, x.DurationMin, x.QuizExamId, x.CourseId
                ))
                .FirstOrDefaultAsync(token);
            return lesson != null 
                ? Results.Ok(new ApiResultDto(true, "Success", lesson))
                : Results.NotFound(new ApiResultDto(false, "Lesson not found", null!));
        }


        public async Task<IResult> GetPublicCourseService(
            string? category,
            string? level,
            string? status,
            CancellationToken token,
            int page = 1,
            int pageSize = 20)
        {
            IQueryable<Course> courseList = context.Courses.AsNoTracking();

            if (!string.IsNullOrEmpty(category) && CourseCategories.IsValid(category))
                courseList = courseList.Where(x => x.Category == category);
            if (!string.IsNullOrEmpty(level) && CourseLevel.IsValid(level))
                courseList = courseList.Where(x => x.Level == level);

            var effectiveStatus = IsAdmin && !string.IsNullOrEmpty(status) && CourseStatus.IsValid(status)
                ? status
                : CourseStatus.Published;
            courseList = courseList.Where(a => a.Status == effectiveStatus);

            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var items = await courseList
                    .OrderBy(x => x.Title)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new CourseListItemDto(x.Id, x.Slug, x.Title, x.Category, x.Level, x.Status))
                    .ToListAsync(token);
            return Results.Ok(new ApiResultDto(true, "Success", items));

        }
    }
}