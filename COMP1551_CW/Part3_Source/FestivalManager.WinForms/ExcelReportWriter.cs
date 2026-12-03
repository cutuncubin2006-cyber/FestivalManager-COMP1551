
// Spreadsheet cells are strongly typed and text is always written as literal inline strings,
// which prevents formula interpretation of untrusted task names, contact details and notes.
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace FestivalManager.WinFormsApp;

internal enum ExcelColumnType { Text, Number, DateTime, Amount, WrappedText }
internal sealed record ExcelColumn(string Header, double Width, ExcelColumnType Type = ExcelColumnType.Text);

internal static class ExcelReportWriter
{
    private const string SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Validate the report schema and materialise the supplied rows
    // before packaging the workbook. Write the required OpenXML parts
    // into a ZIP archive so Excel-compatible software can open the
    // result without an external spreadsheet automation dependency.
    /// <summary>Save a formatted single-sheet workbook that opens in Excel, WPS or LibreOffice.</summary>
    public static void Write(string fileName, string title, string description,
        IReadOnlyList<ExcelColumn> columns, IEnumerable<object?[]> values)
    {
        // Reject a schema outside the supported single-letter column range.
        // This protects address generation and avoids writing a workbook
        // with unsupported column identifiers.
        if (columns.Count is < 1 or > 26)
            throw new ArgumentException("The report must have 1 to 26 columns.", nameof(columns));

        // Materialize before creating a file, so failures do not leave behind a partial workbook.
        // Materialise the row enumeration once before writing any output.
        // Verify each row's width against the declared column schema to
        // prevent misaligned worksheet cells.
        var records = values.ToList();
        foreach (var record in records)
            if (record.Length != columns.Count)
                throw new ArgumentException("A report row has an unexpected number of columns.", nameof(values));

        // Open the destination for writing and package the workbook as a ZIP
        // archive. Deterministic disposal finalises compressed entries and
        // closes the output file.
        using var stream = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.None);
        using var package = new ZipArchive(stream, ZipArchiveMode.Create);
        WriteEntry(package, "[Content_Types].xml", ContentTypes);
        WriteEntry(package, "_rels/.rels", RootRelationships);
        WriteEntry(package, "xl/workbook.xml", WorkbookXml);
        WriteEntry(package, "xl/_rels/workbook.xml.rels", WorkbookRelationships);
        WriteEntry(package, "xl/styles.xml", StylesXml);
        WriteSheet(package, title, description, columns, records);
    }

    // Stream the worksheet XML with frozen headings, column widths,
    // typed cells and consistent styles. Keep report metadata above the
    // data table, and use the declared column types to distinguish
    // numeric or date values from ordinary user-entered text.
    private static void WriteSheet(ZipArchive zip, string title, string description,
        IReadOnlyList<ExcelColumn> columns, IReadOnlyList<object?[]> data)
    {
        // Create the worksheet package part and write directly to its
        // stream. XmlWriter handles XML escaping for the report data instead
        // of concatenating untrusted values into markup.
        var entry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false), Indent = true, CloseOutput = false
        });
        writer.WriteStartDocument();
        writer.WriteStartElement("worksheet", SpreadsheetNs);

        // Define worksheet view settings before writing the data. Freeze the
        // first four rows so the column headings remain visible while a user
        // scrolls through a long report.
        writer.WriteStartElement("sheetViews", SpreadsheetNs);
        writer.WriteStartElement("sheetView", SpreadsheetNs);
        writer.WriteAttributeString("workbookViewId", "0");
        writer.WriteAttributeString("zoomScale", "90");
        writer.WriteStartElement("pane", SpreadsheetNs);
        writer.WriteAttributeString("ySplit", "4");
        writer.WriteAttributeString("topLeftCell", "A5");
        writer.WriteAttributeString("activePane", "bottomLeft");
        writer.WriteAttributeString("state", "frozen");
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();

        // Declare the baseline row height for the sheet. Individual report
        // rows can override that default when titles or wrapped text need
        // additional space.
        writer.WriteStartElement("sheetFormatPr", SpreadsheetNs);
        writer.WriteAttributeString("defaultRowHeight", "21");
        writer.WriteEndElement();

        // Describe column widths in the same sequence as the report schema.
        // The exported workbook therefore opens with meaningful widths
        // without requiring the operator to resize every column manually.
        writer.WriteStartElement("cols", SpreadsheetNs);
        // Translate the declared report column positions into Excel's
        // one-based coordinates. Use the schema order consistently for both
        // column metadata and the heading row.
        for (int index = 0; index < columns.Count; index++)
        {
            writer.WriteStartElement("col", SpreadsheetNs);
            writer.WriteAttributeString("min", (index + 1).ToString(Invariant));
            writer.WriteAttributeString("max", (index + 1).ToString(Invariant));
            writer.WriteAttributeString("width", Math.Clamp(columns[index].Width, 8, 65).ToString("0.##", Invariant));
            writer.WriteAttributeString("customWidth", "1");
            writer.WriteEndElement();
        }
        writer.WriteEndElement();

        // Begin the tabular worksheet content after the view and column
        // definitions. Write the report title and description before the
        // actual header and records.
        writer.WriteStartElement("sheetData", SpreadsheetNs);
        OpenRow(writer, 1, 32);
        TextCell(writer, "A1", title, 9);
        writer.WriteEndElement();
        OpenRow(writer, 2, 25);
        TextCell(writer, "A2", description, 10);
        writer.WriteEndElement();
        OpenRow(writer, 4, 34);
        // Translate the declared report column positions into Excel's
        // one-based coordinates. Use the schema order consistently for both
        // column metadata and the heading row.
        for (int index = 0; index < columns.Count; index++)
            TextCell(writer, $"{ColumnName(index)}4", columns[index].Header.ToUpperInvariant(), 1);
        writer.WriteEndElement();

        // Start the actual report rows below the title, description and
        // column headings. Each row uses the declared column types to choose
        // the appropriate value representation and style.
        for (int row = 0; row < data.Count; row++)
        {
            int rowNumber = row + 5;
            var anyNotes = columns.Any(c => c.Type == ExcelColumnType.WrappedText);
            OpenRow(writer, rowNumber, anyNotes ? 39 : 27);
            for (int column = 0; column < columns.Count; column++)
            {
                var cellReference = ColumnName(column) + rowNumber.ToString(Invariant);
                var value = data[row][column];
                var alternate = row % 2 == 1;
                // Select the cell writer from the declared type and actual value.
                // Dates and monetary amounts can remain numeric, while ordinary text
                // is written as inline strings.
                switch (columns[column].Type)
                {
                    case ExcelColumnType.DateTime when value is DateTime date:
                        NumericCell(writer, cellReference, date.ToOADate().ToString("R", Invariant), alternate ? 6 : 2);
                        break;
                    case ExcelColumnType.Number when value is not null:
                        NumericCell(writer, cellReference, Convert.ToString(value, Invariant) ?? "0", alternate ? 7 : 3);
                        break;
                    case ExcelColumnType.Amount when value is not null:
                        NumericCell(writer, cellReference, Convert.ToString(value, Invariant) ?? "0", alternate ? 8 : 4);
                        break;
                    case ExcelColumnType.WrappedText:
                        TextCell(writer, cellReference, Convert.ToString(value, Invariant) ?? "", alternate ? 12 : 11);
                        break;
                    default:
                        TextCell(writer, cellReference, Convert.ToString(value, Invariant) ?? "", alternate ? 5 : 0);
                        break;
                }
            }
            writer.WriteEndElement();
        }
        writer.WriteEndElement(); // sheetData

        // Merged title/subtitle and filters for quick browsing of exported tasks.
        // Derive the final column address from the validated schema size.
        // The same address can be reused for merged title ranges and the
        // report filter range.
        var lastColumn = ColumnName(columns.Count - 1);
        // Merge the title and description cells across the report width.
        // Their metadata remains visually separate from the independently
        // addressable data cells.
        writer.WriteStartElement("mergeCells", SpreadsheetNs);
        writer.WriteAttributeString("count", "2");
        foreach (var range in new[] { $"A1:{lastColumn}1", $"A2:{lastColumn}2" })
        {
            writer.WriteStartElement("mergeCell", SpreadsheetNs);
            writer.WriteAttributeString("ref", range);
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
        // Add data-range metadata only when actual rows exist. This avoids
        // declaring a filter range that extends into nonexistent data
        // records.
        if (data.Count > 0)
        {
            writer.WriteStartElement("autoFilter", SpreadsheetNs);
            writer.WriteAttributeString("ref", $"A4:{lastColumn}{data.Count + 4}");
            writer.WriteEndElement();
        }
        // Define worksheet print margins separately from the on-screen cell
        // widths. Spreadsheet software can use these settings when the
        // report is printed or exported again.
        writer.WriteStartElement("pageMargins", SpreadsheetNs);
        writer.WriteAttributeString("left", "0.3");
        writer.WriteAttributeString("right", "0.3");
        writer.WriteAttributeString("top", "0.6");
        writer.WriteAttributeString("bottom", "0.6");
        writer.WriteAttributeString("header", "0.3");
        writer.WriteAttributeString("footer", "0.3");
        writer.WriteEndElement();
        writer.WriteEndElement(); // worksheet
        writer.WriteEndDocument();
    }

    // Begin a worksheet row with an explicit row number and custom
    // height. The calling code closes the row after writing its cells,
    // keeping the sheet data properly nested and allowing wrapped values
    // more room.
    private static void OpenRow(XmlWriter xml, int rowNumber, int height)
    {
        xml.WriteStartElement("row", SpreadsheetNs);
        xml.WriteAttributeString("r", rowNumber.ToString(Invariant));
        xml.WriteAttributeString("ht", height.ToString(Invariant));
        xml.WriteAttributeString("customHeight", "1");
    }

    // Write an inline string rather than a spreadsheet formula. Escape
    // XML content through XmlWriter and preserve whitespace so
    // user-entered names and notes remain literal data in the exported
    // workbook.
    private static void TextCell(XmlWriter xml, string address, string text, int style)
    {
        xml.WriteStartElement("c", SpreadsheetNs);
        xml.WriteAttributeString("r", address);
        xml.WriteAttributeString("s", style.ToString(Invariant));
        xml.WriteAttributeString("t", "inlineStr");
        xml.WriteStartElement("is", SpreadsheetNs);
        xml.WriteStartElement("t", SpreadsheetNs);
        xml.WriteAttributeString("space", "http://www.w3.org/XML/1998/namespace", "preserve");
        // Excel cells are limited to 32,767 UTF-16 code units.
        // XmlWriter escapes XML metacharacters, and literal inline strings
        // are never evaluated as formulas by the spreadsheet application.
        // Respect Excel's maximum cell-text length and write the value
        // through the XML API. This preserves a valid inline string even
        // when the original text is longer than the supported cell capacity.
        xml.WriteString(text.Length > 32767 ? text[..32767] : text);
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    // Write a numeric worksheet cell with its style and invariant
    // representation. Unlike inline text, this permits spreadsheet
    // software to sort, format and calculate with the exported amount or
    // date serial.
    private static void NumericCell(XmlWriter xml, string address, string number, int style)
    {
        xml.WriteStartElement("c", SpreadsheetNs);
        xml.WriteAttributeString("r", address);
        xml.WriteAttributeString("s", style.ToString(Invariant));
        xml.WriteStartElement("v", SpreadsheetNs);
        xml.WriteString(number);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    // Convert a zero-based index to the corresponding single-letter
    // Excel column. The public writer restricts the column count to 26,
    // so multi-letter addresses are not needed for this report format.
    private static string ColumnName(int index) => ((char)('A' + index)).ToString();

    // Add one XML package part to the archive using UTF-8 without a byte
    // order mark. Dispose the writer after writing the part so its
    // compressed contents are flushed before the workbook archive
    // closes.
    private static void WriteEntry(ZipArchive archive, string name, string contents)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(contents);
    }

    // Define the static package metadata required by spreadsheet
    // applications. The following raw XML literals describe fixed
    // workbook parts rather than user-entered report values.
    private const string ContentTypes = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
          <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
        </Types>
        """;

    private const string RootRelationships = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private const string WorkbookXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <bookViews><workbookView/></bookViews>
          <sheets><sheet name="Festival report" sheetId="1" r:id="rId1"/></sheets>
        </workbook>
        """;

    private const string WorkbookRelationships = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
          <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
        </Relationships>
        """;

    // Fonts, fills and formats: navy header, mint amounts, light alternating rows,
    // actual Excel date values, and wrapping on Notes/Details columns.
    private const string StylesXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="2">
            <numFmt numFmtId="164" formatCode="yyyy-mm-dd hh:mm"/>
            <numFmt numFmtId="165" formatCode="#,##0.00"/>
          </numFmts>
          <fonts count="4">
            <font><sz val="10"/><name val="Segoe UI"/><color rgb="FF24364B"/></font>
            <font><b/><sz val="10"/><name val="Segoe UI"/><color rgb="FFFFFFFF"/></font>
            <font><b/><sz val="16"/><name val="Segoe UI"/><color rgb="FF10233E"/></font>
            <font><sz val="10"/><name val="Segoe UI"/><color rgb="FF667B91"/></font>
          </fonts>
          <fills count="5">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FF10233E"/><bgColor indexed="64"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFF2F6FA"/><bgColor indexed="64"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFEBF8F5"/><bgColor indexed="64"/></patternFill></fill>
          </fills>
          <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="13">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFill="1" applyFont="1" applyAlignment="1"><alignment vertical="center" indent="1"/></xf>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="1" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
            <xf numFmtId="165" fontId="0" fillId="4" borderId="0" xfId="0" applyFill="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
            <xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="164" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1" applyNumberFormat="1" applyAlignment="1"><alignment vertical="center"/></xf>
            <xf numFmtId="1" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
            <xf numFmtId="165" fontId="0" fillId="4" borderId="0" xfId="0" applyFill="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
            <xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"><alignment vertical="center"/></xf>
            <xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1"><alignment vertical="center"/></xf>
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
            <xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
          </cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;
}
