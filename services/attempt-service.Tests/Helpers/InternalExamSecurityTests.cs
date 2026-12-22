using System.Net;
using System.Net.Http.Headers;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Shared.Grpc.ExamInternal;
using Shared.Security.Roles;
using Xunit;

namespace attempt_service.Tests.Helpers;

public class InternalExamSecurityTests
{
    public static IEnumerable<object?[]> AccessCases()
    {
        foreach (var showAnswers in new[] { false, true })
        {
            yield return [null, null, ExamServiceTestHost.Key, showAnswers, false];
            yield return [Roles.User, null, ExamServiceTestHost.Key, showAnswers, false];
            yield return [Roles.User, "wrong", ExamServiceTestHost.Key, showAnswers, false];
            yield return [null, "wrong", ExamServiceTestHost.Key, showAnswers, false];
            yield return [null, ExamServiceTestHost.Key, ExamServiceTestHost.Key, showAnswers, true];
            yield return [Roles.User, ExamServiceTestHost.Key, ExamServiceTestHost.Key, showAnswers, true];
            yield return [Roles.Admin, null, ExamServiceTestHost.Key, showAnswers, true];
            yield return [null, ExamServiceTestHost.Key, null, showAnswers, false];
            yield return [null, " ", " ", showAnswers, false];
            yield return [Roles.User, null, null, showAnswers, false];
            yield return [Roles.Admin, null, null, showAnswers, true];
        }
    }

    [Theory]
    [MemberData(nameof(AccessCases))]
    public async Task Http_requires_configured_key_or_Admin_even_without_answers(
        string? role, string? suppliedKey, string? configuredKey, bool showAnswers, bool allowed)
    {
        await using var host = await ExamServiceTestHost.Start(configuredKey);
        if (role != null) host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(role));
        if (suppliedKey != null) host.Http.DefaultRequestHeaders.Add("X-Internal-Key", suppliedKey);
        var response = await host.Http.GetAsync($"/api/internal/exams/{host.ExamId}/delivery?showAnswers={showAnswers}");
        Assert.Equal(allowed ? HttpStatusCode.OK : role == null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden,
            response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        if (allowed)
        {
            Assert.Equal(showAnswers, json.Contains("private-explanation"));
            Assert.Equal(showAnswers, json.Contains("private-model"));
            Assert.Equal(showAnswers, json.Contains("private-blank"));
            Assert.Equal(showAnswers, json.Contains("private-regex"));
            Assert.Equal(showAnswers, json.Contains("private-match"));
            Assert.Equal(showAnswers, json.Contains("private-short"));
        }
        else Assert.DoesNotContain("private-", json);
    }

