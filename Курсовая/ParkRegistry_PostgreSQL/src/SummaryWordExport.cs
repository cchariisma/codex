using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ParkRegistry;

internal static class SummaryWordExport
{
    private static readonly XNamespace Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly int[] ColumnWidths = [3900, 3492, 1680];

    private const string ContentTypes = """
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
        </Types>
        """;

    private const string PackageRelationships = """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
        </Relationships>
        """;

    public static void Save(string path, Summary report)
    {
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".parkregistry-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                WritePart(archive, "[Content_Types].xml", ContentTypes);
                WritePart(archive, "_rels/.rels", PackageRelationships);
                WritePart(archive, "word/document.xml", CreateDocument(report).ToString(SaveOptions.DisableFormatting));
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static XElement CreateDocument(Summary report)
    {
        var date = report.When.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        var borders = new[] { "top", "left", "bottom", "right", "insideH", "insideV" };
        var table = new XElement(Word + "tbl",
            new XElement(Word + "tblPr",
                new XElement(Word + "tblW", new XAttribute(Word + "w", ColumnWidths.Sum()), new XAttribute(Word + "type", "dxa")),
                new XElement(Word + "tblBorders", borders.Select(side =>
                    new XElement(Word + side, new XAttribute(Word + "val", "single"),
                        new XAttribute(Word + "sz", 4), new XAttribute(Word + "color", "B7C7D3")))),
                new XElement(Word + "tblLayout", new XAttribute(Word + "type", "fixed"))),
            new XElement(Word + "tblGrid", ColumnWidths.Select(width =>
                new XElement(Word + "gridCol", new XAttribute(Word + "w", width)))),
            Row("Тип оборудования", "Статус", "Количество", header: true),
            report.Groups.Select(row => Row(row.Type, row.Status, row.Count.ToString(CultureInfo.InvariantCulture))),
            Row("Всего устройств", "", report.Total.ToString(CultureInfo.InvariantCulture), total: true));

        return new XElement(Word + "document", new XAttribute(XNamespace.Xmlns + "w", Word),
            new XElement(Word + "body",
                Paragraph("Сводка по оборудованию", bold: true, fontSize: 32),
                Paragraph($"Место размещения — {report.Location}"),
                Paragraph($"Сформировано {date}"),
                table,
                new XElement(Word + "sectPr",
                    new XElement(Word + "pgSz", new XAttribute(Word + "w", 11906), new XAttribute(Word + "h", 16838)),
                    new XElement(Word + "pgMar", new XAttribute(Word + "top", 1417), new XAttribute(Word + "bottom", 1417),
                        new XAttribute(Word + "left", 1417), new XAttribute(Word + "right", 1417),
                        new XAttribute(Word + "header", 708), new XAttribute(Word + "footer", 708),
                        new XAttribute(Word + "gutter", 0)))));
    }

    private static XElement Row(string type, string status, string count, bool header = false, bool total = false)
    {
        var cells = new[] { type, status, count };
        return new XElement(Word + "tr",
            header ? new XElement(Word + "trPr", new XElement(Word + "tblHeader")) : null,
            cells.Select((text, index) =>
                new XElement(Word + "tc",
                    new XElement(Word + "tcPr",
                        new XElement(Word + "tcW", new XAttribute(Word + "w", ColumnWidths[index]), new XAttribute(Word + "type", "dxa")),
                        header ? new XElement(Word + "shd", new XAttribute(Word + "val", "clear"),
                            new XAttribute(Word + "fill", "EAF1F4")) : null),
                    Paragraph(text, bold: header || total, rightAlign: index == 2))));
    }

    private static XElement Paragraph(string text, bool bold = false, int? fontSize = null, bool rightAlign = false) =>
        new(Word + "p",
            rightAlign ? new XElement(Word + "pPr", new XElement(Word + "jc", new XAttribute(Word + "val", "right"))) : null,
            new XElement(Word + "r",
                bold || fontSize.HasValue ? new XElement(Word + "rPr",
                    bold ? new XElement(Word + "b") : null,
                    fontSize.HasValue ? new XElement(Word + "sz", new XAttribute(Word + "val", fontSize.Value)) : null) : null,
                new XElement(Word + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));

    private static void WritePart(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}
