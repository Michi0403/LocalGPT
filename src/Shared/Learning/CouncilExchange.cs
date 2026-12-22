using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects.GameEngine;

namespace LocalGPT.Learning.Exchange;

/// <summary>Separate counts for a single task or NUTS role. Unscored examples receive no credit.</summary>
public sealed record ExpertResult(string Task, int Passed, int Failed, int Ungraded);
/// <summary>Portable evidence and appearance without provider endpoints, prompts, actions or weights.</summary>
public sealed record ExpertCard(string Name, string[] Members, string[] Predecessors, CouncilCreature Avatar,
    string Suite, string Platform, string ModelSha256, ExpertResult[] Results,
    string Generation="Unspecified", string Variant="Unspecified", int Form=1, string[]? Partners=null);
internal sealed record RunHeader(int Version, Guid Run, string Delivery, string Language, string TimeZone,
    string Build, string AssemblySha256, string KeyId, string PublicKey, ExpertCard Card);
internal sealed record Witness(string KeyId, string Algorithm, string PublicKey, string Signature);
internal sealed record Review(string Route, string Member, string Verdict, string Reason);
internal sealed record ExchangeRow(int Sequence, DateTimeOffset Utc, string PreviousSignature, Review Review, string Signature);
internal sealed record CouncilPacket(RunHeader Header, ExchangeRow[] Rows);

