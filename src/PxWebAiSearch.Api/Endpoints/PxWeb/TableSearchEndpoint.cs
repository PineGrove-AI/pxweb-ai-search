using System.ComponentModel.DataAnnotations;
using FastEndpoints;
using FluentValidation;
using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Application.Search;

namespace PxWebAiSearch.Api.Endpoints.PxWeb;

public sealed class TableSearchRequest
{
    /// <summary>What the user typed in PxWeb's search box.</summary>
    [QueryParam] public string Query { get; set; } = string.Empty;
    /// <summary>The language PxWeb shows: only its tables are searched. PxWebApi's default if not given.</summary>
    [QueryParam] public string? Lang { get; set; }
}

/// <summary>A tableSearch capability's response: TableSearchResponse in the PxWebApi specification (PxApiSpecs).</summary>
public sealed class TableSearchResponse
{
    /// <summary>The matching tables, best first.</summary>
    [Required] public List<TableSearchHit> Tables { get; init; } = [];
    /// <summary>What the knowledge base was searched for, for PxWeb to show with the results.</summary>
    public string? Note { get; init; }

    public static TableSearchResponse From(SearchResult result) => new()
    {
        Tables = result.Tables.ConvertAll(t => new TableSearchHit { Id = t.Code, Score = t.Score }),
        Note = result.Intent.Query,
    };
}

public sealed class TableSearchHit
{
    /// <summary>The table's id in PxWebApi: its code.</summary>
    [Required] public string Id { get; init; } = string.Empty;
    public double? Score { get; init; }
}

public sealed class TableSearchRequestValidator : Validator<TableSearchRequest>
{
    public TableSearchRequestValidator()
    {
        RuleFor(r => r.Query).NotEmpty().MaximumLength(1000);
    }
}

/// <summary>
/// GET /api/pxweb/search: the search as a PxWebApi plugin's tableSearch capability. PxWebApi lists this service
/// as a plugin and forwards <c>plugins/{name}/search</c> here, so PxWebApi needs no code of ours:
/// <code>
/// "Plugins": [ { "Name": "ai-search", "Url": "http://search-api:5300/api/pxweb/", "Labels": { "da": "AI-søgning" },
///   "Capabilities": [ { "Type": "tableSearch", "Path": "search" } ] } ]
/// </code>
/// </summary>
public class TableSearchEndpoint(SearchService search) : Endpoint<TableSearchRequest, TableSearchResponse>
{
    public override void Configure()
    {
        Get("pxweb/search");
        AllowAnonymous();
        Description(x => x.WithName("PxWebTableSearch").WithTags("PxWeb").Produces(404));
        Summary(s =>
        {
            s.Summary = "Find PxWeb tables for a question, as a PxWebApi table search plugin";
            s.Description =
                "The same search as POST /api/search, answered in PxWebApi's table search plugin contract: " +
                "the tables' ids, best first, and what was searched for as the note. Only tables in the " +
                "language are searched: 404 when it has no index. PxWeb falls back to its keyword search on any error.";
        });
    }

    public override async Task HandleAsync(TableSearchRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(TableSearchResponse.From(await search.SearchAsync(req.Query, req.Lang, ct)), ct);
        }
        catch (NoCatalogueException e)
        {
            ThrowError(e.Message, StatusCodes.Status404NotFound);
        }
    }
}
