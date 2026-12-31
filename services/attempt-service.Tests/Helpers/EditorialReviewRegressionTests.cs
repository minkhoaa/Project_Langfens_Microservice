using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using exam_service.Infrastructure.Persistence;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.Grpc.ExamInternal;
using Shared.Security.Roles;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class EditorialReviewRegressionTests
{
    private static async Task<string?> ReadRevision(ExamServiceTestHost host, Guid id) =>
        (await host.Http.GetFromJsonAsync<JsonElement>($"/api/admin/exam/{id}/review-status"))
            .GetProperty("currentRevisionSha256").GetString();

    [Fact]
    public async Task C01_OnlyPreviouslyReviewedRevisionCanBeApproved()
    {
        await using var host = await ExamServiceTestHost.Start();
        host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.ContentReviewer));
        var exam = ExamServiceTestHost.Paper(ExamStatus.Draft);
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
        db.Exams.Add(exam);
        await db.SaveChangesAsync();
        var previous = await ReadRevision(host, exam.Id);

        exam.Title = "New content after review";
        await db.SaveChangesAsync();

        var route = $"/api/admin/exam/{exam.Id}/approve";
        using var stale = await host.Http.PostAsJsonAsync(route, new { expectedRevisionSha256 = previous });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Null((await db.Exams.AsNoTracking().SingleAsync(e => e.Id == exam.Id)).ApprovedRevisionSha256);
        Assert.Empty(await db.EditorialAuditLogs.AsNoTracking().Where(a => a.ExamId == exam.Id).ToListAsync());
        using var missing = await host.Http.PostAsJsonAsync(route, new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var current = await ReadRevision(host, exam.Id);
        Assert.NotEqual(previous, current);
        using var fresh = await host.Http.PostAsJsonAsync(route, new { expectedRevisionSha256 = current });
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
        Assert.Equal(current, (await db.Exams.AsNoTracking().SingleAsync(e => e.Id == exam.Id)).ApprovedRevisionSha256);
        Assert.Single(await db.EditorialAuditLogs.AsNoTracking().Where(a => a.ExamId == exam.Id).ToListAsync());
    }

    [Fact]
    public async Task C02_BatchPublicationRequiresAdminAndEveryCurrentApprovedRevision()
    {
        await using var host = await ExamServiceTestHost.Start();
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
        var first = ExamServiceTestHost.Paper(ExamStatus.Draft);
        var second = ExamServiceTestHost.Paper(ExamStatus.Draft);
        db.Exams.AddRange(first, second);
        await db.SaveChangesAsync();

        var path = "/api/admin/exam/micro-bank/batch-approve";
        host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.ContentReviewer));
        using var forbidden = await host.Http.PostAsJsonAsync(path, new { examIds = new[] { first.Id, Guid.NewGuid() }, visibilityScope = "PUBLIC" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.Admin));
        using var mixed = await host.Http.PostAsJsonAsync(path, new { examIds = new[] { first.Id, Guid.NewGuid() }, visibilityScope = "PUBLIC" });
        Assert.Equal(HttpStatusCode.BadRequest, mixed.StatusCode);
        using var unapproved = await host.Http.PostAsJsonAsync(path, new { examIds = new[] { first.Id, second.Id } });
        Assert.Equal(HttpStatusCode.Conflict, unapproved.StatusCode);
        Assert.All(await db.Exams.AsNoTracking().Where(e => e.Id == first.Id || e.Id == second.Id).ToListAsync(),
            e => Assert.Equal(ExamStatus.Draft, e.Status));

        host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.ContentReviewer));
        foreach (var id in new[] { first.Id, second.Id })
        {
            var revision = await ReadRevision(host, id);
            using var approved = await host.Http.PostAsJsonAsync($"/api/admin/exam/{id}/approve", new { expectedRevisionSha256 = revision });
            approved.EnsureSuccessStatusCode();
        }
        host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.Admin));
        // Edit one approved exam after approval using a separate tracked row, retaining the stale hash.
        second.Title = "Post-approval revision";
        await db.SaveChangesAsync();
        using var stale = await host.Http.PostAsJsonAsync(path, new { examIds = new[] { first.Id, second.Id } });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.All(await db.Exams.AsNoTracking().Where(e => e.Id == first.Id || e.Id == second.Id).ToListAsync(),
            e => Assert.Equal(ExamStatus.Draft, e.Status));
        var latest = await ReadRevision(host, second.Id);
        (await host.Http.PostAsJsonAsync($"/api/admin/exam/{second.Id}/approve", new { expectedRevisionSha256 = latest })).EnsureSuccessStatusCode();
        using var published = await host.Http.PostAsJsonAsync(path, new { examIds = new[] { first.Id, second.Id } });
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.All(await db.Exams.AsNoTracking().Where(e => e.Id == first.Id || e.Id == second.Id).ToListAsync(), e =>
        {
            Assert.Equal(ExamStatus.Published, e.Status);
            Assert.Equal("PRE_APPROVED_MICRO_BANK", e.VisibilityScope);
        });
    }

    [Fact]
    public async Task C03_PrivateDeliveryRejectsEmptyOwnerAndRequesterAcrossProtocols()
    {
        await using var host = await ExamServiceTestHost.Start();
        var exam = ExamServiceTestHost.Paper();
        exam.VisibilityScope = "PRIVATE_LEARNER";
        exam.OwnerUserId = Guid.Empty;
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
        db.Exams.Add(exam);
        await db.SaveChangesAsync();

        using var channel = GrpcChannel.ForAddress("http://localhost",
            new GrpcChannelOptions { HttpHandler = host.App.GetTestServer().CreateHandler() });
        var client = new ExamInternal.ExamInternalClient(channel);
        var headers = new Metadata { { "x-internal-key", ExamServiceTestHost.Key } };
        using var denied = new HttpRequestMessage(HttpMethod.Get,
            $"/api/internal/exams/{exam.Id}/delivery?showAnswers=true&requesterUserId={Guid.Empty}");
        denied.Headers.Add("X-Internal-Key", ExamServiceTestHost.Key);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Http.SendAsync(denied)).StatusCode);
        var failure = await Assert.ThrowsAsync<RpcException>(async () =>
            await client.GetInternalExamAsync(new GetInternalExamRequest { ExamId = exam.Id.ToString(), RequesterUserId = Guid.Empty.ToString() }, headers));
        Assert.Equal(StatusCode.PermissionDenied, failure.StatusCode);

        var owner = Guid.NewGuid();
        exam.OwnerUserId = owner;
        await db.SaveChangesAsync();
        using var allowed = new HttpRequestMessage(HttpMethod.Get,
            $"/api/internal/exams/{exam.Id}/delivery?showAnswers=true&requesterUserId={owner}");
        allowed.Headers.Add("X-Internal-Key", ExamServiceTestHost.Key);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.SendAsync(allowed)).StatusCode);
        Assert.Equal(exam.Id.ToString(), (await client.GetInternalExamAsync(
            new GetInternalExamRequest { ExamId = exam.Id.ToString(), RequesterUserId = owner.ToString() }, headers)).Id);
    }
}
