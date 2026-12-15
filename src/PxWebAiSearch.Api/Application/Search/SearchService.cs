using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;
using Refit;

namespace PxWebAiSearch.Api.Application.Search;

public sealed record SearchResult(SearchIntent Intent, List<TableHit> Tables);

/// <summary>
/// The search pipeline: question to intent (the agent), intent to passages (the knowledge base),
/// passages to ranked table codes, with the tables whose period covers the years the intent names first
/// (<see cref="TablePeriods"/>). All in one language: its catalogue is the only one searched.
/// </summary>
public sealed class SearchService(
    SearchIntentAgent agent, IKnowledgeBaseApi knowledgeBase, KnowledgeBaseSettings kb, SearchSettings settings,
    LiveCatalogues catalogues, ILogger<SearchService> logger)
{
    /// <param name="language">PxWebApi's default language if not given.</param>
    /// <exception cref="NoCatalogueException">The language has no catalogue.</exception>
    public async Task<SearchResult> SearchAsync(string question, string? language, CancellationToken ct)
    {
        // Before the model call: a language without a catalogue fails at once.
        (language, _) = catalogues.Get(language);
        var intent = await agent.GetIntentAsync(question, language, ct);
        // Looked up again: the catalogue may have been switched during the model call, and the one it
        // replaced is the next to be overwritten.
        var (_, live) = catalogues.Get(language);
        var request = BuildRequest(intent, kb, settings, live.FileId);
        // A table can't answer for a year it doesn't reach: "pr. 1. januar 1950" needs a series that old. The same
        // search again, only over the tables that cover the years, at the same time: those go first.
        var covering = settings.DemoteOutsidePeriod && intent.Years is { Count: > 0 } years
            ? CoveringAsync(request with { Filters = TablePeriods.Covering(years) }, ct)
            : Task.FromResult<List<TableHit>>([]);
        var hits = TableCodes.Extract((await knowledgeBase.SearchAsync(request, ct)).Results);
        hits = TablePeriods.CoveringFirst(await covering, hits);
        // The scores are the knowledge base's and no longer descend after that: callers keep this order
        // (PxWeb keeps a plugin's order, the eval harness ranks by position), so they don't re-sort by score.
        var tables = hits.Take(settings.MaxTables).ToList();
        return new SearchResult(intent, tables);
    }

    /// <summary>
    /// The tables a filtered search finds, or none if it fails: the search without the filter still answers. A 400
    /// is a catalogue indexed before its records had periods, until the next indexing run.
    /// </summary>
    private async Task<List<TableHit>> CoveringAsync(KbSearchRequest request, CancellationToken ct)
    {
        try
        {
            return TableCodes.Extract((await knowledgeBase.SearchAsync(request, ct)).Results);
        }
        catch (ApiException e)
        {
            logger.LogWarning("The search for tables covering the years failed ({Status}), so they aren't put first: {Error}",
                (int)e.StatusCode, e.Content);
            return [];
        }
    }

    internal static KbSearchRequest BuildRequest(SearchIntent intent, KnowledgeBaseSettings kb, SearchSettings settings, Guid catalogue)
    {
        var withKeywords = intent.Keywords.Count > 0;
        return new KbSearchRequest
        {
            Query = intent.Query,
            Keywords = withKeywords ? intent.Keywords : null,
            FolderId = kb.FolderId,
            FileIds = [catalogue],
            MaxResults = settings.MaxResults,
            Boosts = settings.Boosts.Count > 0 ? settings.Boosts.ConvertAll(b => new KbSearchBoost(b.Field, b.Weight)) : null,
            // keywordBoost only scores against keywords; without them it would only use up weight budget.
            KeywordBoost = withKeywords ? settings.KeywordBoost : 0,
        };
    }
}
