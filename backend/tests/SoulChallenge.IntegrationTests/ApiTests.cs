using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using SoulChallenge.API;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.IntegrationTests;

public sealed class ApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task HomepageEnrollmentStartsFirstQuestionAndRecoversConcurrentRetries()
    {
        using var visitor = api.Client();
        var input = new EnrollmentInput("  Self-start QA " + Guid.NewGuid().ToString("N")[..8] + "  ",
            Secrets.Generate(), Consent(false, false), 90);
        await Expect(visitor.PostAsJsonAsync("participant/enroll", input with { Consent = null }, Store.Json), HttpStatusCode.BadRequest);
        await Expect(visitor.PostAsJsonAsync("participant/enroll", input with { ParticipantName = " " }, Store.Json), HttpStatusCode.BadRequest);
        await Expect(visitor.PostAsJsonAsync("participant/enroll", input with { AccommodationSeconds = 181 }, Store.Json), HttpStatusCode.BadRequest);
        var joined = await Task.WhenAll(
            Data(visitor.PostAsJsonAsync("participant/enroll", input, Store.Json)),
            Data(visitor.PostAsJsonAsync("participant/enroll", input, Store.Json)));
        var id = joined[0].GetProperty("id").GetGuid();
        var token = joined[0].GetProperty("token").GetString();
        api.Track(id);
        Assert.Equal(id, joined[1].GetProperty("id").GetGuid());
        Assert.Equal(token, joined[1].GetProperty("token").GetString());
        await Expect(visitor.GetAsync("participant/question"), HttpStatusCode.Unauthorized);

        using var participant = api.Client();
        participant.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var state = await Data(participant.GetAsync("participant/session"));
        Assert.Equal(input.ParticipantName.Trim(), state.GetProperty("participantName").GetString());
        Assert.Equal("InProgress", state.GetProperty("status").GetString());
        Assert.Equal("3.0.0", state.GetProperty("bankVersion").GetString());
        Assert.Equal(30, state.GetProperty("questionCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, state.GetProperty("quickReflection").ValueKind);
        Assert.False(state.GetProperty("consent").GetProperty("live").GetBoolean());
        Assert.False(state.GetProperty("consent").GetProperty("ai").GetBoolean());
        var first = state.GetProperty("question");
        Assert.InRange((first.GetProperty("deadline").GetDateTimeOffset() - first.GetProperty("presentedAt").GetDateTimeOffset()).TotalSeconds, 90, 120);
        Assert.Equal(1, first.GetProperty("position").GetInt32());
        var next = await Data(participant.PostAsJsonAsync("participant/answer", new { questionId = first.GetProperty("id"), optionIds = Selected(first) }));
        Assert.Equal(2, next.GetProperty("question").GetProperty("position").GetInt32());

        using var admin = await api.Admin();
        var live = await Data(admin.GetAsync($"admin/challenges/{id}/live"));
        Assert.Empty(live.GetProperty("answers").EnumerateArray());
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        Assert.Equal(1, await db.Consents.CountAsync(x => x.ChallengeId == id));
        Assert.Equal(1, await db.Challenges.CountAsync(x => x.ParticipantName == input.ParticipantName.Trim()));

        for (var position = 2; position <= 30; position++)
        {
            var question = next.GetProperty("question");
            next = await Data(participant.PostAsJsonAsync("participant/answer", new { questionId = question.GetProperty("id"), optionIds = Selected(question) }));
        }
        var submitted = await Data(participant.PostAsync("participant/submit", null));
        Assert.Equal(JsonValueKind.Null, submitted.GetProperty("quickReflection").ValueKind);
        await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        var report = await api.Report(admin, id);
        Assert.Equal(30, report.GetProperty("report").GetProperty("content").GetProperty("answered").GetInt32());
        var deleted = await Data(participant.PostAsync("participant/deletion-request", null));
        Assert.Equal(JsonValueKind.Null, deleted.GetProperty("quickReflection").ValueKind);
    }

    [Fact]
    public async Task V3BilingualResultsRequireTheApprovedImmutableRevision()
    {
        using var admin = await api.Admin();
        var created = await Data(admin.PostAsJsonAsync("admin/challenges", new { participantName = "Synthetic V3 invitation" }));
        Assert.Equal("3.0.0", created.GetProperty("bankVersion").GetString());
        var id = created.GetProperty("id").GetGuid();
        api.Track(id);
        var bank = await Data(admin.GetAsync("admin/questions?bankVersion=3.0.0"));
        Assert.Equal(300, bank.GetProperty("total").GetInt32());
        using var participant = await api.Join(new Uri(created.GetProperty("invitationUrl").GetString()!).Fragment.TrimStart('#'));
        await Data(participant.PostAsJsonAsync("participant/consent", Consent(true, false)));
        var state = await Data(participant.PostAsJsonAsync("participant/start", new { }));
        var original = state.GetProperty("question");
        var questionId = original.GetProperty("id").GetGuid();
        var deadline = original.GetProperty("deadline").GetDateTimeOffset();
        var english = original.GetProperty("text").GetString();
        Assert.NotEqual(english, original.GetProperty("malayalam").GetString());
        Assert.False(original.TryGetProperty("primary", out _));
        Assert.All(original.GetProperty("options").EnumerateArray(), option =>
        {
            Assert.False(option.TryGetProperty("tag", out _));
            Assert.NotEqual(option.GetProperty("text").GetString(), option.GetProperty("malayalam").GetString());
        });
        var switched = await Data(participant.PostAsJsonAsync("participant/language", new { language = "ml", questionId }));
        Assert.Equal("ml", switched.GetProperty("language").GetString());
        Assert.Equal(questionId, switched.GetProperty("question").GetProperty("id").GetGuid());
        Assert.Equal(deadline.AddSeconds(10), switched.GetProperty("question").GetProperty("deadline").GetDateTimeOffset());
        state = await Data(participant.PostAsJsonAsync("participant/language", new { language = "en", questionId }));
        Assert.Equal(deadline.AddSeconds(10), state.GetProperty("question").GetProperty("deadline").GetDateTimeOffset());
        for (var position = 1; position <= 30; position++)
        {
            var question = state.GetProperty("question");
            Assert.Equal(position, question.GetProperty("position").GetInt32());
            state = await Data(participant.PostAsJsonAsync("participant/answer", new { questionId = question.GetProperty("id"), optionIds = Selected(question) }));
            if (position == 1)
            {
                var live = await Data(admin.GetAsync($"admin/challenges/{id}/live"));
                Assert.Equal(JsonValueKind.Object, live.GetProperty("preliminary").ValueKind);
                await Data(participant.PostAsJsonAsync("participant/preferences", new { live = false, ai = false }));
                var restricted = await Data(admin.GetAsync($"admin/challenges/{id}/live"));
                Assert.Equal(JsonValueKind.Null, restricted.GetProperty("preliminary").ValueKind);
                Assert.Equal(JsonValueKind.Null, restricted.GetProperty("currentQuestion").ValueKind);
                Assert.Empty(restricted.GetProperty("answers").EnumerateArray());
            }
        }
        Assert.Equal(JsonValueKind.Null, state.GetProperty("question").ValueKind);
        await Data(participant.PostAsync("participant/submit", null));
        await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        var report = (await api.Report(admin, id)).GetProperty("report");
        var draft = report.GetProperty("draftRevisionId").GetGuid();
        var summary = report.GetProperty("content").GetProperty("soulSummary");
        Assert.Equal(8, summary.GetProperty("coverage").GetArrayLength());
        Assert.NotEqual(summary.GetProperty("executive").GetProperty("en").GetString(), summary.GetProperty("executive").GetProperty("ml").GetString());
        await Expect(admin.PostAsJsonAsync($"admin/reports/{id}/review", new { approveForReveal = true, revisionId = Guid.NewGuid() }), HttpStatusCode.Conflict);
        await Data(admin.PostAsJsonAsync($"admin/reports/{id}/review", new { approveForReveal = true, revisionId = draft }));
        await Data(admin.PostAsJsonAsync($"admin/challenges/{id}/reveal", new { durationSeconds = 60 }));
        var visible = await Data(participant.GetAsync("participant/results"));
        Assert.False(visible.TryGetProperty("evidence", out _));
        var expiresAt = visible.GetProperty("expiresAt").GetDateTimeOffset();
        await Data(participant.PostAsJsonAsync("participant/language", new { language = "ml" }));
        Assert.Equal(expiresAt, (await Data(participant.GetAsync("participant/results"))).GetProperty("expiresAt").GetDateTimeOffset());
        var nextDraft = (await Data(admin.PostAsJsonAsync($"admin/reports/{id}/commentary",
            new { revisionId = draft, en = "Consider how context shapes these choices.", ml = "സാഹചര്യം തീരുമാനങ്ങളെ എങ്ങനെ സ്വാധീനിക്കുന്നുവെന്ന് ആലോചിക്കുക." })))
            .GetProperty("revisionId").GetGuid();
        Assert.NotEqual(draft, nextDraft);
        await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        await Expect(admin.PostAsJsonAsync($"admin/reports/{id}/review", new { approveForReveal = true, revisionId = draft }), HttpStatusCode.Conflict);
        await Data(admin.PostAsJsonAsync($"admin/reports/{id}/review", new { approveForReveal = true, revisionId = nextDraft }));
        await Data(admin.PostAsJsonAsync($"admin/challenges/{id}/reveal", new { durationSeconds = 60 }));
        Assert.Equal(JsonValueKind.Object, (await Data(participant.GetAsync("participant/results"))).GetProperty("commentary").ValueKind);
        using var pdf = await Expect(admin.GetAsync($"admin/reports/{id}/pdf?language=ml"), HttpStatusCode.OK);
        Assert.Contains("NotoSansMalayalam", System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync()));
        try
        {
            api.Clock.ShiftSeconds(61);
            await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        }
        finally { api.Clock.ShiftSeconds(0); }
    }

    [Fact]
    public async Task InvitationConsentAndConcurrentAnswersAreIsolated()
    {
        using var admin = await api.Admin();
        var invite = await NewChallenge(admin);
        var alternate = await NewChallenge(admin);
        using var participant = await api.Join(invite.Token);
        using var other = await api.Join(alternate.Token);
        using var anonymous = api.Client();
        await Expect(anonymous.GetAsync("admin/challenges"), HttpStatusCode.Unauthorized);
        await Expect(participant.GetAsync($"admin/challenges/{invite.Id}/live"), HttpStatusCode.Unauthorized);
        await Expect(other.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        await Expect(anonymous.PostAsJsonAsync("participant/join", new { invitationToken = invite.Token }), HttpStatusCode.Conflict);
        await Expect(participant.PostAsJsonAsync("participant/start", new { }), HttpStatusCode.Conflict);
        await Expect(participant.PostAsJsonAsync("participant/consent", Consent(false, false) with { Adult = false }), HttpStatusCode.BadRequest);
        await Data(participant.PostAsJsonAsync("participant/consent", Consent(false, false)));
        await Data(other.PostAsJsonAsync("participant/consent", Consent(true, false)));
        var started = await Data(participant.PostAsJsonAsync("participant/start", new { }));
        var startedOther = await Data(other.PostAsJsonAsync("participant/start", new { }));
        var question = started.GetProperty("question");
        var questionId = question.GetProperty("id").GetGuid();
        Assert.Equal(30, (question.GetProperty("deadline").GetDateTimeOffset() - question.GetProperty("presentedAt").GetDateTimeOffset()).TotalSeconds);
        Assert.Equal(questionId, (await Data(participant.GetAsync("participant/session"))).GetProperty("question").GetProperty("id").GetGuid());
        Assert.False(question.GetProperty("options")[0].TryGetProperty("index", out _));
        await Expect(other.PostAsJsonAsync("participant/skip", new { questionId }), HttpStatusCode.NotFound);
        var input = new { questionId, optionIds = Selected(question) };
        var duplicates = await Task.WhenAll(Data(participant.PostAsJsonAsync("participant/answer", input)), Data(participant.PostAsJsonAsync("participant/answer", input)));
        Assert.All(duplicates, result => Assert.Equal(1, result.GetProperty("progress").GetProperty("answered").GetInt32()));
        var preview = await Data(admin.GetAsync($"admin/challenges/{invite.Id}/live"));
        Assert.Empty(preview.GetProperty("answers").EnumerateArray());
        var sibling = await Data(admin.GetAsync($"admin/challenges/{alternate.Id}/live"));
        Assert.Equal(startedOther.GetProperty("question").GetProperty("id").GetGuid(), sibling.GetProperty("answers")[0].GetProperty("id").GetGuid());
        await Data(other.PostAsJsonAsync("participant/preferences", new { live = false, ai = false }));
        Assert.Empty((await Data(admin.GetAsync($"admin/challenges/{alternate.Id}/live"))).GetProperty("answers").EnumerateArray());
        await Data(participant.PostAsync("participant/withdraw", null));
        Assert.Equal(0, (await Data(participant.GetAsync("participant/session"))).GetProperty("progress").GetProperty("presented").GetInt32());
        await Data(participant.PostAsync("participant/deletion-request", null));
        await Expect(admin.DeleteAsync($"admin/challenges/{invite.Id}"), HttpStatusCode.NoContent);
        await Expect(participant.GetAsync("participant/session"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FullAssessmentProducesPrivatePdfAndEnforcesRevealAndExpiry()
    {
        using var admin = await api.Admin();
        var invite = await NewChallenge(admin);
        using var participant = await api.Join(invite.Token);
        await Data(participant.PostAsJsonAsync("participant/consent", Consent(true, false)));
        var state = await Data(participant.PostAsJsonAsync("participant/start", new { }));
        var ids = new HashSet<Guid>();
        var timedOut = state.GetProperty("question").GetProperty("id").GetGuid();
        try
        {
            api.Clock.ShiftSeconds(31);
            state = await Data(participant.PostAsJsonAsync("participant/answer", new { questionId = timedOut, optionIds = Selected(state.GetProperty("question")) }));
            Assert.Equal(1, state.GetProperty("progress").GetProperty("timedOut").GetInt32());
            Assert.Equal(0, state.GetProperty("progress").GetProperty("answered").GetInt32());
            await using var scope = api.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<Store>();
            Assert.Equal(SoulChallenge.Domain.ResponseStatus.TimedOut, (await db.Presented.FindAsync(timedOut))!.Status);
        }
        finally { api.Clock.ShiftSeconds(0); }

        for (var position = 2; position <= 15; position++)
        {
            var q = state.GetProperty("question");
            Assert.Equal(position, q.GetProperty("position").GetInt32());
            var questionId = q.GetProperty("id").GetGuid();
            Assert.True(ids.Add(questionId));
            state = await Data(participant.PostAsJsonAsync("participant/answer", new { questionId, optionIds = Selected(q) }));
        }
        Assert.Equal(JsonValueKind.Null, state.GetProperty("question").ValueKind);
        var submissions = await Task.WhenAll(Data(participant.PostAsync("participant/submit", null)), Data(participant.PostAsync("participant/submit", null)));
        Assert.All(submissions, result => Assert.Equal(JsonValueKind.Null, result.GetProperty("quickReflection").ValueKind));
        var report = await api.Report(admin, invite.Id);
        Assert.Equal(14, report.GetProperty("report").GetProperty("content").GetProperty("answered").GetInt32());
        Assert.Equal(JsonValueKind.Null, report.GetProperty("report").GetProperty("ai").ValueKind);
        Assert.Equal(15, report.GetProperty("questions").GetArrayLength());
        await Expect(participant.GetAsync($"admin/reports/{invite.Id}/pdf"), HttpStatusCode.Unauthorized);
        await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        await Data(admin.PostAsJsonAsync($"admin/reports/{invite.Id}/notes", new { text = "Private synthetic note." }));
        var pdf = await Expect(admin.GetAsync($"admin/reports/{invite.Id}/pdf"), HttpStatusCode.OK);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.True(pdf.Headers.CacheControl!.NoStore);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync()));
        await Expect(admin.PostAsJsonAsync($"admin/challenges/{invite.Id}/reveal", new { durationSeconds = 15 }), HttpStatusCode.Conflict);
        await Data(admin.PostAsJsonAsync($"admin/reports/{invite.Id}/review", new { approveForReveal = true }));
        await Data(admin.PostAsJsonAsync($"admin/challenges/{invite.Id}/reveal", new { durationSeconds = 15 }));
        Assert.DoesNotContain("Private synthetic note", (await Data(participant.GetAsync("participant/results"))).GetRawText());
        try
        {
            api.Clock.ShiftSeconds(16);
            await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        }
        finally { api.Clock.ShiftSeconds(0); }
        await Data(admin.PostAsJsonAsync($"admin/challenges/{invite.Id}/reveal", new { durationSeconds = 60 }));
        await Data(participant.GetAsync("participant/results"));
        await Data(admin.PostAsync($"admin/challenges/{invite.Id}/revoke-reveal", null));
        await Expect(participant.GetAsync("participant/results"), HttpStatusCode.Forbidden);
        await Data(participant.PostAsync("participant/deletion-request", null));
        await Expect(admin.DeleteAsync($"admin/challenges/{invite.Id}"), HttpStatusCode.NoContent);
        await Expect(admin.GetAsync($"admin/reports/{invite.Id}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RefreshRotationRevokesTheSessionOnReplay()
    {
        using var client = api.Client();
        var login = await api.Login(client);
        var refreshToken = login.GetProperty("refreshToken").GetString();
        var replacement = await Data(client.PostAsJsonAsync("auth/refresh", new { refreshToken }));
        await Expect(client.PostAsJsonAsync("auth/refresh", new { refreshToken }), HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new("Bearer", replacement.GetProperty("accessToken").GetString());
        await Expect(client.GetAsync("auth/me"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RestartRecoversCurrentQuestionAndOriginalDeadline()
    {
        using var admin = await api.Admin();
        var invite = await NewChallenge(admin);
        using var participant = await api.Join(invite.Token);
        await Data(participant.PostAsJsonAsync("participant/consent", Consent(false, false)));
        var question = (await Data(participant.PostAsJsonAsync("participant/start", new { }))).GetProperty("question");
        var authorization = participant.DefaultRequestHeaders.Authorization;
        await api.Restart();
        using var restored = api.Client();
        restored.DefaultRequestHeaders.Authorization = authorization;
        var current = (await Data(restored.GetAsync("participant/session"))).GetProperty("question");
        Assert.Equal(question.GetProperty("id").GetGuid(), current.GetProperty("id").GetGuid());
        Assert.Equal(question.GetProperty("deadline").GetDateTimeOffset(), current.GetProperty("deadline").GetDateTimeOffset());
    }

    [Fact]
    public async Task ExpiredInvitationAndRetiredVersionsAreEnforced()
    {
        using var admin = await api.Admin();
        var expired = await NewChallenge(admin);
        await Data(admin.PostAsync($"admin/challenges/{expired.Id}/expire", null));
        using var anon = api.Client();
        await Expect(anon.PostAsJsonAsync("participant/join", new { invitationToken = expired.Token }), HttpStatusCode.NotFound);

        var list = await Data(admin.GetAsync("admin/questions"));
        var source = list.GetProperty("items")[0].GetProperty("definition");
        var code = "IT-" + Guid.NewGuid().ToString("N")[..10];
        var first = await Data(admin.PostAsJsonAsync("admin/questions", new { code, definition = source, active = false }));
        Assert.Equal(1, first.GetProperty("version").GetInt32());
        var updated = await Data(admin.PutAsJsonAsync("admin/questions/" + code, new { definition = source, active = false, expectedVersion = 1 }));
        Assert.Equal(2, updated.GetProperty("version").GetInt32());
        await Expect(admin.PutAsJsonAsync("admin/questions/" + code, new { definition = source, active = false, expectedVersion = 1 }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task UnavailableAiStillProducesDeterministicReport()
    {
        using var admin = await api.Admin();
        var invite = await NewChallenge(admin, 5);
        using var participant = await api.Join(invite.Token);
        await Data(participant.PostAsJsonAsync("participant/consent", Consent(false, true)));
        var state = await Data(participant.PostAsJsonAsync("participant/start", new { }));
        for (var i = 0; i < 5; i++)
        {
            var q = state.GetProperty("question");
            state = await Data(participant.PostAsJsonAsync("participant/answer", new { questionId = q.GetProperty("id"), optionIds = Selected(q) }));
        }
        await Data(participant.PostAsync("participant/submit", null));
        var report = await api.Report(admin, invite.Id);
        Assert.Equal(5, report.GetProperty("report").GetProperty("content").GetProperty("answered").GetInt32());
        Assert.Equal(JsonValueKind.Null, report.GetProperty("report").GetProperty("ai").ValueKind);
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        var stored = await db.Reports.FindAsync(invite.Id);
        stored!.Ai = new("Synthetic enhancement.", [], [], [], [], [], []);
        stored.AiModel = "synthetic-test-model";
        await db.SaveChangesAsync();
        var preferences = await Data(participant.PostAsJsonAsync("participant/preferences", new { live = false, ai = false }));
        Assert.False(preferences.GetProperty("consent").GetProperty("ai").GetBoolean());
        await db.Entry(stored).ReloadAsync();
        Assert.Null(stored.Ai);
        Assert.Null(stored.AiModel);
        Assert.Equal(5, stored.Content.Answered);
        await Expect(participant.PostAsJsonAsync("participant/preferences", new { live = false, ai = true }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ImportedBankAndConcurrentFinalReservationsAreConsistent()
    {
        using var admin = await api.Admin();
        var bank = await Data(admin.GetAsync("admin/questions?bankVersion=2.0.0"));
        Assert.Equal(150, bank.GetProperty("total").GetInt32());
        var preview = await Data(admin.GetAsync("admin/questions/preview"));
        Assert.Equal(15, preview.GetProperty("positions").GetArrayLength());
        Assert.Equal("Reflection", preview.GetProperty("positions")[14].GetProperty("type").GetString());
        var invites = new[] { await NewChallenge(admin), await NewChallenge(admin) };
        var ids = invites.Select(x => x.Id).ToArray();
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        var seed = RandomNumberGenerator.GetBytes(32);
        await db.Challenges.Where(x => ids.Contains(x.Id)).ExecuteUpdateAsync(row => row.SetProperty(x => x.SelectionSeed, seed));

        async Task Run(string token)
        {
            using var client = await api.Join(token);
            await Data(client.PostAsJsonAsync("participant/consent", Consent(false, false)));
            var state = await Data(client.PostAsJsonAsync("participant/start", new { }));
            for (var position = 1; position <= 15; position++)
            {
                var question = state.GetProperty("question");
                Assert.Equal(position, question.GetProperty("position").GetInt32());
                Assert.False(question.GetProperty("options")[0].TryGetProperty("tag", out _));
                state = await Data(client.PostAsJsonAsync("participant/skip", new { questionId = question.GetProperty("id") }));
            }
            Assert.Equal(15, state.GetProperty("progress").GetProperty("skipped").GetInt32());
        }

        await Task.WhenAll(invites.Select(x => Run(x.Token)));
        var reservations = await db.SelectionHistory.Where(x => ids.Contains(x.ChallengeId)).ToArrayAsync();
        Assert.Equal(2, reservations.Length);
        Assert.Equal(reservations[0].QuestionCodes[..14], reservations[1].QuestionCodes[..14]);
        Assert.NotEqual(reservations[0].SetFingerprint, reservations[1].SetFingerprint);
        Assert.NotEqual(reservations[0].SequenceFingerprint, reservations[1].SequenceFingerprint);
        Assert.All(reservations, row => Assert.False(row.ReusedSet));
    }

    private async Task<(Guid Id, string Token)> NewChallenge(HttpClient admin, int questionCount = 15)
    {
        var challenge = await Data(admin.PostAsJsonAsync("admin/challenges", new { participantName = "Synthetic QA", questionCount, bankVersion = "2.0.0" }));
        var id = challenge.GetProperty("id").GetGuid();
        api.Track(id);
        return (id, new Uri(challenge.GetProperty("invitationUrl").GetString()!).Fragment.TrimStart('#'));
    }

    private static ConsentInput Consent(bool live, bool ai) => new(true, true, true, live, ai, "1.0");

    private static string[] Selected(JsonElement question)
    {
        var ids = question.GetProperty("options").EnumerateArray().Select(item => item.GetProperty("id").GetString()!).ToArray();
        return question.GetProperty("type").GetString() == "PriorityRanking" ? ids : ids[..1];
    }

    internal static async Task<JsonElement> Data(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {content}");
        return JsonDocument.Parse(content).RootElement.Clone();
    }

    private static async Task<HttpResponseMessage> Expect(Task<HttpResponseMessage> call, HttpStatusCode status)
    {
        var response = await call;
        Assert.True(response.StatusCode == status, $"Expected {status}, got {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return response;
    }
}

public sealed class ApiFixture : IAsyncLifetime
{
    private readonly string password = "Qa!a1-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private readonly string username = "Integration-" + Guid.NewGuid().ToString("N")[..12];
    private readonly ConcurrentBag<Guid> challenges = [];
    private WebApplicationFactory<Program> factory = null!;
    public AdjustableClock Clock { get; } = new();
    public IServiceProvider Services => factory.Services;

    public async Task InitializeAsync()
    {
        var raw = Environment.GetEnvironmentVariable("SOUL_TEST_CONNECTION") ?? throw new InvalidOperationException("Set SOUL_TEST_CONNECTION for a dedicated PostgreSQL test database.");
        var connection = new NpgsqlConnectionStringBuilder(raw);
        if (!connection.Database!.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The test database name must identify a test environment.");
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", raw);
        Environment.SetEnvironmentVariable("Jwt__SigningKey", Convert.ToHexString(RandomNumberGenerator.GetBytes(48)));
        Environment.SetEnvironmentVariable("ADMIN_INITIAL_USERNAME", username);
        Environment.SetEnvironmentVariable("ADMIN_INITIAL_PASSWORD", password);
        Environment.SetEnvironmentVariable("Ai__Enabled", "true");
        Environment.SetEnvironmentVariable("Ai__Provider", "openai");
        Environment.SetEnvironmentVariable("Ai__AllowExternalProcessing", "true");
        Environment.SetEnvironmentVariable("Ai__Model", "synthetic-test-model");
        Environment.SetEnvironmentVariable("Ai__BaseUrl", "https://synthetic.invalid/");
        Environment.SetEnvironmentVariable("Ai__TimeoutSeconds", "2");
        Environment.SetEnvironmentVariable("Ai__MaxRetries", "0");
        factory = CreateFactory();
        await Bootstrap.Initialize(factory.Services, factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>());
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseEnvironment("Testing")
        .ConfigureServices(services => services.RemoveAll<TimeProvider>().AddSingleton<TimeProvider>(Clock)));

    public async Task Restart()
    {
        await factory.DisposeAsync();
        factory = CreateFactory();
    }

    public void Track(Guid id) => challenges.Add(id);
    public HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("http://localhost/api/v1/") });
    public Task<JsonElement> Login(HttpClient client) => ApiTests.Data(client.PostAsJsonAsync("auth/login", new { username, password }));
    public async Task<HttpClient> Admin()
    {
        var client = Client();
        var data = await Login(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.GetProperty("accessToken").GetString());
        return client;
    }
    public async Task<HttpClient> Join(string invitationToken)
    {
        var client = Client();
        var data = await ApiTests.Data(client.PostAsJsonAsync("participant/join", new { invitationToken }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.GetProperty("token").GetString());
        return client;
    }
    public async Task<JsonElement> Report(HttpClient admin, Guid id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            using var response = await admin.GetAsync($"admin/reports/{id}", timeout.Token);
            if (response.IsSuccessStatusCode) return (await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token)).Clone();
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            await Task.Delay(250, timeout.Token);
        }
    }
    public async Task DisposeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<Store>();
        var ids = challenges.ToArray();
        await store.Challenges.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync();
        await store.Users.Where(x => x.UserName == username).ExecuteDeleteAsync();
        await factory.DisposeAsync();
    }
}

public sealed class AdjustableClock : TimeProvider
{
    private long offset;
    public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow().AddSeconds(Interlocked.Read(ref offset));
    public void ShiftSeconds(long seconds) => Interlocked.Exchange(ref offset, seconds);
}
