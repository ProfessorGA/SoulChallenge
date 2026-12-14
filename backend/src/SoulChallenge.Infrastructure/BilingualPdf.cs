using System.Globalization;
using System.Text.RegularExpressions;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using SoulChallenge.Application;
using SoulChallenge.Domain;

namespace SoulChallenge.Infrastructure;

internal static class BilingualPdf
{
    private static readonly SKColor Ink = new(8, 19, 35);
    private static readonly SKColor Accent = new(22, 134, 93);
    private static readonly SKColor Blue = new(57, 121, 214);
    private static readonly SKColor Border = new(220, 235, 227);

    public static byte[] Render(Challenge challenge, AnalysisReport report, IReadOnlyList<ChallengeQuestion> history,
        IReadOnlyList<ReportRevision> revisions, string language)
    {
        var summary = report.Content.SoulSummary!;
        var ml = language == "ml";
        string T(string en, string malayalam) => ml ? malayalam : en;
        string Local(BilingualText value) => T(value.En, value.Ml);
        using var stream = new MemoryStream();
        using var document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Author = "Soul Challenge", Title = "Soul Challenge — Soul Summary", Creation = report.GeneratedAt.UtcDateTime
        });
        using var layout = new PageLayout(document, T("CONFIDENTIAL", "രഹസ്യം"));
        layout.NewPage();
        layout.Text(Local(summary.Title), 24, Accent);
        layout.Text(challenge.ParticipantName, 18);
        layout.Text($"{T("Report", "റിപ്പോർട്ട്")} {report.Id:N}  ·  {report.GeneratedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC");
        layout.Text($"{T("Review status", "പരിശോധനാ നില")} · {ReviewStatus(report.Status, ml)}");
        layout.Text(T("Executive reflection", "പ്രധാന സംഗ്രഹം"), 15, Accent);
        layout.Text(Local(summary.Executive), 12);
        layout.Text(T("Completion and coverage", "പൂർത്തീകരണവും ഉത്തരക്കണക്കും"), 15, Accent);
        var c = report.Content;
        layout.Text(T($"{c.Answered} answered · {c.Skipped} skipped · {c.TimedOut} timed out · {c.Positions} presented",
            $"ഉത്തരം {c.Answered} · ഒഴിവാക്കിയത് {c.Skipped} · സമയം കഴിഞ്ഞത് {c.TimedOut} · ആകെ {c.Positions}"));
        foreach (var dim in summary.Coverage.Where(x => x.Presented > 0).OrderByDescending(x => x.Answered).Take(3))
            layout.Bar(Local(SoulSummaryGenerationService.Names[dim.Dimension]), dim.Answered, dim.Presented, Accent);
        layout.Text(Local(summary.Conclusion));
        layout.Text(Local(summary.Limitation), 10);

        layout.NewPage();
        layout.Text(T("Dimension coverage", "വിഷയങ്ങൾക്കുള്ള ഉത്തരങ്ങൾ"), 20, Accent);
        layout.Text(T("Answered / presented", "ഉത്തരം / ആകെ ചോദ്യങ്ങൾ"));
        foreach (var dim in summary.Coverage)
            layout.Bar(Local(SoulSummaryGenerationService.Names[dim.Dimension]), dim.Answered, dim.Presented, Blue);
        layout.Text(T("Expressed priorities", "പ്രകടിപ്പിച്ച മുൻഗണനകൾ"), 17, Accent);
        foreach (var p in summary.Priorities.Take(8)) layout.Bar(Local(p.Label), p.Items, c.Answered, Accent);
        layout.Text(T("A response can express more than one priority. The denominator is the submitted answered-item count.",
            "ഒരു ഉത്തരത്തിൽ ഒന്നിലധികം മുൻഗണനകൾ കാണാം. ഉത്തരം നൽകിയ ചോദ്യങ്ങളുടെ ആകെ എണ്ണമാണ് താരതമ്യത്തിനെടുക്കുന്നത്."), 10);

        layout.NewPage();
        Findings("Dimension findings", "വിഷയം തിരിച്ചുള്ള നിരീക്ഷണങ്ങൾ", summary.Dimensions.Where(x => x.Kind != "LimitedEvidence"));
        Findings("Expressed strengths", "പ്രകടമായ ഗുണങ്ങൾ", summary.Strengths);
        Findings("Contextual comparisons", "സാഹചര്യങ്ങൾ തമ്മിലുള്ള താരതമ്യം", summary.Comparisons);
        Findings("Areas to clarify", "കൂടുതൽ വ്യക്തത വേണ്ട വിഷയങ്ങൾ", summary.Clarifications);
        Findings("Reflection questions", "ചിന്തിക്കാനുള്ള ചോദ്യങ്ങൾ", summary.Reflections);
        if (revisions.SingleOrDefault(r => r.Id == report.DraftRevisionId)?.Commentary is { } commentary)
        {
            layout.Text(T("Participant-facing commentary", "പങ്കാളിക്കുള്ള അഡ്മിന്റെ അഭിപ്രായം"), 15, Accent);
            layout.Text(Local(commentary));
        }
        layout.Text(T("Private administrator notes", "അഡ്മിന്റെ സ്വകാര്യ കുറിപ്പുകൾ"), 15, Accent);
        foreach (var note in revisions.Where(r => !string.IsNullOrWhiteSpace(r.Note)))
            layout.Text($"{note.At.UtcDateTime:yyyy-MM-dd HH:mm} UTC · {note.Note}");

        layout.NewPage();
        layout.Text(T("Appendix — presented questions", "അനുബന്ധം — നൽകിയ ചോദ്യങ്ങൾ"), 19, Accent);
        foreach (var item in history)
        {
            var q = item.Snapshot.Definition;
            layout.KeepRoom(74);
            layout.Text($"{item.Position}. {T(q.Text, q.V3?.Malayalam ?? q.Text)}", 11);
            layout.Text($"{AssessmentAnalysisService.Reference(item)}  ·  {ResponseLabel(item.Status, ml)}", 9, Accent);
            foreach (var option in item.Selected.Select(id => q.Options.Single(o => o.Id == id)))
                layout.Text($"{option.Id}. {T(option.Text, option.Malayalam ?? option.Text)}", 10);
        }

        layout.Finish();
        return stream.ToArray();

        void Findings(string en, string malayalam, IEnumerable<SummaryFinding> findings)
        {
            var values = findings.ToArray();
            if (values.Length == 0) return;
            layout.KeepRoom(65);
            layout.Text(T(en, malayalam), 15, Accent);
            foreach (var value in values)
            {
                layout.Text(Local(value.Text));
                if (value.References.Length > 0) layout.Text(string.Join(" · ", value.References), 8, Blue);
            }
        }
    }

    private static string ReviewStatus(ReportStatus value, bool ml) => !ml ? Regex.Replace(value.ToString(), "(?<!^)[A-Z]", " $0") :
        value switch { ReportStatus.ApprovedForReveal => "പങ്കിടാൻ അംഗീകാരം ലഭിച്ചു", ReportStatus.Reviewed => "പരിശോധിച്ചു",
            ReportStatus.AwaitingReview => "പരിശോധന കാത്തിരിക്കുന്നു", _ => "തയ്യാറാക്കുന്നു" };

    private static string ResponseLabel(ResponseStatus value, bool ml) => !ml ? value.ToString() :
        value switch { ResponseStatus.Answered => "ഉത്തരം നൽകി", ResponseStatus.Skipped => "ഒഴിവാക്കി",
            ResponseStatus.TimedOut => "സമയം കഴിഞ്ഞു", _ => "അവതരിപ്പിച്ചു" };

    private sealed class PageLayout(SKDocument document, string confidentiality) : IDisposable
    {
        private const float Width = 595, Height = 842, Margin = 48;
        private readonly SKTypeface english = Font("Manrope-Regular");
        private readonly SKTypeface malayalam = Font("NotoSansMalayalam-Regular");
        private SKCanvas? canvas;
        private float y;
        private int page;
        private static SKTypeface Font(string name) =>
            SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Seed", "fonts", name + ".ttf"))
            ?? throw new InvalidOperationException($"Report font unavailable: {name}");

        public void NewPage()
        {
            if (canvas is not null) EndPage();
            canvas = document.BeginPage(Width, Height);
            using var border = new SKPaint { Color = Border, StrokeWidth = 1, IsAntialias = true };
            using var emblem = new SKPaint { Color = Accent, StrokeWidth = 1.7f, Style = SKPaintStyle.Stroke, IsAntialias = true };
            using var outline = new SKPathBuilder();
            outline.MoveTo(Margin + 8, 32);
            outline.LineTo(Margin + 17, 40);
            outline.LineTo(Margin + 8, 48);
            outline.LineTo(Margin, 40);
            outline.Close();
            using var path = outline.Detach();
            canvas.DrawPath(path, emblem);
            Draw("SOUL CHALLENGE", Margin + 25, 44, 10, Accent);
            canvas.DrawLine(Margin, 55, Width - Margin, 55, border);
            y = 78;
            page++;
        }

        public void KeepRoom(float points) { if (y + points > Height - 54) NewPage(); }

        public void Text(string value, float size = 11, SKColor? color = null)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var family = value.Any(c => c is >= '\u0d00' and <= '\u0d7f') ? malayalam : english;
            using var font = new SKFont(family, size);
            using var shaper = new SKShaper(family);
            foreach (var paragraph in value.Split('\n'))
            {
                var line = "";
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var candidate = line.Length == 0 ? word : $"{line} {word}";
                    if (line.Length > 0 && shaper.Shape(candidate, font).Width > Width - 2 * Margin)
                    {
                        Line(line, size, color ?? Ink);
                        line = word;
                    }
                    else line = candidate;
                    if (shaper.Shape(line, font).Width > Width - 2 * Margin)
                    {
                        var pending = "";
                        var elements = StringInfo.GetTextElementEnumerator(line);
                        while (elements.MoveNext())
                        {
                            var element = elements.GetTextElement();
                            if (pending.Length > 0 && shaper.Shape(pending + element, font).Width > Width - 2 * Margin)
                            { Line(pending, size, color ?? Ink); pending = ""; }
                            pending += element;
                        }
                        line = pending;
                    }
                }
                if (line.Length > 0) Line(line, size, color ?? Ink);
            }
            y += 6;
        }

        private void Line(string value, float size, SKColor color)
        {
            KeepRoom(size * 1.55f);
            Draw(value, Margin, y, size, color);
            y += size * 1.55f;
        }

        public void Bar(string label, int value, int total, SKColor color)
        {
            KeepRoom(35);
            Draw(label, Margin, y, 11, Ink);
            Draw($"{value} / {total}", Width - Margin - 45, y, 9, Ink);
            y += 6;
            using var track = new SKPaint { Color = Border, IsAntialias = true };
            using var fill = new SKPaint { Color = color, IsAntialias = true };
            var extent = Width - 2 * Margin;
            canvas!.DrawRoundRect(new SKRect(Margin, y, Margin + extent, y + 6), 3, 3, track);
            if (total > 0 && value > 0)
                canvas.DrawRoundRect(new SKRect(Margin, y, Margin + extent * value / total, y + 6), 3, 3, fill);
            y += 23;
        }

        private void Draw(string value, float x, float baseline, float size, SKColor color)
        {
            var family = value.Any(c => c is >= '\u0d00' and <= '\u0d7f') ? malayalam : english;
            using var font = new SKFont(family, size);
            using var shaper = new SKShaper(family);
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            canvas!.DrawShapedText(shaper, value, x, baseline, SKTextAlign.Left, font, paint);
        }

        private void EndPage()
        {
            Draw($"SOUL CHALLENGE   /   {confidentiality}", Margin, Height - 28, 9, Accent);
            Draw(page.ToString(CultureInfo.InvariantCulture), Width - Margin - 12, Height - 28, 9, Accent);
            document.EndPage();
            canvas = null;
        }

        public void Finish()
        {
            if (canvas is not null) EndPage();
            document.Close();
        }

        public void Dispose()
        {
            english.Dispose();
            malayalam.Dispose();
        }
    }
}
