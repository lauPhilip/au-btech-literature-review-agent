using System.Text;
using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using FsCheck;
using FsCheck.Fluent;
using UglyToad.PdfPig;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #816, the two readers of text the model or a publisher wrote: <see cref="MermaidSanitizer"/> and
/// <see cref="PdfVisibleText"/>. The sanitizer's contract is in its comments and tests: any text gives "", or a diagram
/// that starts with a known header, and a flowchart's labels come out quoted. The PDF reader must not throw on any
/// document that PdfPig itself accepts, and must leave a page without hidden letters exactly as PdfPig reads it.
/// </summary>
public class MermaidPdfFuzzTests
{
    private static readonly string[] MermaidWords =
    {
        "graph TD", "graph", "flowchart LR", "flowchart", "subgraph s", "end", "End", "A", "B1", "end1", "-->", "---", "-.->", "==>", "<-->", "--x", "|", "|retry (3x)|",
        "[", "]", "(", ")", "{", "}", "[[", "]]", "((", "))", "([", "])", "{{", "}}", "[/", "/]", "[\\", "\\]", ">", "\"", "\"quoted\"", " & ", ";", "\n", "\r\n", "\n\n",
        "```mermaid", "```", "%%", "style A fill:#f00", "classDef c fill:#fff", "click A \"javascript:alert(1)\"", "<script>alert(1)</script>", "<br/>", "#quot;", "\\", "sequenceDiagram",
        "pie", "gantt", "A[x --> y]", "A[Cognitive MAS [1]]", "B2[OS-Layer Recovery (+20%) [4]]", " ", "  ", "\t", "direction TB", "linkStyle 0 stroke:red",
    };

    private static readonly Regex KnownHeader = new(@"^(graph|flowchart|sequenceDiagram|classDiagram|stateDiagram|erDiagram|gantt|pie|mindmap|timeline)\b", RegexOptions.IgnoreCase);

    private static Arbitrary<string> Diagrams() =>
        Arb.From(FsFuzz.Text(60, (6, Gen.Elements(MermaidWords)), (1, FsFuzz.GuardPiece), (2, FsFuzz.PlainPiece)), FsFuzz.Shrink);

    [Fact]
    public void AnyTextGivesNothingOrADiagramWithAKnownHeader()
    {
        FsFuzz.Check("MermaidSanitizer", Diagrams(), text =>
        {
            string clean = MermaidSanitizer.Sanitize(text);
            if (clean.Length == 0) return;
            Assert.Matches(KnownHeader, clean.Split('\n')[0].Trim());
            // Ordinal: the default comparison of Assert.DoesNotContain ignores characters such as U+FEFF.
            Assert.False(clean.Contains("```", StringComparison.Ordinal) || clean.Contains('\r') || clean.Contains("\n\n", StringComparison.Ordinal), "fence, carriage return or blank line");
        }, 3000);
    }

    [Fact]
    public void AFlowchartIsCleanedTheSameWayTwice()
    {
        FsFuzz.Check("MermaidSanitizer twice", Diagrams(), text =>
        {
            string once = MermaidSanitizer.Sanitize(text);
            Assert.Equal(once, MermaidSanitizer.Sanitize(once));
        }, 3000);
    }

    /// <summary>A PDF written by <see cref="TinyPdf"/> from a script, then damaged: bytes cut, cut out, repeated or replaced.</summary>
    public sealed record PdfCase(IReadOnlyList<string> Script, IReadOnlyList<ResponseMutation> Damage)
    {
        public byte[] Bytes
        {
            get
            {
                string pdf = Encoding.Latin1.GetString(TinyPdf.Write(string.Join("\n", Script)));
                foreach (var m in Damage)
                    pdf = m.Kind switch
                    {
                        "cut" => pdf[..(m.At % (pdf.Length + 1))],
                        "remove" => pdf.Remove(m.At % pdf.Length, Math.Min(1 + m.Value % 40, pdf.Length - m.At % pdf.Length)),
                        "insert" => pdf.Insert(m.At % (pdf.Length + 1), Pieces[m.Value % Pieces.Length]),
                        _ => Replaced(pdf, m),
                    };
                return Encoding.Latin1.GetBytes(pdf);
            }
        }

        private static string Replaced(string pdf, ResponseMutation m)
        {
            var (from, to) = Swaps[m.Value % Swaps.Length];
            int at = pdf.IndexOf(from, StringComparison.Ordinal);
            return at < 0 ? pdf : pdf[..at] + to + pdf[(at + from.Length)..];
        }

        public override string ToString() => $"script {Fuzz.Escape(string.Join("\n", Script))}, damage {string.Join(", ", Damage.Select(m => $"{m.Kind}({m.At}, {m.Value})"))}";
    }

