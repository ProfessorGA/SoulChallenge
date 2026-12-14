using System.Text.RegularExpressions;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using SoulChallenge.Application;
using SoulChallenge.Domain;

namespace SoulChallenge.Infrastructure;

public sealed class ReportGenerationService : IReportGenerationService
{
    private static readonly Color Green = Color.FromRgb(22, 134, 93);
    private static readonly Color Blue = Color.FromRgb(57, 121, 214);
    private static readonly Color Present = Color.FromRgb(190, 215, 245);
    private static readonly Color Navy = Color.FromRgb(8, 19, 35);
    private static readonly Color Track = Color.FromRgb(230, 238, 234);

    static ReportGenerationService() => GlobalFontSettings.FontResolver = new FontResolver();

    public byte[] Pdf(Challenge challenge, AnalysisReport report, IReadOnlyList<ChallengeQuestion> questions, IReadOnlyList<ReportRevision> revisions,
        string language = "en")
    {
        if (report.Content.SoulSummary is not null)
            return BilingualPdf.Render(challenge, report, questions, revisions, language);
        var content = AssessmentAnalysisService.ForDisplay(report.Content, questions);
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
        section.AddParagraph($"Bank {content.BankVersion}  ·  {content.Positions} positions  ·  {content.Answered} answered  ·  {content.Skipped} skipped  ·  {content.TimedOut} timed out");
        Heading(section, "Response coverage by topic", Blue, 12);
        var table = section.AddTable();
        table.AddColumn(Unit.FromPoint(190));
        var maximum = content.Dimensions.Select(d => d.Presented).DefaultIfEmpty(0).Max();
        for (var i = 0; i < maximum; i++) table.AddColumn(Unit.FromPoint(8));
        table.AddColumn(Unit.FromPoint(50));
        foreach (var d in content.Dimensions.Where(d => d.Presented > 0))
        {
            var row = table.AddRow();
            row.Height = Unit.FromPoint(13);
            row.Cells[0].AddParagraph(Label(d.Category));
            for (var i = 1; i <= maximum; i++)
                row.Cells[i].Shading.Color = d.Answered >= i ? Green : d.Presented >= i ? Present : Track;
            row.Cells[maximum + 1].AddParagraph($"{d.Answered}/{d.Presented}");
        }
        section.AddParagraph("Counts show answered / presented. Each bar segment represents one question.").Format.SpaceBefore = 9;
        Heading(section, "Question formats", Blue, 12);
        foreach (var format in content.Formats ?? [])
            section.AddParagraph($"{Regex.Replace(format.Type.ToString(), "(?<!^)[A-Z]", " $0")}  ·  {format.Answered}/{format.Presented} answered");
        section.AddParagraph(content.Limitation);
        section.AddPageBreak();
        Heading(section, "Submitted responses", Blue, 15);
        foreach (var q in questions)
        {
            var title = section.AddParagraph($"{q.Position}. {q.Snapshot.Definition.Text}");
            title.Format.Font.Bold = true;
            title.Format.KeepWithNext = true;
            var options = q.Selected.Select(id => id + ". " + q.Snapshot.Definition.Options.Single(o => o.Id == id).Text);
            section.AddParagraph($"{AssessmentAnalysisService.Reference(q)}  ·  {q.Status}  ·  {string.Join(" / ", options)}");
        }
        Observations(section, "Stated priorities by item", content.Observations);
        Observations(section, "Contextual comparisons", content.Comparisons);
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
        section.AddParagraph(content.Limitation);
        section.AddParagraph($"Interpretation version {content.Version}  ·  Review status {report.Status}");
        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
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
