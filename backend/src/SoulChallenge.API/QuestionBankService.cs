using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record BankSeed(string BankVersion, BankSeedQuestion[] Questions);
public sealed record BankSeedQuestion(string Code, int Version, QuestionDefinition Definition);

public sealed class QuestionBankService(Store db, AdaptiveQuestionEngine engine, AdaptiveAssessmentEngine v3,
    IQuestionSelectionService legacy, IMemoryCache cache)
{
    public Task<List<QuestionSnapshot>> Active(string version, CancellationToken ct) => db.Questions
        .Where(q => q.BankVersion == version && q.Active)
        .Join(db.Versions, q => new { Code = q.Code, Version = q.CurrentVersion }, v => new { Code = v.QuestionCode, v.Version },
            (q, v) => new QuestionSnapshot(v.QuestionCode, v.Version, v.Definition, q.BankVersion)).ToListAsync(ct);

    public static void EnsureFeasible(AdaptiveQuestionEngine sampler, int count, IReadOnlyList<QuestionSnapshot> items, Category[]? focus = null)
    {
        try { sampler.Select(new byte[32], count, true, focus ?? [], items, []); }
        catch (QuestionConfigurationException ex) { throw new FlowError(ex.Message, 409); }
    }

    public async Task Validate(string version, int count, CancellationToken ct)
    {
        var items = await Active(version, ct);
        if (version == BankVersions.V3)
        {
            if (count != AdaptiveAssessmentEngine.Length) throw new FlowError("Standard V3 challenges use exactly 30 questions.", 400);
            EnsureV3(items);
        }
        else if (version == BankVersions.V2) EnsureFeasible(engine, count, items);
        else if (items.Count < count) throw new FlowError("The active legacy bank has too few questions.", 409);
    }

    public void EnsureV3(IReadOnlyList<QuestionSnapshot> pool)
    {
        try { v3.Validate(pool); }
        catch (QuestionConfigurationException ex) { throw new FlowError(ex.Message, 409); }
    }

    public async Task Pin(Challenge challenge, CancellationToken ct)
    {
        if (challenge.BankVersion == BankVersions.V1 || challenge.SelectionPool is not null) return;
        var pool = await Active(challenge.BankVersion, ct);
        var template = await db.Templates.FindAsync([challenge.TemplateId], ct);
        var focus = Focus(template?.Focus ?? []);
        if (challenge.BankVersion == BankVersions.V3) EnsureV3(pool);
        else EnsureFeasible(engine, challenge.QuestionCount, pool, focus);
        challenge.SelectionSeed ??= RandomNumberGenerator.GetBytes(32);
        challenge.SelectionPool = new(pool.OrderBy(q => q.Code, StringComparer.Ordinal).Select(q => new PinnedQuestion(q.Code, q.Version)).ToArray(), focus);
    }

    public async Task<QuestionSnapshot> Select(Challenge challenge, IReadOnlyList<ChallengeQuestion> history,
        QuestionSelectionHistoryService reservations, DateTimeOffset now, CancellationToken ct)
    {
        if (challenge.BankVersion == BankVersions.V1)
        {
            var oldBank = await Active(BankVersions.V1, ct);
            var template = await db.Templates.FindAsync([challenge.TemplateId], ct);
            return legacy.Select(challenge.Id, challenge.QuestionCount, challenge.Adaptive, template?.Focus ?? [], oldBank, history);
        }

        var pin = challenge.SelectionPool ?? throw new InvalidOperationException("A V2 challenge must have a pinned bank.");
        var key = challenge.BankVersion + "/" + QuestionSelectionHistoryService.Fingerprint(pin.Questions.Select(x => $"{x.Code}.v{x.Version}"), false);
        var pool = (await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(20);
            var wanted = pin.Questions.ToDictionary(x => x.Code, x => x.Version, StringComparer.Ordinal);
            var ids = wanted.Keys.ToArray();
            // This projection captures the bank version as a value, independent of EF tracked state.
            var version = challenge.BankVersion;
            var all = await db.Versions.AsNoTracking().Where(x => ids.Contains(x.QuestionCode))
                .Select(x => new QuestionSnapshot(x.QuestionCode, x.Version, x.Definition, version)).ToListAsync(ct);
            var selected = all.Where(x => wanted[x.Code] == x.Version).ToArray();
            if (selected.Length != wanted.Count) throw new InvalidOperationException("An immutable question version is missing.");
            return selected;
        }))!;
        var use = await reservations.RecentUse(challenge.BankVersion, ct);
        QuestionSnapshot Pick(IReadOnlySet<string>? excluded) => challenge.BankVersion == BankVersions.V3
            ? v3.Select(challenge.SelectionSeed!, challenge.Adaptive, pin.Focus, pool, history, use, excluded)
            : engine.Select(challenge.SelectionSeed!, challenge.QuestionCount, challenge.Adaptive, pin.Focus, pool, history, use, excluded);
        return history.Count + 1 == challenge.QuestionCount
            ? await reservations.Last(challenge.Id, challenge.BankVersion, now, history, Pick, ct)
            : Pick(null);
    }

    public static Category[] Focus(IEnumerable<Category> values) => values.Select(value => value switch
    {
        Category.Honesty => Category.HonestyAndCredit,
        Category.Integrity => Category.Accountability,
        Category.Fairness => Category.SelfInterestAndFairness,
        Category.RelationshipTrust => Category.TrustAndReliability,
        Category.Commitment => Category.LoyaltyAndCommitment,
        Category.Boundaries => Category.RelationshipBoundaries,
        Category.EmotionalResponsibility => Category.EmotionalMaturity,
        Category.SelfAwareness => Category.FinalSelfReflection,
        Category.ConflictResolution => Category.ForgivenessAndRepair,
        Category.DecisionMaking => Category.SelfControlAndCompetingIncentives,
        Category.ResponseConsistency => Category.ContextAndConsistency,
        _ => value
    }).Distinct().ToArray();

    public static void ValidateSeed(BankSeed seed)
    {
        var questions = seed.Questions;
        var expected = "HLTBPAEFMUJGSCR".SelectMany(prefix => Enumerable.Range(1, 10).Select(i => $"SC2-{prefix}{i:00}"));
        var byPrefix = new Dictionary<char, Category>
        {
            ['H'] = Category.HonestyAndCredit, ['L'] = Category.LoyaltyAndCommitment, ['T'] = Category.SelfControlAndCompetingIncentives,
            ['B'] = Category.RelationshipBoundaries, ['P'] = Category.PrivacyAndTransparency, ['A'] = Category.Accountability,
            ['E'] = Category.Empathy, ['F'] = Category.SelfInterestAndFairness, ['M'] = Category.EmotionalMaturity,
            ['U'] = Category.TrustAndReliability, ['J'] = Category.JealousyAndPersonalFreedom, ['G'] = Category.ForgivenessAndRepair,
            ['S'] = Category.SocialInfluenceAndIndependence, ['C'] = Category.ContextAndConsistency, ['R'] = Category.FinalSelfReflection
        };
        if (seed.BankVersion != BankVersions.V2 || questions.Length != 150 ||
            !questions.Select(x => x.Code).ToHashSet(StringComparer.Ordinal).SetEquals(expected) ||
            questions.Select(x => x.Definition.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 150)
            throw new InvalidOperationException("The supplied V2 bank must contain exactly its 150 unique questions.");
        var map = questions.ToDictionary(x => x.Code, StringComparer.Ordinal);
        foreach (var item in questions)
        {
            var q = item.Definition;
            if (item.Version != 1 || q.Category != byPrefix[item.Code[4]] || !QuestionRules.Valid(q, seed.BankVersion) ||
                !q.Options.Select(x => x.Id).SequenceEqual(Enumerable.Range(0, q.Options.Length).Select(i => ((char)('A' + i)).ToString())) ||
                q.Options.Select(x => x.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() != q.Options.Length)
                throw new InvalidOperationException($"Invalid V2 definition for {item.Code}.");
            foreach (var related in q.RelatedIds ?? [])
            {
                if (related == item.Code || !map.TryGetValue(related, out var other) || !AdaptiveQuestionEngine.Related(
                        new(item.Code, item.Version, q, BankVersions.V2), new(other.Code, other.Version, other.Definition, BankVersions.V2)))
                    throw new InvalidOperationException($"Invalid explicit relationship for {item.Code}.");
            }
        }
    }

    public static Task SeedV2(Store db, CancellationToken ct) => SeedBank(db, BankVersions.V2, "questions.v2.json", ValidateSeed, ct);

    public static Task SeedV3(Store db, CancellationToken ct) => SeedBank(db, BankVersions.V3, "questions.v3.json", ValidateV3Seed, ct);

    public static void ValidateV3Seed(BankSeed seed)
    {
        var questions = seed.Questions;
        var ids = questions.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);
        if (seed.BankVersion != BankVersions.V3 || questions.Length < 300 || ids.Count != questions.Length ||
            questions.Select(q => q.Definition.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != questions.Length ||
            questions.Count(q => q.Definition.V3?.InheritedFrom is not null) != 150 ||
            questions.Select(q => q.Definition.V3?.InheritedFrom).OfType<string>().Distinct(StringComparer.Ordinal).Count() != 150)
            throw new InvalidOperationException("The V3 bank requires at least 300 distinct items, including 150 distinct inherited scenarios.");
        foreach (var item in questions)
        {
            if (item.Version != 1 || !item.Code.StartsWith("SC3-", StringComparison.Ordinal) ||
                !QuestionRules.Valid(item.Definition, BankVersions.V3) ||
                !item.Definition.Options.Select(x => x.Id).SequenceEqual(Enumerable.Range(0, item.Definition.Options.Length).Select(i => ((char)('A' + i)).ToString())) ||
                item.Definition.RelatedIds is not { Length: > 0 } related ||
                related.Distinct(StringComparer.Ordinal).Count() != related.Length || related.Any(x => x == item.Code || !ids.Contains(x)))
                throw new InvalidOperationException($"Invalid bilingual V3 definition for {item.Code}.");
        }
        new AdaptiveAssessmentEngine().Validate(questions.Select(q => new QuestionSnapshot(q.Code, q.Version, q.Definition, seed.BankVersion)).ToArray());
    }

    private static async Task SeedBank(Store db, string expectedVersion, string fileName, Action<BankSeed> validate, CancellationToken ct)
    {
        await using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Seed", fileName));
        var seed = await JsonSerializer.DeserializeAsync<BankSeed>(source, Store.Json, ct)
            ?? throw new InvalidOperationException("The versioned question source is missing.");
        validate(seed);
        var codes = seed.Questions.Select(x => x.Code).ToArray();
        var existing = await db.Questions.Where(x => codes.Contains(x.Code)).Select(x => new { x.Code, x.BankVersion }).ToListAsync(ct);
        if (existing.Any(x => x.BankVersion != expectedVersion))
            throw new InvalidOperationException("A pre-existing question conflicts with a reserved bank code.");
        var ids = existing.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var item in seed.Questions.Where(x => !ids.Contains(x.Code)))
            db.Questions.Add(new() { Code = item.Code, BankVersion = seed.BankVersion, CurrentVersion = item.Version,
                Versions = [new() { QuestionCode = item.Code, Version = item.Version, Definition = item.Definition }] });

        await db.SaveChangesAsync(ct);
        var imported = await db.Versions.AsNoTracking().Where(x => codes.Contains(x.QuestionCode) && x.Version == 1)
            .Select(x => new BankSeedQuestion(x.QuestionCode, x.Version, x.Definition)).ToListAsync(ct);
        validate(new(seed.BankVersion, imported.ToArray()));
        var serialized = imported.ToDictionary(x => x.Code, x => JsonSerializer.Serialize(x.Definition, Store.Json), StringComparer.Ordinal);
        if (seed.Questions.Any(x => serialized[x.Code] != JsonSerializer.Serialize(x.Definition, Store.Json)))
            throw new InvalidOperationException("An imported version differs from its supplied source.");
    }
}

