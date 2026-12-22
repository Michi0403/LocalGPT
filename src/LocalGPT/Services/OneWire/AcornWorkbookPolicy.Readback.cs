using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.OneWire;

/// <summary>Checks the contents read back from generated worksheets.</summary>
public sealed partial class AcornWorkbookPolicy
{
    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string OfficeNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string SheetPart = "xl/worksheets/sheet1.xml";

    // Keep an unambiguous ordered sequence of typed tuples. Empty row/column padding lives in the bounds.
    private sealed class WorksheetDigest : IDisposable
    {
        private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public WorksheetDigest(string name, int rows, int columns) =>
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { name, rows, columns }));

        public void Append(string address, string type, string value, string? formula = null) =>
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { address, type, value, formula }));

        public string Finish() => Convert.ToHexString(hash.GetHashAndReset());
        public void Dispose() => hash.Dispose();
    }

    private string Address(int row, int column)
    {
        try
        {
            return (column <= 26 ? "" : ((char)('A' + (column - 1) / 26 - 1)).ToString()) +
        (char)('A' + (column - 1) % 26) + row.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.Address failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool MatchesWorksheet(AcornDecision decision, PublisherDocumentDeliveryStore.WorkbookReadback receipt, byte[] bytes)
    {
        try
        {
            // Historical deliveries have only the authenticated file and input hashes. Never upgrade their verdict.
            if (decision.PolicyRevision == "acorn/workbook-configured-v1")
                return decision.Contract.ExpectedWorksheetSha256 is null;
            if (decision.PolicyRevision != Revision || decision.Contract.ExpectedWorksheetSha256 is not { Length: 64 } expected ||
                receipt.RowCount is < 1 or > 256 || receipt.ColumnCount is < 1 or > 64 ||
                receipt.PopulatedCellCount is < 1 or > 8192 || receipt.FormulaCount < 0 ||
                receipt.FormulaCount > receipt.PopulatedCellCount || receipt.SheetName.Length is < 1 or > 31)
                return false;
            try
            {
                using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
                if (!HasSingleWorksheet(archive, receipt.SheetName)) return false;
                using var sheet = new WorksheetDigest(receipt.SheetName, receipt.RowCount, receipt.ColumnCount);
                using var reader = OpenPart(archive, SheetPart, 32 * 1024 * 1024);
                return ReadCells(reader, receipt, sheet) && sheet.Finish() == expected;
            }
            catch (Exception error) when (error is InvalidDataException or IOException or XmlException or InvalidOperationException
                or NotSupportedException or ArgumentException or OverflowException)
            {
                return false;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.MatchesWorksheet failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private XmlReader OpenPart(ZipArchive archive, string name, int limit)
    {
        try
        {
            var entry = archive.GetEntry(name);
            if (entry is null || entry.Length <= 0 || entry.Length > limit)
                throw new InvalidDataException("A required XLSX part is missing or outside the typed workbook limits.");
            return XmlReader.Create(entry.Open(), new XmlReaderSettings
            {
                CloseInput = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit
            });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.OpenPart failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Only the single-sheet inline-string package produced by PublisherStudio typed-v1 is supported.
    // Follow both relationships so an unrelated sheet at the expected ZIP path cannot satisfy the check.
    private bool HasSingleWorksheet(ZipArchive archive, string name)
    {
        try
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in archive.Entries)
                if (!names.Add(part.FullName) || part.FullName is not ("[Content_Types].xml" or "_rels/.rels" or
                    "xl/workbook.xml" or "xl/_rels/workbook.xml.rels" or SheetPart or "xl/styles.xml" or
                    "docProps/core.xml" or "docProps/app.xml"))
                    return false;

            XElement Read(string path)
            {
                using var xml = OpenPart(archive, path, 64 * 1024);
                return XDocument.Load(xml).Root!;
            }

            XNamespace main = MainNs, rel = PackageNs, office = OfficeNs;
            XNamespace content = "http://schemas.openxmlformats.org/package/2006/content-types";
            var types = Read("[Content_Types].xml");
            const string prefix = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
            bool HasType(string part, string suffix) =>
                (string?)types.Elements(content + "Override").Single(x => (string?)x.Attribute("PartName") == "/" + part)
                    .Attribute("ContentType") == prefix + suffix;
            if (types.Name != content + "Types" || !HasType("xl/workbook.xml", "sheet.main+xml") ||
                !HasType(SheetPart, "worksheet+xml")) return false;

            string? Relationship(string part, string type, string target)
            {
                var root = Read(part);
                var links = root.Elements(rel + "Relationship").ToArray();
                if (root.Name != rel + "Relationships" || links.Any(x => x.Attribute("TargetMode") is not null) ||
                    links.Select(x => (string?)x.Attribute("Id")).Distinct(StringComparer.Ordinal).Count() != links.Length)
                    return null;
                var link = links.Single(x => (string?)x.Attribute("Type") == OfficeNs + "/" + type);
                return (string?)link.Attribute("Target") == target ? (string?)link.Attribute("Id") : null;
            }

            if (string.IsNullOrEmpty(Relationship("_rels/.rels", "officeDocument", "xl/workbook.xml"))) return false;
            var id = Relationship("xl/_rels/workbook.xml.rels", "worksheet", "worksheets/sheet1.xml");
            var book = Read("xl/workbook.xml");
            var sheet = book.Elements(main + "sheets").Single().Elements().Single();
            return book.Name == main + "workbook" && sheet.Name == main + "sheet" &&
                !string.IsNullOrEmpty(id) && (string?)sheet.Attribute(office + "id") == id &&
                (string?)sheet.Attribute("name") == name && (string?)sheet.Attribute("state") is null or "visible";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.HasSingleWorksheet failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool ReadCells(XmlReader xml, PublisherDocumentDeliveryStore.WorkbookReadback receipt, WorksheetDigest sheet)
    {
        try
        {
            xml.ReadStartElement("worksheet", MainNs);
            var bounds = false;
            var data = false;
            while (xml.MoveToContent() == XmlNodeType.Element)
            {
                if (xml.NamespaceURI != MainNs) return false;
                switch (xml.LocalName)
                {
                    case "dimension":
                        if (bounds || xml.GetAttribute("ref") != "A1:" + Address(receipt.RowCount, receipt.ColumnCount)) return false;
                        bounds = true;
                        xml.Skip();
                        break;
                    case "sheetViews" or "sheetFormatPr" or "pageMargins":
                        xml.Skip();
                        break;
                    case "sheetData":
                        if (data || !bounds || xml.IsEmptyElement) return false;
                        data = true;
                        if (!ReadRows(xml, receipt, sheet)) return false;
                        break;
                    default:
                        return false;
                }
            }
            xml.ReadEndElement();
            return data && xml.MoveToContent() == XmlNodeType.None;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.ReadCells failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool ReadRows(XmlReader xml, PublisherDocumentDeliveryStore.WorkbookReadback receipt, WorksheetDigest sheet)
    {
        try
        {
            int rows = 0, cells = 0, formulas = 0;
            xml.ReadStartElement("sheetData", MainNs);
            while (xml.MoveToContent() == XmlNodeType.Element)
            {
                if (++rows > receipt.RowCount || xml.AttributeCount != 1 ||
                    xml.GetAttribute("r") != rows.ToString(CultureInfo.InvariantCulture)) return false;
                var empty = xml.IsEmptyElement;
                xml.ReadStartElement("row", MainNs);
                if (empty) continue;
                var previous = 0;
                while (xml.MoveToContent() == XmlNodeType.Element)
                {
                    var address = xml.GetAttribute("r");
                    var type = xml.GetAttribute("t");
                    if (++cells > receipt.PopulatedCellCount || xml.AttributeCount != 2 || xml.IsEmptyElement ||
                        type is not ("inlineStr" or "n" or "b") || address is null ||
                        !TryAddress(address, out var row, out var column) || row != rows ||
                        column <= previous || column > receipt.ColumnCount) return false;
                    previous = column;
                    if (!ReadCell(xml, sheet, address, type, ref formulas)) return false;
                }
                xml.ReadEndElement();
            }
            xml.ReadEndElement();
            return rows == receipt.RowCount && cells == receipt.PopulatedCellCount && formulas == receipt.FormulaCount;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.ReadRows failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool ReadCell(XmlReader xml, WorksheetDigest sheet, string address, string type, ref int formulas)
    {
        try
        {
            xml.ReadStartElement("c", MainNs);
            string? formula = null;
            string value;
            if (type == "inlineStr")
            {
                xml.ReadStartElement("is", MainNs);
                value = xml.ReadElementContentAsString("t", MainNs);
                xml.MoveToContent();
                xml.ReadEndElement();
            }
            else
            {
                if (xml.IsStartElement("f", MainNs))
                {
                    if (type != "n" || xml.HasAttributes) return false;
                    formulas++;
                    formula = xml.ReadElementContentAsString();
                    if (formula.Length > 20) return false;
                }
                value = xml.ReadElementContentAsString("v", MainNs);
            }
            if (value.Length > 32767) return false;
            sheet.Append(address, type, value, formula);
            xml.MoveToContent();
            xml.ReadEndElement();
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.ReadCell failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
