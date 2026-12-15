using System.Text.Json.Serialization;
using Refit;

namespace PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

/// <summary>
/// The knowledge base's public API (<c>KB_URL</c>, routes under <c>/public</c>), the one it offers other
/// products: the enclave's API key in <c>X-Api-Key</c> names the enclave, and reads the files shared
/// with all of it. Limited to a number of requests a minute per key, searches and uploads together.
/// </summary>
public interface IKnowledgeBaseApi
{
    /// <summary>POST /public/search: the best-matching passages, best first across all files.</summary>
    [Post("/public/search")]
    Task<KbSearchResponse> SearchAsync([Body] KbSearchRequest request, CancellationToken ct = default);

    /// <summary>POST /public/files: a new file, owned by the key and shared with the enclave. Read in the background.</summary>
    [Multipart]
    [Post("/public/files")]
    Task<KbFileStatus> UploadFileAsync([AliasAs("File")] ByteArrayPart file, CancellationToken ct = default);

    /// <summary>As <see cref="UploadFileAsync(ByteArrayPart, CancellationToken)"/>, into a folder.</summary>
    /// <remarks>The folder id is a string: Refit sends any other type in a multipart body as JSON, and the
    /// knowledge base refuses a Guid in quotes ("is not valid for a [Guid] property"), which made every
    /// first catalogue, the one that creates the file, fail.</remarks>
    [Multipart]
    [Post("/public/files")]
    Task<KbFileStatus> UploadFileAsync([AliasAs("File")] ByteArrayPart file, [AliasAs("FolderId")] string folderId, CancellationToken ct = default);

    /// <summary>
    /// PUT /public/files/{id}/content: new content for a file the key uploaded, which keeps its id and is
    /// read again. Its old passages are searched until then. 409 while it is still being read.
    /// </summary>
    [Multipart]
    [Put("/public/files/{id}/content")]
    Task<KbFileStatus> ReplaceFileContentAsync(Guid id, [AliasAs("File")] ByteArrayPart file, CancellationToken ct = default);

    /// <summary>GET /public/files/{id}: whether the file has been read yet.</summary>
    [Get("/public/files/{id}")]
    Task<KbFileStatus> GetFileAsync(Guid id, CancellationToken ct = default);

    /// <summary>GET /public/files: the files directly in a folder that the key can read, those called
    /// <paramref name="name"/> (any case) if given. 404 for a folder the enclave doesn't have.</summary>
    [Get("/public/files")]
    Task<KbFileList> ListFilesAsync(Guid folderId, string? name = null, CancellationToken ct = default);
}

public sealed record KbSearchRequest
{
    public string Query { get; set; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Keywords { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? FolderId { get; set; }
    /// <summary>Only these files: the language's live catalogue.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Guid>? FileIds { get; set; }
    /// <summary>Passages to return, 1 to 50.</summary>
    public int MaxResults { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<KbSearchBoost>? Boosts { get; set; }
    /// <summary>0 is off.</summary>
    public double KeywordBoost { get; set; }
    /// <summary>Only records whose fields are in these ranges, all of them. A field no file in scope has is a 400.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<KbSearchFilter>? Filters { get; set; }
}

public sealed record KbSearchBoost(string Field, double Weight);

/// <summary>A range on a record's numeric or date field, bounds inclusive: a number, or a date such as 1950-12-31.</summary>
/// <param name="IncludeMissing">Whether records without the field pass.</param>
public sealed record KbSearchFilter(string Field, string? Min = null, string? Max = null, bool IncludeMissing = false);

public sealed record KbSearchResponse(List<KbPassage> Results);

/// <summary>One passage, with the file it came from.</summary>
public sealed record KbPassage(Guid FileId, string FileName, string Content, double Score);

/// <summary>A file and how far the knowledge base has got reading it.</summary>
/// <param name="Status"><c>Pending</c>, <c>Processing</c> or <c>Indexing</c> while it is read;
/// <c>Completed</c> (searchable) or <c>Failed</c> (see <paramref name="IngestionError"/>).</param>
/// <param name="AlreadyPresent">An upload of bytes the key had already sent: the file is that one.</param>
/// <param name="Owned">The key added the file, so it may replace its content.</param>
public sealed record KbFileStatus(
    Guid FileId, string FileName, string Status, bool AlreadyPresent = false, string? IngestionError = null, bool Owned = true);

/// <param name="Total">Files matching in all, across pages.</param>
public sealed record KbFileList(List<KbFileStatus> Files, int Total);
