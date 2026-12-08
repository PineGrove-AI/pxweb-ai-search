using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <param name="Outcome"><c>updated</c>, <c>unchanged</c>, <c>removed</c> (no tables any more), <c>empty</c>
/// (no tables yet) or <c>failed</c>, which leaves the catalogue being searched as it was.</param>
/// <param name="Skipped">Tables left out because PxWebApi couldn't give their metadata.</param>
public sealed record LanguageResult(string Outcome, int Tables, List<string> Skipped, string? Error = null)
{
    /// <summary>Of the table list that was indexed.</summary>
    internal string? Fingerprint { get; init; }
    public bool Changed => Outcome is "updated" or "removed";
}

/// <summary>Brings one language's catalogue up to date with PxWebApi, and only then searches it.</summary>
public sealed class CatalogueIndexer(
    CatalogueReader reader, CataloguePublisher publisher, LiveCatalogues live, IndexingSettings settings, TimeProvider time)
{
    // Unescaped, so the file stays readable, and a third smaller in Danish.
    private static readonly JsonSerializerOptions Output = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="automatic">Nobody asked: refuse to lose most of the tables.</param>
    /// <param name="fresh">Embed everything again even if nothing changed, as after changing the embedder.</param>
    public async Task<LanguageResult> IndexAsync(string language, bool automatic, bool fresh, CancellationToken ct)
    {
        var current = live.Find(language);
        var data = await reader.ReadAsync(language, ct);
        var count = data.Tables.Count;

        if (automatic && current is not null && count < current.Tables * settings.MinShareLeft)
            throw new IndexingException(
                $"PxWebApi has {count} tables where the index has {current.Tables}. If that is right, call POST /api/reindex.");
        if (count == 0)
        {
            if (current is not null)
                live.Remove(language);
            return new LanguageResult(current is null ? "empty" : "removed", 0, data.Skipped) { Fingerprint = data.Fingerprint };
        }

        var build = CatalogueBuilder.Build(data.Tables, data.Values, CatalogueWords.For(language));
        var content = JsonSerializer.SerializeToUtf8Bytes(build.Tables, Output);
        var hash = Convert.ToHexString(SHA256.HashData(content));
        if (!fresh && current?.ContentHash == hash && await publisher.IsSearchableAsync(current.FileId, ct))
            return new LanguageResult("unchanged", count, data.Skipped) { Fingerprint = data.Fingerprint };

        var (slot, fileId) = await publisher.PublishAsync(language, content, current?.Slot, ct);
        live.Set(language, new LiveCatalogue(slot, fileId, hash, count, time.GetUtcNow()));
        return new LanguageResult("updated", count, data.Skipped) { Fingerprint = data.Fingerprint };
    }
}
