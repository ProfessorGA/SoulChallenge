using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record QuestionInput(string? Code, QuestionDefinition Definition, bool Active = true, int? ExpectedVersion = null);
public sealed record TemplateInput(string Name, string? Description, Category[]? Focus, bool Active = true);
public sealed record SettingsInput(int DefaultQuestionCount, int DefaultQuestionSeconds, int DefaultRevealDurationSeconds, int MinimumIndexResponses);

public sealed class AdminLibrary(Store db, TimeProvider clock)
{
    public async Task<IResult> Questions(string? search, Category? category, int? page, CancellationToken ct)
    {
        var source = db.Questions.AsNoTracking().Join(db.Versions, q => new { Code = q.Code, Version = q.CurrentVersion },
            v => new { Code = v.QuestionCode, v.Version }, (q, v) => new { q.Code, q.Active, v.Version, v.Definition });
        // The published bank is modest and its complete authored version is stored in jsonb.
        var all = await source.OrderBy(q => q.Code).ToListAsync(ct);
        var matches = all.Where(q => (category is null || q.Definition.Category == category) &&
            (string.IsNullOrWhiteSpace(search) || q.Code.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                q.Definition.Text.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
        var index = Math.Clamp(page ?? 1, 1, 10000);
        return Results.Ok(new { items = matches.Skip((index - 1) * 20).Take(20), total = matches.Length, page = index, size = 20 });
    }

    public async Task<IResult> Question(string code, CancellationToken ct)
    {
        var question = await db.Questions.Include(q => q.Versions).SingleOrDefaultAsync(q => q.Code == code, ct)
            ?? throw new FlowError("Question unavailable.", 404);
        return Results.Ok(new { question.Code, question.Active, version = question.CurrentVersion,
            question.Versions.Single(x => x.Version == question.CurrentVersion).Definition,
            versions = question.Versions.OrderByDescending(x => x.Version).Select(x => x.Version) });
    }

    public async Task<IResult> SaveQuestion(string? code, QuestionInput input, CancellationToken ct)
    {
        if (!QuestionRules.Valid(input.Definition)) throw new FlowError("Provide a valid question and answer options.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBank(ct);
        var id = code ?? (string.IsNullOrWhiteSpace(input.Code) ? "Q-" + Guid.NewGuid().ToString("N")[..10] : input.Code.Trim());
        if (id.Length is < 2 or > 48 || !id.All(x => char.IsAsciiLetterOrDigit(x) || x == '-'))
            throw new FlowError("Use letters, numbers and dashes for the question code.", 400);
        var q = await db.Questions.FindAsync([id], ct);
        if (code is null && q is not null) throw new FlowError("That question code already exists.", 409);
        if (code is not null && q is null) throw new FlowError("Question unavailable.", 404);
        if (q is not null && input.ExpectedVersion != q.CurrentVersion) throw new FlowError("Reload the question before saving a new version.", 409);
        var related = input.Definition.RelatedIds ?? [];
        if (related.Any(x => x == id || string.IsNullOrWhiteSpace(x)) || related.Distinct().Count() != related.Length ||
            await db.Questions.CountAsync(x => related.Contains(x.Code), ct) != related.Length)
            throw new FlowError("Related questions must be distinct, existing question codes.", 400);
        if (q?.Active == true && !input.Active) await RequireCapacity(ct);
        if (q is null)
        {
            q = new Question { Code = id, CurrentVersion = 0 };
            db.Questions.Add(q);
        }
        q.Active = input.Active;
        q.CurrentVersion++;
        db.Versions.Add(new() { QuestionCode = id, Version = q.CurrentVersion, Definition = input.Definition });
        db.Log(clock.GetUtcNow(), code is null ? "QuestionCreated" : "QuestionVersionCreated");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { q.Code, q.Active, version = q.CurrentVersion, input.Definition });
    }

    public async Task<IResult> Retire(string code, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockBank(ct);
        var q = await db.Questions.FindAsync([code], ct) ?? throw new FlowError("Question unavailable.", 404);
        if (q.Active) await RequireCapacity(ct);
        q.Active = false;
        db.Log(clock.GetUtcNow(), "QuestionRetired");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private Task LockBank(CancellationToken ct) => db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(716291005)", ct);
    private async Task RequireCapacity(CancellationToken ct)
    {
        if (await db.Questions.CountAsync(x => x.Active, ct) <= 25)
            throw new FlowError("Keep at least 25 active questions available.", 409);
    }

    public async Task<IResult> Templates(CancellationToken ct) =>
        Results.Ok(await db.Templates.OrderBy(x => x.Name).ToListAsync(ct));

    public async Task<IResult> SaveTemplate(Guid? id, TemplateInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100 || input.Description?.Length > 500 ||
            input.Focus?.Any(x => !Enum.IsDefined(x)) == true || id == Bootstrap.DefaultTemplate && !input.Active)
            throw new FlowError("Enter valid template settings and keep the default template active.", 400);
        var t = id is null ? new QuestionnaireTemplate() : await db.Templates.FindAsync([id.Value], ct)
            ?? throw new FlowError("Template unavailable.", 404);
        if (id is null) db.Templates.Add(t);
        t.Name = input.Name.Trim();
        t.Description = input.Description?.Trim() ?? "";
        t.Focus = input.Focus?.Distinct().ToArray() ?? [];
        t.Active = input.Active;
        db.Log(clock.GetUtcNow(), "TemplateSaved");
        await db.SaveChangesAsync(ct);
        return Results.Ok(t);
    }

    public async Task<IResult> Settings(CancellationToken ct) => Results.Ok(await db.Settings.SingleAsync(ct));

    public async Task<IResult> SaveSettings(SettingsInput data, CancellationToken ct)
    {
        if (data.DefaultQuestionCount is < 5 or > 25 || data.DefaultQuestionSeconds is < 30 or > 180 ||
            data.DefaultRevealDurationSeconds is < 15 or > 600 || data.MinimumIndexResponses is < 2 or > 8)
            throw new FlowError("Enter default settings within the supported ranges.", 400);
        var settings = await db.Settings.SingleAsync(ct);
        settings.DefaultQuestionCount = data.DefaultQuestionCount;
        settings.DefaultQuestionSeconds = data.DefaultQuestionSeconds;
        settings.DefaultRevealDurationSeconds = data.DefaultRevealDurationSeconds;
        settings.MinimumIndexResponses = data.MinimumIndexResponses;
        db.Log(clock.GetUtcNow(), "SettingsSaved");
        await db.SaveChangesAsync(ct);
        return Results.Ok(settings);
    }

    public async Task<IResult> Audit(int? page, CancellationToken ct)
    {
        var index = Math.Clamp(page ?? 1, 1, 10000);
        var total = await db.Audit.CountAsync(ct);
        var items = await db.Audit.OrderByDescending(x => x.At).ThenBy(x => x.Id).Skip((index - 1) * 40).Take(40).ToListAsync(ct);
        return Results.Ok(new { items, total, page = index, size = 40 });
    }
}
