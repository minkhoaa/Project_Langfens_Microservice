using course_service.Contracts;
using course_service.Domains.Entities;
using course_service.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Course.Enums;

namespace course_service.Features.AdminEndpoint
{

    public interface IAdminEndpointService
    {
        public Task<IResult> CreateCourse(CreateCourseRequest request, CancellationToken token);
        public Task<IResult> UpdateCourse(UpdateCourseRequest request, Guid courseId , CancellationToken token);
        public Task<IResult> DeleteCourse(Guid courseId, CancellationToken token);
        public Task<IResult> AddLesson(CreateLessonRequest request, Guid courseId, CancellationToken token);
        public Task<IResult> UpdateLesson(UpdateLessonRequest request, Guid lessonId, CancellationToken token);
        public Task<IResult> DeleteLesson(Guid lessonId, CancellationToken token);
    }
    public class AdminEndpointService(CourseDbContext context, ILogger<AdminEndpointService> logger) : IAdminEndpointService
    {
        // ponytail: seeded courses use "IELTS"; allow it alongside CourseCategories without editing shared contracts
        private static bool IsAllowedCategory(string category) =>
            CourseCategories.IsValid(category) || string.Equals(category, "IELTS", StringComparison.Ordinal);

        public async Task<IResult> CreateCourse(CreateCourseRequest request, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(request.Slug))
                return Results.BadRequest(new ApiResultDto(false, "Slug is missing", null!));
            if (string.IsNullOrWhiteSpace(request.Title))
                return Results.BadRequest(new ApiResultDto(false, "Title is missing", null!));

            var existed = await context.Courses.AsNoTracking()
                            .AnyAsync(x => x.Slug == request.Slug, token);
            if (existed)
                return Results.Conflict(new ApiResultDto(false, "Slug already exists", null!));
            if (request.Category != null && !IsAllowedCategory(request.Category))
                return Results.BadRequest(new ApiResultDto(false, "Category is invalid", null!));
            if (request.Level != null && !CourseLevel.IsValid(request.Level))
                return Results.BadRequest(new ApiResultDto(false, "Level is invalid", null!));
            if (request.Status != null && !CourseStatus.IsValid(request.Status))
                return Results.BadRequest(new ApiResultDto(false, "Status is invalid", null!));
           
            var now = DateTime.UtcNow;
            var newCourse = new Course
            {
                Id = Guid.NewGuid(),
                Slug = request.Slug,
                Title = request.Title,
                DescriptionMd = request.DescriptionMd,
                Category = request.Category,
                Level = request.Level,
                Status = request.Status ?? CourseStatus.Draft,
                CreatedAt = now,
                UpdatedAt = now
            };
            context.Courses.Add(newCourse);
            await context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Created successfully", newCourse));
        }

        public async Task<IResult> UpdateCourse(UpdateCourseRequest request, Guid courseId, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(request.Slug))
                return Results.BadRequest(new ApiResultDto(false, "Slug is missing", null!));
            if (string.IsNullOrWhiteSpace(request.Title))
                return Results.BadRequest(new ApiResultDto(false, "Title is missing", null!));

