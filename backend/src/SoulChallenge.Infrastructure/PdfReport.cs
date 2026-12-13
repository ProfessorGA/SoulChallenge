using System.Text.RegularExpressions;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using SoulChallenge.Application;
using SoulChallenge.Domain;

namespace SoulChallenge.Infrastructure;

public sealed class ReportGenerationService : IReportGenerationService
{
    private static readonly Color Green = Color.FromRgb(22, 134, 93);
    private static readonly Color Blue = Color.FromRgb(57, 121, 214);
    private static readonly Color Gold = Color.FromRgb(231, 199, 106);
    private static readonly Color Navy = Color.FromRgb(8, 19, 35);
    private static readonly Color Track = Color.FromRgb(230, 238, 234);

    static ReportGenerationService() => GlobalFontSettings.FontResolver = new FontResolver();

    public byte[] Pdf(Challenge challenge, AnalysisReport report, IReadOnlyList<ChallengeQuestion> questions, IReadOnlyList<ReportRevision> revisions)
    {
        var doc = new Document();
        doc.Info.Title = "Soul Challenge | Confidential reflection report";
        doc.Info.Author = "Soul Challenge";
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font = new("Manrope", 9);
        normal.Font.Color = Navy;
        normal.ParagraphFormat.SpaceAfter = 5;
        var section = doc.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromPoint(54);
        section.PageSetup.BottomMargin = Unit.FromPoint(49);
        var footer = section.Footers.Primary.AddParagraph("SOUL CHALLENGE  /  CONFIDENTIAL                                  ");
        footer.Format.Font.Color = Green;
        footer.AddPageField();
        Heading(section, "SOUL CHALLENGE", Green, 13);
        Heading(section, "Confidential reflection report", Navy, 22);
        section.AddParagraph(challenge.ParticipantName + (string.IsNullOrEmpty(challenge.Title) ? "" : $"  ·  {challenge.Title}"));
        section.AddParagraph($"Report {report.Id:N}  ·  Challenge {challenge.Id:N}");
        section.AddParagraph($"Created {challenge.CreatedAt:yyyy-MM-dd HH:mm} UTC  ·  Generated {report.GeneratedAt:yyyy-MM-dd HH:mm} UTC");
        section.AddParagraph($"{report.Content.Answered} answered  ·  {report.Content.Skipped} skipped  ·  {report.Content.TimedOut} timed out");
        Heading(section, "Response coverage and questionnaire indices", Blue, 12);
        var table = section.AddTable();
        table.AddColumn(Unit.FromPoint(115));
        for (var i = 0; i < 10; i++) table.AddColumn(Unit.FromPoint(9));
        table.AddColumn(Unit.FromPoint(70));
        foreach (var d in report.Content.Dimensions)
        {
            var row = table.AddRow();
            row.Height = Unit.FromPoint(13);
            row.Cells[0].AddParagraph(Label(d.Category));
            for (var i = 1; i <= 10; i++)
                row.Cells[i].Shading.Color = d.Index >= i * 10 ? Green : Track;
            row.Cells[11].AddParagraph($"{d.Index?.ToString() ?? "—"}  ({d.Answered}/{d.Presented})");
        }
        section.AddParagraph("Parentheses show answered / presented. A dash means there were insufficient responses for interpretation.")
            .Format.SpaceBefore = 9;
        section.AddParagraph(report.Content.Limitation);
        section.AddPageBreak();
        Heading(section, "Submitted responses", Blue, 15);
        foreach (var q in questions)
        {
            var title = section.AddParagraph($"{q.Position}. {q.Snapshot.Definition.Text}");
            title.Format.Font.Bold = true;
            title.Format.KeepWithNext = true;
            var options = q.Selected.Select(id => q.Snapshot.Definition.Options.Single(o => o.Id == id).Text);
            section.AddParagraph($"{AssessmentAnalysisService.Reference(q)}  ·  {q.Status}  ·  {string.Join(" / ", options)}");
        }
        Observations(section, "Deterministic findings", report.Content.Observations);
        Observations(section, "Contextual comparisons", report.Content.Comparisons);
        if (report.Ai is { } ai)
        {
            Heading(section, "Optional AI-assisted reflection", Green, 13);
            section.AddParagraph(ai.ExecutiveSummary);
            foreach (var entry in ai.ExpressedValues.Concat(ai.ContextualObservations).Concat(ai.ReflectionTopics)
                .Concat(ai.FollowUpQuestions).Concat(ai.Limitations).Distinct()) section.AddParagraph(entry);
            section.AddParagraph($"Provider and model: {report.AiModel}  ·  Evidence: {string.Join(", ", ai.EvidenceReferences)}");
        }
        Heading(section, "Administrator notes", Green, 13);
        foreach (var rev in revisions.Where(r => r.Note is not null))
            section.AddParagraph($"{rev.At:yyyy-MM-dd HH:mm} UTC  ·  {rev.Note}");
        if (revisions.All(r => r.Note is null)) section.AddParagraph("No notes added.");
        Heading(section, "Assessment limitations", Green, 13);
        section.AddParagraph(report.Content.Limitation);
        section.AddParagraph($"Interpretation version {report.Content.Version}  ·  Review status {report.Status}");
        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        AddRadar(renderer, report.Content.Dimensions);
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static void AddRadar(PdfDocumentRenderer renderer, Dimension[] dimensions)
    {
        using var g = XGraphics.FromPdfPage(renderer.PdfDocument.Pages[0]);
        const double cx = 451, cy = 275, radius = 61;
        var faint = new XPen(XColor.FromArgb(184, 210, 201), .45);
        var mark = new XPen(XColor.FromArgb(22, 134, 93), 1.4);
        var font = new XFont("Manrope", 8);
        var ink = new XSolidBrush(XColor.FromArgb(8, 19, 35));
        var gold = new XSolidBrush(XColor.FromArgb((int)Gold.R, (int)Gold.G, (int)Gold.B));
        XPoint Point(int i, double amount)
        {
            var theta = i * Math.PI * 2 / dimensions.Length - Math.PI / 2;
            return new(cx + Math.Cos(theta) * radius * amount, cy + Math.Sin(theta) * radius * amount);
        }
        foreach (var step in new[] { .25, .5, .75, 1 })
            g.DrawPolygon(faint, Enumerable.Range(0, dimensions.Length).Select(i => Point(i, step)).ToArray());
        for (var i = 0; i < dimensions.Length; i++)
        {
            g.DrawLine(faint, new XPoint(cx, cy), Point(i, 1));
            var label = Point(i, 1.17);
            g.DrawString((i + 1).ToString(), font, ink, label, XStringFormats.Center);
            if (dimensions[i].Index is { } value)
            {
                var point = Point(i, value / 100d);
                g.DrawEllipse(mark, gold, point.X - 2, point.Y - 2, 4, 4);
                var next = (i + 1) % dimensions.Length;
                if (dimensions[next].Index is { } other) g.DrawLine(mark, point, Point(next, other / 100d));
            }
        }
        g.DrawString("Radar · categories in table order", font, ink, new XPoint(cx, 365), XStringFormats.Center);
    }

    private static void Observations(Section section, string title, Observation[] observations)
    {
        Heading(section, title, Green, 13);
        if (observations.Length == 0) section.AddParagraph("Insufficient responses for interpretation.");
        foreach (var item in observations)
        {
            section.AddParagraph(item.Interpretation + " [" + string.Join(", ", item.EvidenceReferences) + "]").Format.KeepWithNext = true;
            section.AddParagraph(item.Limitation + " " + item.ReflectionTopic);
        }
    }

    private static void Heading(Section s, string text, Color color, double size)
    {
        var paragraph = s.AddParagraph(text);
        paragraph.Format.Font.Bold = true;
        paragraph.Format.Font.Color = color;
        paragraph.Format.Font.Size = size;
        paragraph.Format.SpaceBefore = 8;
        paragraph.Format.KeepWithNext = true;
    }

    private static string Label(Category category) => Regex.Replace(category.ToString(), "(?<!^)[A-Z]", " $0");

    private sealed class FontResolver : IFontResolver
    {
        public byte[] GetFont(string faceName) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Seed", "fonts", faceName + ".ttf"));
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new(bold ? "Manrope-Bold" : "Manrope-Regular");
    }
}
