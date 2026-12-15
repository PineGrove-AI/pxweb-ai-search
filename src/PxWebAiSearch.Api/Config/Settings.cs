namespace PxWebAiSearch.Api.Config;

/// <summary>The models' OpenAI-compatible API: OpenAI's, or your own. Its address is without /v1.</summary>
public sealed class ModelSettings
{
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    /// <summary>Per read of the response, so it bounds silence rather than the answer's length.</summary>
    public TimeSpan NetworkTimeout { get; set; } = TimeSpan.FromSeconds(60);

    public static ModelSettings FromConfiguration(IConfiguration configuration) => new()
    {
        BaseUrl = configuration["MODELS_BASE_URL"] ?? string.Empty,
        ApiKey = configuration["MODELS_API_KEY"] ?? string.Empty,
    };
}

/// <summary>The knowledge base's public API, and which part of it to search.</summary>
public sealed class KnowledgeBaseSettings
{
    /// <summary>Without a path: the API's routes start <c>/public</c>, e.g. <c>http://kb-api:5259</c>.</summary>
    public string Url { get; set; } = string.Empty;
    /// <summary>The enclave's key for the public API, created in the knowledge base app. It names the
    /// enclave, so nothing else does.</summary>
    public string ApiKey { get; set; } = string.Empty;
    /// <summary>
    /// The folder the catalogues are kept in, made in the knowledge base app: two files per language
    /// (<see cref="Application.Catalogue.CataloguePublisher"/>). Unset, nothing can be indexed.
    /// </summary>
    public Guid? FolderId { get; set; }

    public static KnowledgeBaseSettings FromConfiguration(IConfiguration configuration) => new()
    {
        Url = configuration["KB_URL"] ?? string.Empty,
        ApiKey = configuration["KB_API_KEY"] ?? string.Empty,
        FolderId = Guid.TryParse(configuration["KB_FOLDER_ID"], out var folderId) ? folderId : null,
    };
}

/// <summary>PxWebApi, which the catalogues are read from.</summary>
public sealed class PxWebApiSettings
{
    /// <summary>With its path, e.g. <c>http://pxweb-api:8080/api/v2</c>.</summary>
    public string Url { get; set; } = string.Empty;
    /// <summary>Its <c>AdminProtection:AdminKey</c>: for rebuilding its search index and emptying its cache.</summary>
    public string AdminKey { get; set; } = string.Empty;
    public TimeSpan JobTimeout { get; set; } = TimeSpan.FromHours(1);
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);
    public TimeSpan RateLimitDelay { get; set; } = TimeSpan.FromSeconds(11);

    public static PxWebApiSettings FromConfiguration(IConfiguration configuration) => new()
    {
        Url = configuration["PXWEBAPI_URL"] ?? string.Empty,
        AdminKey = configuration["PXWEBAPI_ADMIN_KEY"] ?? string.Empty,
    };
}

/// <summary>How the catalogues are built and kept up to date (the <c>Indexing</c> section of appsettings.json).</summary>
public sealed class IndexingSettings
{
    /// <summary>The key <c>POST /api/reindex</c> wants, from <c>REINDEX_KEY</c>. Unset, it refuses every call.</summary>
    public string ReindexKey { get; set; } = string.Empty;
    /// <summary>How often to look for changes in PxWebApi's table list. 0: only <c>/api/reindex</c> indexes.</summary>
    public int CheckEveryMinutes { get; set; } = 5;
    /// <summary>How often to read everything again even so: a value can change without the list changing.</summary>
    public int FullReadEveryHours { get; set; } = 24;
    /// <summary>How long a requested run waits before it starts, for PxWebApi to let go of its connections to a
    /// database that was just swapped: longer than it uses one.</summary>
    public int SettleSeconds { get; set; } = 10;
    /// <summary>Metadata requests to PxWebApi at once.</summary>
    public int Parallel { get; set; } = 4;
    /// <summary>Tables that may be left out because PxWebApi can't give their metadata: this many, or
    /// <see cref="MaxSkippedShare"/> of them if that is more.</summary>
    public int MaxSkipped { get; set; } = 5;
    public double MaxSkippedShare { get; set; } = 0.02;
    /// <summary>An automatic update that would leave less than this share of the tables is refused;
    /// <c>/api/reindex</c> isn't.</summary>
    public double MinShareLeft { get; set; } = 0.5;
    /// <summary>Times to hand a catalogue to the knowledge base: embedding can fail on a rate limit.</summary>
    public int PublishAttempts { get; set; } = 3;
    public TimeSpan PublishRetryDelay { get; set; } = TimeSpan.FromMinutes(1);
    public TimeSpan PublishPollInterval { get; set; } = TimeSpan.FromSeconds(3);
    public TimeSpan PublishTimeout { get; set; } = TimeSpan.FromHours(1);
    /// <summary>Where which catalogue is searched is kept: a volume, so it survives a new container.</summary>
    public string StateDirectory { get; set; } = "State";
    /// <summary>See <see cref="Application.Catalogue.TableExtras"/>.</summary>
    public string ExtrasFile { get; set; } = "Catalogue/table-metadata.json";

    public static IndexingSettings FromConfiguration(IConfiguration configuration)
    {
        var settings = configuration.GetSection("Indexing").Get<IndexingSettings>() ?? new();
        settings.ReindexKey = configuration["REINDEX_KEY"] ?? string.Empty;
        return settings;
    }
}

/// <summary>
/// How the knowledge base is searched (the <c>Search</c> section of appsettings.json). The defaults
/// are the ones a retrieval evaluation measured on Statistics Denmark's 2,307 tables.
/// </summary>
public sealed class SearchSettings
{
    /// <summary>Passages to ask the knowledge base for, 1 to 50.</summary>
    public int MaxResults { get; set; } = 30;
    /// <summary>Numeric record fields blended into the score.</summary>
    public List<SearchBoostSettings> Boosts { get; set; } = [];
    /// <summary>Weight for how many of the intent's keywords a passage matches. Only sent with keywords.</summary>
    public double KeywordBoost { get; set; } = 0.3;
    /// <summary>Table codes to return to PxWeb.</summary>
    public int MaxTables { get; set; } = 10;
    /// <summary>Put the tables whose period covers the years the intent names first, found by a second search that
    /// the knowledge base filters by the catalogue's period fields. Off: the search's own order.</summary>
    public bool DemoteOutsidePeriod { get; set; } = true;
}

public sealed class SearchBoostSettings
{
    public string Field { get; set; } = string.Empty;
    public double Weight { get; set; }
}
