using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace SmartFitness.Core.Rules;

public sealed record XlsxSheet(
    string Name,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<object?>> Rows);

/// <summary>
/// Bộ tạo tệp OOXML .xlsx thuần chuẩn bằng System.IO.Compression.ZipArchive.
/// Không phụ thuộc thư viện NuGet ngoài, hỗ trợ đầy đủ tiếng Việt Unicode (inlineStr).
/// </summary>
public static class SimpleXlsxBuilder
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly char[] InvalidSheetNameChars = [':', '\\', '/', '?', '*', '[', ']'];

    private const int StyleNormal = 0;
    private const int StyleHeader = 1;
    private const int StyleInteger = 2;
    private const int StyleDecimal = 3;

    public static byte[] Build(IReadOnlyList<XlsxSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        if (sheets.Count == 0)
        {
            throw new ArgumentException("Workbook phải có ít nhất một trang tính.", nameof(sheets));
        }

        var normalizedNames = NormalizeSheetNames(sheets.Select(s => s.Name).ToList());

        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteXmlEntry(archive, "[Content_Types].xml", writer => WriteContentTypes(writer, sheets.Count));
            WriteXmlEntry(archive, "_rels/.rels", WriteRootRelationships);
            WriteXmlEntry(archive, "xl/workbook.xml", writer => WriteWorkbook(writer, normalizedNames));
            WriteXmlEntry(archive, "xl/_rels/workbook.xml.rels", writer => WriteWorkbookRelationships(writer, sheets.Count));
            WriteXmlEntry(archive, "xl/styles.xml", WriteStyles);

            for (var i = 0; i < sheets.Count; i++)
            {
                var sheet = sheets[i];
                var sheetIndex = i + 1;
                WriteXmlEntry(
                    archive,
                    $"xl/worksheets/sheet{sheetIndex}.xml",
                    writer => WriteWorksheet(writer, sheet));
            }
        }

        return stream.ToArray();
    }

    private static void WriteXmlEntry(ZipArchive archive, string entryName, Action<XmlWriter> writeAction)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var entryStream = entry.Open();
        using var writer = XmlWriter.Create(entryStream, new XmlWriterSettings
        {
            Encoding = Utf8NoBom,
            Indent = false,
            CloseOutput = false
        });
        writer.WriteStartDocument(standalone: true);
        writeAction(writer);
        writer.WriteEndDocument();
        writer.Flush();
    }

    private static void WriteContentTypes(XmlWriter writer, int sheetCount)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/content-types";
        writer.WriteStartElement("Types", ns);

        writer.WriteStartElement("Default", ns);
        writer.WriteAttributeString("Extension", "rels");
        writer.WriteAttributeString("ContentType", "application/vnd.openxmlformats-package.relationships+xml");
        writer.WriteEndElement();

        writer.WriteStartElement("Default", ns);
        writer.WriteAttributeString("Extension", "xml");
        writer.WriteAttributeString("ContentType", "application/xml");
        writer.WriteEndElement();

        writer.WriteStartElement("Override", ns);
        writer.WriteAttributeString("PartName", "/xl/workbook.xml");
        writer.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        writer.WriteEndElement();

        writer.WriteStartElement("Override", ns);
        writer.WriteAttributeString("PartName", "/xl/styles.xml");
        writer.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
        writer.WriteEndElement();

        for (var i = 1; i <= sheetCount; i++)
        {
            writer.WriteStartElement("Override", ns);
            writer.WriteAttributeString("PartName", $"/xl/worksheets/sheet{i}.xml");
            writer.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteRootRelationships(XmlWriter writer)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        writer.WriteStartElement("Relationships", ns);
        writer.WriteStartElement("Relationship", ns);
        writer.WriteAttributeString("Id", "rId1");
        writer.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument");
        writer.WriteAttributeString("Target", "xl/workbook.xml");
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteWorkbook(XmlWriter writer, IReadOnlyList<string> sheetNames)
    {
        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string relNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        writer.WriteStartElement("workbook", ns);
        writer.WriteAttributeString("xmlns", "r", null, relNs);

        writer.WriteStartElement("sheets", ns);
        for (var i = 0; i < sheetNames.Count; i++)
        {
            writer.WriteStartElement("sheet", ns);
            writer.WriteAttributeString("name", sheetNames[i]);
            writer.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("r", "id", relNs, $"rId{i + 1}");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteWorkbookRelationships(XmlWriter writer, int sheetCount)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        writer.WriteStartElement("Relationships", ns);

        for (var i = 1; i <= sheetCount; i++)
        {
            writer.WriteStartElement("Relationship", ns);
            writer.WriteAttributeString("Id", $"rId{i}");
            writer.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet");
            writer.WriteAttributeString("Target", $"worksheets/sheet{i}.xml");
            writer.WriteEndElement();
        }

        writer.WriteStartElement("Relationship", ns);
        writer.WriteAttributeString("Id", $"rId{sheetCount + 1}");
        writer.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles");
        writer.WriteAttributeString("Target", "styles.xml");
        writer.WriteEndElement();

        writer.WriteEndElement();
    }

    private static void WriteStyles(XmlWriter writer)
    {
        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        writer.WriteStartElement("styleSheet", ns);

        // Fonts: 0 = regular, 1 = bold
        writer.WriteStartElement("fonts", ns);
        writer.WriteAttributeString("count", "2");

        WriteFont(writer, ns, bold: false, "FF0F172A");
        WriteFont(writer, ns, bold: true, "FF064E3B");
        writer.WriteEndElement();

        // Fills: 0 = none, 1 = gray125 (required by OOXML), 2 = header mint tint
        writer.WriteStartElement("fills", ns);
        writer.WriteAttributeString("count", "3");

        writer.WriteStartElement("fill", ns);
        writer.WriteStartElement("patternFill", ns);
        writer.WriteAttributeString("patternType", "none");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("fill", ns);
        writer.WriteStartElement("patternFill", ns);
        writer.WriteAttributeString("patternType", "gray125");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("fill", ns);
        writer.WriteStartElement("patternFill", ns);
        writer.WriteAttributeString("patternType", "solid");
        writer.WriteStartElement("fgColor", ns);
        writer.WriteAttributeString("rgb", "FFD1FAE5");
        writer.WriteEndElement();
        writer.WriteStartElement("bgColor", ns);
        writer.WriteAttributeString("indexed", "64");
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();

        // Borders: 0 = none
        writer.WriteStartElement("borders", ns);
        writer.WriteAttributeString("count", "1");
        writer.WriteStartElement("border", ns);
        writer.WriteElementString("left", ns, string.Empty);
        writer.WriteElementString("right", ns, string.Empty);
        writer.WriteElementString("top", ns, string.Empty);
        writer.WriteElementString("bottom", ns, string.Empty);
        writer.WriteElementString("diagonal", ns, string.Empty);
        writer.WriteEndElement();
        writer.WriteEndElement();

        // cellStyleXfs
        writer.WriteStartElement("cellStyleXfs", ns);
        writer.WriteAttributeString("count", "1");
        writer.WriteStartElement("xf", ns);
        writer.WriteAttributeString("numFmtId", "0");
        writer.WriteAttributeString("fontId", "0");
        writer.WriteAttributeString("fillId", "0");
        writer.WriteAttributeString("borderId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        // cellXfs: 0=Normal, 1=Header, 2=Integer (#,##0), 3=Decimal (0.00)
        writer.WriteStartElement("cellXfs", ns);
        writer.WriteAttributeString("count", "4");

        WriteCellXf(writer, ns, numFmtId: 0, fontId: 0, fillId: 0, applyFont: false, applyFill: false, applyNumberFormat: false);
        WriteCellXf(writer, ns, numFmtId: 0, fontId: 1, fillId: 2, applyFont: true, applyFill: true, applyNumberFormat: false);
        WriteCellXf(writer, ns, numFmtId: 3, fontId: 0, fillId: 0, applyFont: false, applyFill: false, applyNumberFormat: true);
        WriteCellXf(writer, ns, numFmtId: 2, fontId: 0, fillId: 0, applyFont: false, applyFill: false, applyNumberFormat: true);
        writer.WriteEndElement();

        // cellStyles
        writer.WriteStartElement("cellStyles", ns);
        writer.WriteAttributeString("count", "1");
        writer.WriteStartElement("cellStyle", ns);
        writer.WriteAttributeString("name", "Normal");
        writer.WriteAttributeString("xfId", "0");
        writer.WriteAttributeString("builtinId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteEndElement();
    }

    private static void WriteFont(XmlWriter writer, string ns, bool bold, string rgbColor)
    {
        writer.WriteStartElement("font", ns);
        if (bold)
        {
            writer.WriteElementString("b", ns, string.Empty);
        }

        writer.WriteStartElement("sz", ns);
        writer.WriteAttributeString("val", "11");
        writer.WriteEndElement();

        writer.WriteStartElement("color", ns);
        writer.WriteAttributeString("rgb", rgbColor);
        writer.WriteEndElement();

        writer.WriteStartElement("name", ns);
        writer.WriteAttributeString("val", "Calibri");
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteCellXf(
        XmlWriter writer,
        string ns,
        int numFmtId,
        int fontId,
        int fillId,
        bool applyFont,
        bool applyFill,
        bool applyNumberFormat)
    {
        writer.WriteStartElement("xf", ns);
        writer.WriteAttributeString("numFmtId", numFmtId.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("fontId", fontId.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("fillId", fillId.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("borderId", "0");
        writer.WriteAttributeString("xfId", "0");
        if (applyNumberFormat)
        {
            writer.WriteAttributeString("applyNumberFormat", "1");
        }

        if (applyFont)
        {
            writer.WriteAttributeString("applyFont", "1");
        }

        if (applyFill)
        {
            writer.WriteAttributeString("applyFill", "1");
        }

        writer.WriteEndElement();
    }

    private static void WriteWorksheet(XmlWriter writer, XlsxSheet sheet)
    {
        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        writer.WriteStartElement("worksheet", ns);
        writer.WriteStartElement("sheetData", ns);

        var rowNumber = 1;
        if (sheet.Headers.Count > 0)
        {
            writer.WriteStartElement("row", ns);
            writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
            for (var col = 0; col < sheet.Headers.Count; col++)
            {
                WriteInlineStringCell(writer, ns, GetCellRef(col, rowNumber), sheet.Headers[col], StyleHeader);
            }

            writer.WriteEndElement();
            rowNumber++;
        }

        foreach (var row in sheet.Rows)
        {
            writer.WriteStartElement("row", ns);
            writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
            for (var col = 0; col < row.Count; col++)
            {
                WriteValueCell(writer, ns, GetCellRef(col, rowNumber), row[col]);
            }

            writer.WriteEndElement();
            rowNumber++;
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteValueCell(XmlWriter writer, string ns, string cellRef, object? value)
    {
        switch (value)
        {
            case null:
                return;
            case int intVal:
                WriteNumberCell(writer, ns, cellRef, intVal.ToString(CultureInfo.InvariantCulture), StyleInteger);
                return;
            case long longVal:
                WriteNumberCell(writer, ns, cellRef, longVal.ToString(CultureInfo.InvariantCulture), StyleInteger);
                return;
            case decimal decVal:
                var decStyle = decVal == Math.Truncate(decVal) ? StyleInteger : StyleDecimal;
                WriteNumberCell(writer, ns, cellRef, decVal.ToString(CultureInfo.InvariantCulture), decStyle);
                return;
            case double dblVal when double.IsFinite(dblVal):
                var dblStyle = dblVal == Math.Truncate(dblVal) ? StyleInteger : StyleDecimal;
                WriteNumberCell(writer, ns, cellRef, dblVal.ToString(CultureInfo.InvariantCulture), dblStyle);
                return;
            case float fltVal when float.IsFinite(fltVal):
                var fltStyle = Math.Abs(fltVal - MathF.Truncate(fltVal)) < 0.0001f ? StyleInteger : StyleDecimal;
                WriteNumberCell(writer, ns, cellRef, fltVal.ToString(CultureInfo.InvariantCulture), fltStyle);
                return;
            case bool boolVal:
                WriteInlineStringCell(writer, ns, cellRef, boolVal ? "Có" : "Không", StyleNormal);
                return;
            default:
                WriteInlineStringCell(writer, ns, cellRef, value.ToString() ?? string.Empty, StyleNormal);
                return;
        }
    }

    private static void WriteNumberCell(XmlWriter writer, string ns, string cellRef, string formattedValue, int styleIndex)
    {
        writer.WriteStartElement("c", ns);
        writer.WriteAttributeString("r", cellRef);
        writer.WriteAttributeString("s", styleIndex.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("t", "n");
        writer.WriteElementString("v", ns, formattedValue);
        writer.WriteEndElement();
    }

    private static void WriteInlineStringCell(XmlWriter writer, string ns, string cellRef, string text, int styleIndex)
    {
        var sanitized = StripInvalidXmlChars(text);
        writer.WriteStartElement("c", ns);
        writer.WriteAttributeString("r", cellRef);
        writer.WriteAttributeString("s", styleIndex.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("t", "inlineStr");
        writer.WriteStartElement("is", ns);
        writer.WriteStartElement("t", ns);
        if (sanitized.Length > 0 && (char.IsWhiteSpace(sanitized[0]) || char.IsWhiteSpace(sanitized[^1])))
        {
            writer.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
        }

        writer.WriteString(sanitized);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static string GetCellRef(int columnIndex, int rowNumber)
    {
        var column = new StringBuilder();
        var current = columnIndex;
        while (current >= 0)
        {
            column.Insert(0, (char)('A' + (current % 26)));
            current = (current / 26) - 1;
        }

        return $"{column}{rowNumber.ToString(CultureInfo.InvariantCulture)}";
    }

    private static string StripInvalidXmlChars(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var hasInvalid = false;
        foreach (var ch in input)
        {
            if (IsInvalidXmlChar(ch))
            {
                hasInvalid = true;
                break;
            }
        }

        if (!hasInvalid)
        {
            return input;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (!IsInvalidXmlChar(ch))
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static bool IsInvalidXmlChar(char ch) =>
        ch < 0x20 && ch is not ('\t' or '\r' or '\n');

    private static List<string> NormalizeSheetNames(IReadOnlyList<string> rawNames)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(rawNames.Count);

        for (var i = 0; i < rawNames.Count; i++)
        {
            var cleaned = string.IsNullOrWhiteSpace(rawNames[i]) ? $"Sheet{i + 1}" : rawNames[i].Trim();
            foreach (var bad in InvalidSheetNameChars)
            {
                cleaned = cleaned.Replace(bad, ' ');
            }

            cleaned = cleaned.Trim();
            if (cleaned.Length == 0)
            {
                cleaned = $"Sheet{i + 1}";
            }

            if (cleaned.Length > 31)
            {
                cleaned = cleaned[..31].Trim();
            }

            var candidate = cleaned;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                var suffixText = $" ({suffix++})";
                var maxBase = Math.Max(1, 31 - suffixText.Length);
                candidate = (cleaned.Length > maxBase ? cleaned[..maxBase].Trim() : cleaned) + suffixText;
            }

            result.Add(candidate);
        }

        return result;
    }
}