            var existed = await context.Courses.AsNoTracking()
                .AnyAsync(x => x.Slug == request.Slug && x.Id != courseId, token);
            if (existed)
                return Results.Conflict(new ApiResultDto(false, "Slug already exists", null!));
            var existedCourse = await context.Courses
                .FirstOrDefaultAsync(a => a.Id == courseId, token);
            if (existedCourse == null)
                return Results.NotFound(new ApiResultDto(false, "Course not found", null!));
            if (request.Category != null
                && !IsAllowedCategory(request.Category)
                && !string.Equals(request.Category, existedCourse.Category, StringComparison.Ordinal))
                return Results.BadRequest(new ApiResultDto(false, "Category is invalid", null!));
            if (request.Level != null && !CourseLevel.IsValid(request.Level))
                return Results.BadRequest(new ApiResultDto(false, "Level is invalid", null!));
            if (request.Status != null && !CourseStatus.IsValid(request.Status))
                return Results.BadRequest(new ApiResultDto(false, "Status is invalid", null!));
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            try
            {
                existedCourse.Slug = request.Slug;
                existedCourse.Category = request.Category;
                existedCourse.DescriptionMd = request.DescriptionMd;
                existedCourse.Title = request.Title;
                existedCourse.Level = request.Level;
                existedCourse.Status = request.Status ?? existedCourse.Status;
                existedCourse.UpdatedAt = DateTime.UtcNow;
                context.Courses.Update(existedCourse);
                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return Results.Ok(new ApiResultDto(true, $"Updated {courseId} successfully",
                    new CourseUpdateDto(
                        existedCourse.Id,
                        existedCourse.Slug,
                        existedCourse.Title,
                        existedCourse.DescriptionMd,
                        existedCourse.Category,
                        existedCourse.Level,
                        existedCourse.Status,
                        existedCourse.UpdatedAt
                        )));
            }
            catch (Exception e)
            {
                await transaction.RollbackAsync(token);
                logger.LogError(e, "Failed to update course {CourseId}", courseId);
                return Results.BadRequest(new ApiResultDto(false, "Failed to update course", null!));
            }
        }

        public async Task<IResult> DeleteCourse(Guid courseId, CancellationToken token)
        {
            try
            {
                var affectedRows = await context.Courses
                    .Where(x => x.Id == courseId)
                    .ExecuteDeleteAsync(token);
                return Results.Ok(new ApiResultDto(true, $"Deleted {affectedRows} row(s)", null!));
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to delete course {CourseId}", courseId);
                return Results.BadRequest(new ApiResultDto(false, "Failed to delete course", null!));
            }
        }

        public async Task<IResult> AddLesson(CreateLessonRequest request, Guid courseId, CancellationToken token)
        {
            if (string.IsNullOrEmpty(request.Title))
                return Results.BadRequest(new ApiResultDto(false, "Title is missing", null!));
            var course = await context.Courses.Include(course => course.Lessons)
                .FirstOrDefaultAsync(x => x.Id == courseId, token);
            if (course == null)
                return Results.BadRequest(new ApiResultDto(false, "Course not found", null!));
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            try
            {
                var maxIndex = await context.Lessons.AsNoTracking()
                    .Where(l => l.CourseId == courseId)
                    .Select(l => (int?)l.Idx)
                    .MaxAsync(token) ?? 0;
                int insertIdx;
                if (!request.Idx.HasValue) insertIdx = maxIndex + 1;
                else if (request.Idx.Value <= 0) insertIdx = 1;
                else if (request.Idx.Value > maxIndex + 1) insertIdx = maxIndex + 1;
                else insertIdx = request.Idx.Value;

                if (insertIdx <= maxIndex)
                {
                    await context.Lessons
                        .Where(x => x.CourseId == courseId && x.Idx >= insertIdx)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.Idx, a => a.Idx + 1), token);
                }

                var newLesson = new Lesson
                {
                    Id = Guid.NewGuid(),
                    CourseId = courseId,
                    Title = request.Title,
                    ContentMd = request.ContentMd,
                    DurationMin = request.DurationMin,
                    Idx = insertIdx,
                    QuizExamId = request.QuizExamId
                };

                context.Lessons.Add(newLesson);
                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return Results.Ok(new ApiResultDto(true, "Lesson created successfully",
                    new LessonCreatedDto(newLesson.Id, newLesson.Idx)));
            }
            catch (Exception e)
            {
                await transaction.RollbackAsync(token);
                logger.LogError(e, "Failed to create lesson for course {CourseId}", courseId);
                return Results.Problem("Failed to create lesson",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }

        public async Task<IResult> UpdateLesson(UpdateLessonRequest request, Guid lessonId, CancellationToken token)
        {
            var existedLesson = await context.Lessons
                .FirstOrDefaultAsync(x => x.Id == lessonId, token);
            if (existedLesson == null)
                return Results.NotFound(new ApiResultDto(false, "Lesson not found", null!));
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            try
            {
                if (!string.IsNullOrWhiteSpace(request.Title))
                    existedLesson.Title = request.Title.Trim();
                existedLesson.ContentMd = request.ContentMd;
                existedLesson.DurationMin = request.DurationMin;
                existedLesson.QuizExamId = request.QuizExamId;

                if (request.Idx.HasValue)
                {
                    var targetIdx = Math.Max(1, request.Idx.Value);
                    if (targetIdx != existedLesson.Idx)
                    {
                        var siblings = await context.Lessons
                            .Where(x => x.CourseId == existedLesson.CourseId)
                            .OrderBy(x => x.Idx)
                            .ToListAsync(token);
                        if (siblings.Any(x => x.Id != lessonId && x.Idx == targetIdx))
                        {
                            // ponytail: temp negative idx avoids unique (CourseId, Idx) collisions in PostgreSQL
                            siblings.RemoveAll(x => x.Id == lessonId);
                            siblings.Insert(Math.Clamp(targetIdx - 1, 0, siblings.Count), existedLesson);
                            for (var i = 0; i < siblings.Count; i++)
                                siblings[i].Idx = -(i + 1);
                            await context.SaveChangesAsync(token);
                            for (var i = 0; i < siblings.Count; i++)
                                siblings[i].Idx = i + 1;
                        }
                        else
                        {
                            existedLesson.Idx = targetIdx;
                        }
                    }
                }

                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return Results.Ok(new ApiResultDto(true, "Lesson updated successfully",
                    new LessonCreatedDto(existedLesson.Id, existedLesson.Idx)));
            }
            catch (Exception e)
            {
                await transaction.RollbackAsync(token);
                logger.LogError(e, "Failed to update lesson {LessonId}", lessonId);
                return Results.Problem("Failed to update lesson",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }

        public async Task<IResult> DeleteLesson(Guid lessonId, CancellationToken token)
        {
            try
            {
                var affectedRows = await context.Lessons
                    .Where(x => x.Id == lessonId)
                    .ExecuteDeleteAsync(token);
                if (affectedRows == 0)
                    return Results.NotFound(new ApiResultDto(false, "Lesson not found", null!));
                return Results.Ok(new ApiResultDto(true, $"Deleted {affectedRows} lesson(s)", null!));
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to delete lesson {LessonId}", lessonId);
                return Results.Problem("Failed to delete lesson",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }
    }
}