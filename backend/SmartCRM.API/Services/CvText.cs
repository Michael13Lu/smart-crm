using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>The words of a CV, from which assistants write letters.</summary>
public static partial class CvText
{
    public const int Max = 20_000;
    private const long MaxXml = 20_000_000;
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>What the user pasted, else what a .docx says; null when neither can be read (a PDF, an old .doc).</summary>
    public static string? Of(JobCv cv) => cv.Text ?? (cv.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ? FromDocx(cv.Content) : null);

    /// <summary>Phones and emails are not needed for a letter, so assistants do not get them.</summary>
    public static string ForAssistants(string text) => Phone().Replace(Email().Replace(text, "[email hidden]"), "[phone hidden]");

    private static string? FromDocx(byte[] file)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file));
            if (zip.GetEntry("word/document.xml") is not { Length: <= MaxXml } entry) return null;
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = MaxXml });
            var document = XDocument.Load(reader);
            // Word writes a text box twice, the second time for old programs
            document.Descendants().Where(e => e.Name.LocalName == "Fallback").Remove();
            var text = new StringBuilder();
            foreach (var p in document.Descendants(W + "p"))
            {
                var line = string.Concat(p.Descendants().Where(e => e.Ancestors(W + "p").First() == p)
                    .Select(e => e.Name == W + "t" ? e.Value : e.Name == W + "tab" && e.Parent?.Name == W + "r" ? " " : e.Name == W + "br" ? "\n" : "")).Trim();
                if (line.Length > 0) text.Append(line).Append('\n');
                if (text.Length >= Max) break;
            }
            var all = text.ToString().Trim();
            return all.Length == 0 ? null : all.Length > Max ? all[..Max] : all;
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { return null; }
    }

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex Email();
    // Starts with 0 or +, so years such as 2015-2018 stay
    [GeneratedRegex(@"(?<![\d+])(\+\d|0\d)[\d\-‑–\s().]{5,}\d")]
    private static partial Regex Phone();
}