public sealed class QuestionSelectionHistoryService(Store db)
{
    public async Task<Dictionary<string, int>> RecentUse(string bankVersion, CancellationToken ct)
    {
        var recent = await db.SelectionHistory.Where(x => x.BankVersion == bankVersion && x.CompletedAt != null)
            .OrderByDescending(x => x.CompletedAt).ThenBy(x => x.ChallengeId).Take(100).Select(x => x.QuestionCodes).ToListAsync(ct);
        return recent.SelectMany(x => x).GroupBy(x => x, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);
    }

    public async Task<QuestionSnapshot> Last(Guid id, string bankVersion, DateTimeOffset now, IReadOnlyList<ChallengeQuestion> history,
        Func<IReadOnlySet<string>?, QuestionSnapshot> pick, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(716291006)", ct);
        var prefix = history.Select(x => x.Snapshot.Code).ToArray();
        var rejected = new HashSet<string>(StringComparer.Ordinal);
        var first = pick(null);
        var selected = first;
        var reused = true;
        for (var attempt = 0; attempt < 32; attempt++)
        {
            if (attempt > 0)
            {
                try { selected = pick(rejected); }
                catch (QuestionConfigurationException) { break; }
            }
            var candidateKey = Fingerprint([..prefix, selected.Code], ordered: false);
            if (!await db.SelectionHistory.AnyAsync(x => x.ReservationKey == candidateKey, ct))
            {
                reused = false;
                break;
            }
            rejected.Add(selected.Code);
        }
        if (reused) selected = first;
        string[] codes = [..prefix, selected.Code];
        var set = Fingerprint(codes, ordered: false);
        db.SelectionHistory.Add(new() { ChallengeId = id, BankVersion = bankVersion, QuestionCodes = codes, ReservedAt = now, ReusedSet = reused,
            SequenceFingerprint = Fingerprint(codes, ordered: true), SetFingerprint = set,
            ReservationKey = reused ? Fingerprint([set, id.ToString("N")], ordered: true) : set });
        return selected;
    }

    public static string Fingerprint(IEnumerable<string> codes, bool ordered) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', ordered ? codes : codes.Order(StringComparer.Ordinal)))));
}
