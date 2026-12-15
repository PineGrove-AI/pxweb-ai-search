using System.ComponentModel.DataAnnotations;
using FastEndpoints;
using FluentValidation;
using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Application.Search;

namespace PxWebAiSearch.Api.Endpoints.Search;

public sealed class SearchRequest
{
    /// <summary>The user's question, in plain words.</summary>
    public string Query { get; set; } = string.Empty;
    /// <summary>Only tables in this language are searched. PxWebApi's default language if not given.</summary>
    public string? Language { get; set; }
}

public sealed class SearchResponse
{
    /// <summary>What the knowledge base was searched for.</summary>
    [Required] public SearchIntentResponse Intent { get; init; } = null!;
    /// <summary>The matching tables, best first.</summary>
    [Required] public List<TableResponse> Tables { get; init; } = [];
}

public sealed class SearchIntentResponse
{
    [Required] public string Query { get; init; } = string.Empty;
    [Required] public List<string> Keywords { get; init; } = [];
    /// <summary>The breakdowns the question asks for, as the agent reads it, as codes (<c>municipality</c>,
    /// <c>single_year_of_age</c>). Informational: the search doesn't use it.</summary>
    [Required] public List<string> Breakdowns { get; init; } = [];
    /// <summary>monthly, quarterly or annual, when the question says.</summary>
    public string? Frequency { get; init; }
    /// <summary>The years the question asks for figures from: tables that can't cover them were moved down.</summary>
    [Required] public List<int> Years { get; init; } = [];
}

public sealed class TableResponse
{
    /// <summary>The table's code, which is its id in PxWeb.</summary>
    [Required] public string Code { get; init; } = string.Empty;
    [Required] public double Score { get; init; }
    /// <summary>The catalogue passage the table was found in.</summary>
    [Required] public string Passage { get; init; } = string.Empty;
}

public sealed class SearchRequestValidator : Validator<SearchRequest>
{
    public SearchRequestValidator()
    {
        RuleFor(r => r.Query).NotEmpty().MaximumLength(1000);
    }
}

/// <summary>POST /api/search: a natural-language question in, the PxWeb tables that answer it out.</summary>
public class SearchEndpoint(SearchService search) : Endpoint<SearchRequest, SearchResponse>
{
    public override void Configure()
    {
        Post("search");
        AllowAnonymous();
        Description(x => x.WithName("Search").WithTags("Search").Produces(404));
        Summary(s =>
        {
            s.Summary = "Find PxWeb tables for a question";
            s.Description =
                "Turns the question into a search intent with the search intent agent, searches the table " +
                "catalogue in the knowledge base with it, and returns the matching tables, best first. Only tables " +
                "in the language are searched: 404 when it has no index.";
        });
    }

    public override async Task HandleAsync(SearchRequest req, CancellationToken ct)
    {
        SearchResult result;
        try
        {
            result = await search.SearchAsync(req.Query, req.Language, ct);
        }
        catch (NoCatalogueException e)
        {
            ThrowError(e.Message, StatusCodes.Status404NotFound);
            return;
        }
        await Send.OkAsync(new SearchResponse
        {
            Intent = new SearchIntentResponse
            {
                Query = result.Intent.Query,
                Keywords = result.Intent.Keywords,
                Breakdowns = (result.Intent.Breakdowns ?? []).ConvertAll(SearchIntent.NameOf),
                Frequency = result.Intent.Frequency is { } frequency ? SearchIntent.NameOf(frequency) : null,
                Years = result.Intent.Years ?? [],
            },
            Tables = result.Tables.ConvertAll(t => new TableResponse { Code = t.Code, Score = t.Score, Passage = t.Passage }),
        }, ct);
    }
}