// The per-run key proves continuity only. Authority must come from an independent verifier.
internal sealed class CouncilExchange(ILogger<CouncilExchange> diagnosticLogger)
{
    internal const int Limit = 65536;
    private readonly JsonSerializerOptions format = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false, AllowDuplicateProperties = false,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, MaxDepth = 10
    };
    internal byte[] Write<T>(T value)
    {
        try
        {
            return JsonSerializer.SerializeToUtf8Bytes(value, format);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Write failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal T Read<T>(ReadOnlySpan<byte> bytes) where T:class
    {
        try
        {
            return bytes.Length is > 0 and <= Limit ? JsonSerializer.Deserialize<T>(bytes, format) ?? throw Invalid() : throw Invalid();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal string Digest<T>(T value)
    {
        try
        {
            return Convert.ToHexStringLower(SHA256.HashData(Write(value)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Digest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    // Two Councils can share the same router weights. Redesigning one must leave the other intact.
    internal string AppearanceKey(ExpertCard card)
    {
        try
        {
            return Digest(new
    {
        card.ModelSha256, card.Members, card.Generation, card.Variant, card.Form,
        Partners = (card.Partners ?? []).Order(StringComparer.Ordinal).ToArray()
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.AppearanceKey failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private InvalidDataException Invalid()
    {
        try
        {
            return new("Invalid Council exchange record.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Invalid failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private bool Text(string? value, int length)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= length &&
        !value.Any(c => char.IsControl(c) || c is '<' or '>' or '\u061c' or '\u200e' or '\u200f'
            or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069');
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Text failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private bool Hash(string? value)
    {
        try
        {
            return value is { Length:64 } && value.All(char.IsAsciiHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Hash failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal void Validate(ExpertCard card)
    {
        try
        {
            if (card is not { Avatar.Valid:true, Results.Length: > 0 and <= 128, Members.Length: > 0 and <= 24, Predecessors.Length: <= 8 } ||
                !Text(card.Name,48) || !Text(card.Platform,80) || !Text(card.Suite,64) || !Hash(card.ModelSha256) ||
                !Text(card.Generation,48) || !Text(card.Variant,48) || card.Form is <1 or >4 ||
                card.Partners is { Length:>12 } || card.Partners?.Any(m=>!Text(m,96))==true ||
                card.Members.Any(m=>!Text(m,96)) || card.Members.Distinct().Count()!=card.Members.Length ||
                card.Predecessors.Any(p=>!Hash(p) || p.Equals(card.ModelSha256,StringComparison.OrdinalIgnoreCase)) ||
                card.Predecessors.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=card.Predecessors.Length ||
                card.Results.Any(r=>r is null || !Text(r.Task,96) || r.Passed<0 || r.Failed<0 || r.Ungraded<0 ||
                    (long)r.Passed+r.Failed+r.Ungraded is < 1 or > 1000000) ||
                card.Results.Select(r=>r.Task).Distinct().Count()!=card.Results.Length) throw Invalid();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Validate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] Routes(string language)
    {
        try
        {
            return language=="en"
        ? ["security","identity","evidence","decision"] : ["security","identity","evidence","translation","decision"];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Routes failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private byte[] RowBytes(string headerHash, ExchangeRow row)
    {
        try
        {
            return Write(new { protocol="LocalGPT.Council.v1",headerHash,row.Sequence,row.Utc,row.PreviousSignature,row.Review });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.RowBytes failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal CouncilPacket Seal(ExpertCard card,string delivery,string language,string zone,string build,string assembly,
        IReadOnlyList<Review> reviews)
    {
        try
        {
            Validate(card);
            using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var publicKey=key.ExportSubjectPublicKeyInfo();
            var header=new RunHeader(1,Guid.NewGuid(),delivery,language,zone,build,assembly,Convert.ToHexStringLower(SHA256.HashData(publicKey)),
                Convert.ToBase64String(publicKey),card);
            var rows=new List<ExchangeRow>();
            var digest=Digest(header);
            foreach (var review in reviews.Append(new Review("close","LocalGPT","sealed","Operator requested export")))
            {
                var row=new ExchangeRow(rows.Count+1,DateTimeOffset.UtcNow,rows.LastOrDefault()?.Signature ?? "",review,"");
                rows.Add(row with { Signature=Convert.ToBase64String(key.SignData(RowBytes(digest,row),HashAlgorithmName.SHA256)) });
            }
            var packet=new CouncilPacket(header,rows.ToArray());
            Verify(packet);
            return packet;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Seal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Verify(CouncilPacket packet)
    {
        try
        {
            if (packet is not { Header: { Version:1 } h, Rows: { } rows } || h.Run==Guid.Empty ||
                h.Delivery is not ("ordered" or "independent") || !Text(h.Language,32) || !Text(h.TimeZone,80) ||
                !Text(h.Build,32) || !Hash(h.AssemblySha256) || !Hash(h.KeyId) || !Text(h.PublicKey,160) || Write(packet).Length>Limit) throw Invalid();
            Validate(h.Card);
            var routes=Routes(h.Language).Append("close").ToArray();
            if (rows.Length!=routes.Length) throw Invalid();
            using var key=ECDsa.Create();
            var spki=Convert.FromBase64String(h.PublicKey);
            key.ImportSubjectPublicKeyInfo(spki,out int used);
            if (used!=spki.Length || h.KeyId!=Convert.ToHexStringLower(SHA256.HashData(spki)) || key.ExportParameters(false).Curve.Oid.Value!=ECCurve.NamedCurves.nistP256.Oid.Value)
                throw Invalid();
            var digest=Digest(h);
            for (var i=0;i<rows.Length;i++)
            {
                var row=rows[i];
                if (row is not { Review: { } r } || row.Sequence!=i+1 || r.Route!=routes[i] ||
                    !Text(r.Member,96) || !Text(r.Reason,512) || row.Utc.Offset!=TimeSpan.Zero ||
                    row.Utc==default || row.Utc>DateTimeOffset.UtcNow.AddMinutes(5) ||
                    (i>0 && row.Utc<rows[i-1].Utc) ||
                    row.PreviousSignature!=(i==0 ? "" : rows[i-1].Signature) ||
                    (r.Route=="close" ? r.Verdict!="sealed" : r.Verdict is not ("pass" or "hold")) ||
                    !Text(row.Signature,88) || !key.VerifyData(RowBytes(digest,row),Convert.FromBase64String(row.Signature),HashAlgorithmName.SHA256))
                    throw Invalid();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Verify failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // A companion proof can be made offline with a non-exportable certificate key.
    // The fingerprint must be compared out of band. No certificate trust is inferred.
    internal string CheckWitness(ReadOnlySpan<byte> original, ReadOnlySpan<byte> proof)
    {
        try
        {
            Verify(Read<CouncilPacket>(original));
            var witness=Read<Witness>(proof);
            var spki=Convert.FromBase64String(witness.PublicKey);
            var signature=Convert.FromBase64String(witness.Signature);
            if (spki.Length>1024 || witness.KeyId!=Convert.ToHexStringLower(SHA256.HashData(spki))) throw Invalid();
            if (witness.Algorithm=="ES256")
            {
                using var key=ECDsa.Create();
                key.ImportSubjectPublicKeyInfo(spki,out int used);
                if (used!=spki.Length || key.ExportParameters(false).Curve.Oid.Value!=ECCurve.NamedCurves.nistP256.Oid.Value ||
                    !key.VerifyData(original,signature,HashAlgorithmName.SHA256)) throw Invalid();
            }
            else if (witness.Algorithm=="RS256")
            {
                using var key=RSA.Create();
                key.ImportSubjectPublicKeyInfo(spki,out int used);
                if (used!=spki.Length || key.KeySize<2048 || !key.VerifyData(original,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                    throw Invalid();
            }
            else throw Invalid();
            return witness.KeyId;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.CheckWitness failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal ExpertCard[] Index()
    {
        try
        {
            using var stream=typeof(CouncilExchange).Assembly.GetManifestResourceStream("LocalGPT.ExpertIndex.json") ?? throw Invalid();
            var cards=JsonSerializer.Deserialize<ExpertCard[]>(stream,format) ?? throw Invalid();
            foreach (var card in cards) Validate(card);
            return cards;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilExchange.Index failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