    [Theory]
    [MemberData(nameof(AccessCases))]
    public async Task Grpc_delivery_and_list_require_configured_key_or_Admin(
        string? role, string? suppliedKey, string? configuredKey, bool showAnswers, bool allowed)
    {
        await using var host = await ExamServiceTestHost.Start(configuredKey);
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = host.App.GetTestServer().CreateHandler() });
        var client = new ExamInternal.ExamInternalClient(channel);
        var headers = new Metadata();
        if (role != null) headers.Add("authorization", $"Bearer {host.Jwt(role)}");
        if (suppliedKey != null) headers.Add("x-internal-key", suppliedKey);
        var request = new GetInternalExamRequest { ExamId = host.ExamId.ToString(), ShowAnswers = showAnswers };
        if (!allowed)
        {
            var error = await Assert.ThrowsAsync<RpcException>(async () => await client.GetInternalExamAsync(request, headers));
            Assert.Equal(role == null ? StatusCode.Unauthenticated : StatusCode.PermissionDenied, error.StatusCode);
            var listError = await Assert.ThrowsAsync<RpcException>(async () => await client.GetExamListAsync(new(), headers));
            Assert.Equal(error.StatusCode, listError.StatusCode);
            return;
        }
        var paper = await client.GetInternalExamAsync(request, headers);
        var question = Assert.Single(Assert.Single(Assert.Single(paper.Sections).QuestionGroups).Questions);
        Assert.Equal(showAnswers ? "private-explanation" : "", question.ExplanationMd);
        Assert.Equal(showAnswers, Assert.Single(question.Options).HasIsCorrect);
        Assert.Equal(showAnswers, question.CompletionAccepts.Count > 0);
        Assert.Equal(showAnswers, question.MatchPairs.Count > 0);
        Assert.Equal(showAnswers, question.OrderCorrects.Count > 0);
        Assert.Equal(showAnswers, question.ShortAnswerAcceptTexts.Count > 0);
        Assert.Equal(showAnswers, question.ShortAnswerAcceptRegex.Count > 0);
        Assert.NotEmpty((await client.GetExamListAsync(new(), headers)).Exams);
    }

    [Fact]
    public async Task Private_learner_exam_is_enforced_across_grpc_delivery_list_http_and_batch_approval()
    {
        await using var host = await ExamServiceTestHost.Start(ExamServiceTestHost.Key);
        var ownerId = Guid.NewGuid();
        var otherLearnerId = Guid.NewGuid();
        var privateExam = ExamServiceTestHost.Paper();
        privateExam.VisibilityScope = "PRIVATE_LEARNER";
        privateExam.OwnerUserId = ownerId;

        var orphanPrivateCandidate = ExamServiceTestHost.Paper(Shared.ExamDto.Contracts.Exam.Enums.ExamStatus.Draft);
        orphanPrivateCandidate.OwnerUserId = null;

        using (var scope = host.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<exam_service.Infrastructure.Persistence.ExamDbContext>();
            db.Exams.AddRange(privateExam, orphanPrivateCandidate);
            await db.SaveChangesAsync();
        }

        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = host.App.GetTestServer().CreateHandler() });
        var client = new ExamInternal.ExamInternalClient(channel);
        var keyHeaders = new Metadata { { "x-internal-key", ExamServiceTestHost.Key } };
        var adminHeaders = new Metadata { { "authorization", $"Bearer {host.Jwt(Roles.Admin)}" } };

        // 1. gRPC GetInternalExam fails closed without requesterUserId or with wrong learner
        var missingRequesterErr = await Assert.ThrowsAsync<RpcException>(async () =>
            await client.GetInternalExamAsync(new GetInternalExamRequest { ExamId = privateExam.Id.ToString(), ShowAnswers = true }, keyHeaders));
        Assert.Equal(StatusCode.PermissionDenied, missingRequesterErr.StatusCode);

        var wrongLearnerErr = await Assert.ThrowsAsync<RpcException>(async () =>
            await client.GetInternalExamAsync(new GetInternalExamRequest
            {
                ExamId = privateExam.Id.ToString(),
                ShowAnswers = true,
                RequesterUserId = otherLearnerId.ToString()
            }, keyHeaders));
        Assert.Equal(StatusCode.PermissionDenied, wrongLearnerErr.StatusCode);

        // 2. Owner and Admin are allowed
        var ownerPaper = await client.GetInternalExamAsync(new GetInternalExamRequest
        {
            ExamId = privateExam.Id.ToString(),
            ShowAnswers = true,
            RequesterUserId = ownerId.ToString()
        }, keyHeaders);
        Assert.Equal(privateExam.Id.ToString(), ownerPaper.Id);

        var adminPaper = await client.GetInternalExamAsync(new GetInternalExamRequest
        {
            ExamId = privateExam.Id.ToString(),
            ShowAnswers = true
        }, adminHeaders);
        Assert.Equal(privateExam.Id.ToString(), adminPaper.Id);

        // 3. gRPC GetExamList hides PRIVATE_LEARNER from other learners and anonymous internal callers, includes for owner & admin
        var anonList = await client.GetExamListAsync(new GetExamListRequest(), keyHeaders);
        Assert.DoesNotContain(anonList.Exams, e => e.Id == privateExam.Id.ToString());

        var otherList = await client.GetExamListAsync(new GetExamListRequest { RequesterUserId = otherLearnerId.ToString() }, keyHeaders);
        Assert.DoesNotContain(otherList.Exams, e => e.Id == privateExam.Id.ToString());

        var ownerList = await client.GetExamListAsync(new GetExamListRequest { RequesterUserId = ownerId.ToString() }, keyHeaders);
        Assert.Contains(ownerList.Exams, e => e.Id == privateExam.Id.ToString());

        var adminList = await client.GetExamListAsync(new GetExamListRequest(), adminHeaders);
        Assert.Contains(adminList.Exams, e => e.Id == privateExam.Id.ToString());

        // 4. Internal HTTP delivery enforces the exact same owner check
        using var reqDenied = new HttpRequestMessage(HttpMethod.Get,
            $"/api/internal/exams/{privateExam.Id}/delivery?showAnswers=true&requesterUserId={otherLearnerId}");
        reqDenied.Headers.Add("X-Internal-Key", ExamServiceTestHost.Key);
        var respDenied = await host.Http.SendAsync(reqDenied);
        Assert.Equal(HttpStatusCode.Forbidden, respDenied.StatusCode);

        using var reqAllowed = new HttpRequestMessage(HttpMethod.Get,
            $"/api/internal/exams/{privateExam.Id}/delivery?showAnswers=true&requesterUserId={ownerId}");
        reqAllowed.Headers.Add("X-Internal-Key", ExamServiceTestHost.Key);
        var respAllowed = await host.Http.SendAsync(reqAllowed);
        Assert.Equal(HttpStatusCode.OK, respAllowed.StatusCode);

        // 5. Batch approval rejects PRIVATE_LEARNER when OwnerUserId is missing
        using var batchReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/exam/micro-bank/batch-approve");
        batchReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.Admin));
        batchReq.Content = new StringContent(
            System.Text.Json.JsonSerializer.Serialize(new
            {
                examIds = new[] { orphanPrivateCandidate.Id },
                visibilityScope = "PRIVATE_LEARNER"
            }),
            System.Text.Encoding.UTF8,
            "application/json");
        var batchResp = await host.Http.SendAsync(batchReq);
        Assert.Equal(HttpStatusCode.BadRequest, batchResp.StatusCode);
    }
}
