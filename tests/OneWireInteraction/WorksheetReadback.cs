using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;

internal sealed partial class WorkbookGoalRecovery
{
    // Each simulated receiver signs off on the altered bytes and claims it used the right input.
    // The local check has to find the difference even though both reported hashes match.
    private void CheckAlteredWorksheets(PublisherDocumentDeliveryStore deliveries, ReceiverFixture paired)
    {
        const string sheet = "xl/worksheets/sheet1.xml";
        var count = 0;
        var policy = new AcornWorkbookPolicy();
        var decision = (AcornDecision)Call(policy, "Decide", paired.Operation, Peer, paired.Workbook)!;
        var readback = paired.Receipt.GetProperty("Workbook").Deserialize(
            typeof(PublisherDocumentDeliveryStore).GetNestedType("WorkbookReadback", System.Reflection.BindingFlags.NonPublic)!);
        bool Verify(AcornDecision value) => (bool)Call(policy, "MatchesWorksheet", value, readback, paired.Bytes)!;
        var incomplete = decision with { Contract = decision.Contract with { ExpectedWorksheetSha256 = null } };
        var legacy = incomplete with { PolicyRevision = "acorn/workbook-configured-v1" };
        var restored = JsonSerializer.Deserialize<AcornDecision>(JsonSerializer.Serialize(legacy))!;
        Require(Verify(decision) && !Verify(incomplete) && !Verify(decision with { PolicyRevision = "unknown" }) &&
            restored == legacy && Verify(restored) && !JsonSerializer.Serialize(legacy).Contains("ExpectedWorksheetSha256"),
            "a missing or unknown worksheet policy borrowed another verifier's result");
        byte[] Repack(string part, Func<string, string> change, bool duplicate = false)
        {
            using var stream = new MemoryStream();
            stream.Write(paired.Bytes);
            stream.Position = 0;
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
            {
                var old = zip.GetEntry(part)!;
                string xml;
                using (var reader = new StreamReader(old.Open())) xml = reader.ReadToEnd();
                var changed = change(xml);
                Require(changed != xml || duplicate, "the native fixture no longer exercises this worksheet mutation");
                if (!duplicate) old.Delete();
                using var output = new StreamWriter(zip.CreateEntry(part).Open());
                output.Write(changed);
            }
            return stream.ToArray();
        }

        void Reject(string reason, byte[] bytes, Action<JsonNode>? change = null)
        {
            var operation = Guid.NewGuid();
            var payload = JsonSerializer.SerializeToElement(new
            {
                kind = "spreadsheet", title = "Typed workbook fixture", sessionId = paired.Session, page = 1, workbook = paired.Workbook
            });
            var request = new OneWireEnvelope
            {
                MessageId = operation, CorrelationId = operation, SourcePeerId = "localgpt", TargetPeerId = Peer,
                CapabilityKey = Capability, MessageType = OneWireMessageType.Invoke, Properties = new() { ["Parameters"] = payload }
            };
            Call(deliveries, "RecordApprovedWorkbook", Peer, request, null);
            var receipt = JsonNode.Parse(paired.Receipt.GetRawText())!;
            receipt["RequestMessageId"] = operation;
            receipt["CorrelationId"] = operation;
            var report = receipt["Workbook"]!;
            report["Sha256"] = Convert.ToHexString(SHA256.HashData(bytes));
            change?.Invoke(report);
            var response = new OneWireEnvelope
            {
                SourcePeerId = Peer, TargetPeerId = "localgpt", MessageType = OneWireMessageType.WorkResult,
                CorrelationId = operation, ReplyToMessageId = operation, CapabilityKey = Capability,
                SecurityMode = OneWireSecurityMode.EncryptedAndSigned
            };
            Require((bool)Call(deliveries, "TryRecordResult", Peer, response, JsonSerializer.SerializeToElement(receipt))!,
                "the control did not reach independent file verification");
            Require(!(bool)Call(deliveries, "VerifyWorkbookFile", operation, bytes)! &&
                Call(deliveries, "ReadVerifiedGoalWorkbook", operation, Peer, paired.Session) is null,
                $"a matching file hash concealed {reason}");
            count++;
        }

        Reject("an incorrect value with a consistent recalculation", Repack(sheet,
            xml => xml.Replace(">18</v>", ">17</v>").Replace(">20</v>", ">19</v>")));
        Reject("a wrong cached total", Repack(sheet, xml => xml.Replace(">20</v>", ">21</v>")));
        Reject("a changed range", Repack(sheet, xml => xml.Replace("SUM(B2:B3)", "SUM(B2:B2)")));
        Reject("a changed identifier", Repack(sheet, xml => xml.Replace(">0018<", ">18<")));
        Reject("a changed type", Repack(sheet, xml => xml.Replace("t=\"b\"", "t=\"n\"")));
        Reject("a duplicate address", Repack(sheet, xml => xml.Replace("r=\"B2\"", "r=\"A2\"")));
        Reject("a different dimension", Repack(sheet, xml => xml.Replace("A1:D4", "A1:D5")));
        Reject("a different worksheet", Repack("xl/workbook.xml", xml => xml.Replace("Inventory", "Costs")));
        Reject("a different worksheet target", Repack("xl/_rels/workbook.xml.rels",
            xml => xml.Replace("worksheets/sheet1.xml", "worksheets/sheet2.xml")));
        Reject("a duplicate sheet part", Repack(sheet, xml => xml, duplicate: true));
        Reject("an XML document type", Repack(sheet, xml => xml.Replace("<worksheet ", "<!DOCTYPE worksheet><worksheet ")));
        Reject("misreported formula counts", paired.Bytes, report => report["FormulaCount"] = 0);
        Reject("misreported populated cells", paired.Bytes, report => report["PopulatedCellCount"] = 15);
        Reject("a misreported tab", paired.Bytes, report => report["SheetName"] = "Different");
        Reject("a non-XLSX download", [1, 2, 3]);
        Console.WriteLine($"Passed {count} independent XLSX rejection controls with matching receiver and file hashes.");
    }
}