    private static readonly string[] Pieces =
    {
        "/Rotate 90", "/CropBox [0 0 1 1]", "/CropBox [5 5 0 0]", "/MediaBox [0 0 0 0]", "/MediaBox [0 0 1e9 1e9]", "/BaseState /OFF", "/OC /L9 BDC", "EMC EMC EMC", "q q q q",
        "/Kids [3 0 R 3 0 R]", "1 0 0 1 1e40 0 cm", "0 0 0 0 0 0 cm", "-1 Tf", "99 Tr", "/OFF [99 0 R]", "/OCProperties 1 0 R", "<< /Type /OCG /Name () >>", "\u0000ÿ", "BT ET BT",
    };

    private static readonly (string From, string To)[] Swaps =
    {
        ("/OFF [7 0 R]", "/OFF [7 0 R 7 0 R]"), ("/OFF [7 0 R]", "/OFF 7"), ("/OCGs [7 0 R 8 0 R]", "/OCGs [9 0 R]"), ("/Kids [3 0 R]", "/Kids [2 0 R]"), ("/Count 1", "/Count 99"),
        ("/Length", "/Lengt"), ("/Type /Catalog", "/Type /Pages"), ("/BaseFont /Helvetica", "/BaseFont /Nothing"), ("/D <<", "/D 7 <<"), ("/Name (Hidden layer)", "/Name 5"),
        ("/MediaBox [0 0 612 792]", "/MediaBox [612 792 0 0]"), ("/Properties << /L0 7 0 R /L1 8 0 R >>", "/Properties 3 0 R"), ("/Width 1", "/Width -1"),
    };

    private static readonly string[] ScriptLines =
    {
        "text 12 72 700 Agent loops keep a running summary.", "text 0.5 72 650 tiny", "text 12 -3000 650 off the page", "text 0 72 650 zero size", "text 12 72 650 (unbalanced \\ ) (",
        "colour 255 255 255", "colour 0 0 0", "colour 250 250 250", "colour 20 20 60", "mode 0", "mode 3", "mode 7", "mode 2", "box 0 0 612 792", "box 60 600 300 60", "box 0 0 0 0",
        "image 60 600 300 60", "image 0 0 612 792", "image 0 0 0 0", "layer off", "layer on", "layer end", "layer end", "text 9 72 760 Journal of Agent Studies, vol. 3",
    };

    private static Arbitrary<PdfCase> Pdfs()
    {
        var damage = Gen.Elements("cut", "remove", "insert", "swap").SelectMany(k => Gen.Choose(0, 4000).SelectMany(at => Gen.Choose(0, 1000).Select(v => new ResponseMutation(k, at, v))));
        var gen = Gen.Sized(size => Gen.Choose(1, Math.Max(1, Math.Min(size, 10)))).SelectMany(n => Gen.ArrayOf(Gen.Elements(ScriptLines), n)
            .SelectMany(script => Gen.Sized(size => Gen.Choose(0, Math.Min(size, 3))).SelectMany(d => Gen.ArrayOf(damage, d).Select(ms => new PdfCase(script, ms)))));
        return Arb.From(gen, c => ShrinkPdf(c));
    }

    private static IEnumerable<PdfCase> ShrinkPdf(PdfCase c)
    {
        for (int i = 0; i < c.Damage.Count; i++) yield return c with { Damage = c.Damage.Where((_, j) => j != i).ToArray() };
        for (int i = 0; c.Script.Count > 1 && i < c.Script.Count; i++) yield return c with { Script = c.Script.Where((_, j) => j != i).ToArray() };
    }

    [Fact]
    public void ADocumentPdfPigAcceptsIsReadWithoutAnExceptionAndAPageWithNothingHiddenStaysAsPdfPigReadsIt()
    {
        int accepted = 0;
        FsFuzz.Check("PdfVisibleText", Pdfs(), c =>
        {
            PdfDocument document;
            List<UglyToad.PdfPig.Content.Page> pages;
            try
            {
                document = PdfDocument.Open(c.Bytes);
                pages = document.GetPages().ToList();
                foreach (var page in pages) { _ = page.Text; _ = page.Letters.Count; _ = page.CropBox; }
            }
            catch (Exception) { return; } // PdfPig itself does not accept the document: not ours to read
            using (document)
            {
                accepted++;
                var off = PdfVisibleText.OffLayers(document);
                foreach (var page in pages)
                {
                    var read = PdfVisibleText.Read(page, off);
                    Assert.True(read.HiddenParts >= 0);
                    if (read.HiddenParts == 0) { Assert.Equal(page.Text, read.Text); Assert.Equal("", read.Hidden); }
                }
                Assert.Equal(pages.Count, PdfVisibleText.Pages(document).Count());
            }
        }, 400, c => c.ToString());
        Assert.True(accepted > 20, $"only {accepted} of the damaged documents were accepted by PdfPig, so the property says little");
    }
}
