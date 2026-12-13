using System.IO.Compression;

// Minimal Office packages with fixed expected cells, independent of both application writers.
internal static class TypedWorksheetFixture
{
    internal static byte[] Create(bool packing, bool wrongQuantity = false)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var data = packing ? """
            <row r="2"><c r="A2" t="inlineStr"><is><t>Cedar</t></is></c><c r="B2" t="n"><v>9</v></c></row>
            """ : """
            <row r="2"><c r="A2" t="inlineStr"><is><t>Squirrel</t></is></c><c r="B2" t="n"><v>18</v></c></row>
            <row r="3"><c r="A3" t="inlineStr"><is><t>Chipmunk</t></is></c><c r="B3" t="n"><v>2</v></c></row>
            <row r="4"><c r="A4" t="inlineStr"><is><t>Total</t></is></c><c r="B4" t="n"><f>SUM(B2:B3)</f><v>20</v></c></row>
            """;
        if (wrongQuantity) data = data.Replace(">9</v>", ">8</v>");
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Write(string name, string contents)
            {
                using var output = new StreamWriter(zip.CreateEntry(name).Open());
                output.Write(contents);
            }
            Write("[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            Write("_rels/.rels", $"""
                <Relationships xmlns="{rel}"><Relationship Id="book" Type="{office}/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            Write("xl/_rels/workbook.xml.rels", $"""
                <Relationships xmlns="{rel}"><Relationship Id="tab" Type="{office}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
                """);
            Write("xl/workbook.xml", $"""
                <workbook xmlns="{main}" xmlns:r="{office}">
                  <sheets><sheet name="{(packing ? "Packing" : "Inventory")}" sheetId="1" r:id="tab"/></sheets>
                </workbook>
                """);
            Write("xl/worksheets/sheet1.xml", $"""
                <worksheet xmlns="{main}">
                  <dimension ref="A1:B{(packing ? 2 : 4)}"/>
                  <sheetData>
                    <row r="1"><c r="A1" t="inlineStr"><is><t>Item</t></is></c><c r="B1" t="inlineStr"><is><t>Quantity</t></is></c></row>
                    {data}
                  </sheetData>
                </worksheet>
                """);
        }
        return buffer.ToArray();
    }
}
