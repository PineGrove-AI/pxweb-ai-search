using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Api.Application.Search;

public sealed record SearchResult(SearchIntent Intent, List<TableHit> Tables);

/// <summary>
/// The search pipeline: question to intent (the agent), intent to passages (the knowledge base),
/// passages to ranked table codes, the tables that can't cover a year the question names after those that can
/// (<see cref="TablePeriods.DemoteOutside"/>). All in one language: its catalogue is the only one searched.
/// </summary>
public sealed class SearchService(
    SearchIntentAgent agent, IKnowledgeBaseApi knowledgeBase, KnowledgeBaseSettings kb, SearchSettings settings,
    LiveCatalogues catalogues)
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
        var response = await knowledgeBase.SearchAsync(BuildRequest(intent, kb, settings, live.FileId), ct);
        var hits = TableCodes.Extract(response.Results);
        // All hits, not just the first MaxTables: a table that covers the year may be found further down.
        // A table can't answer for a year it doesn't reach: "pr. 1. januar 1950" needs a series that old.
        if (settings.DemoteOutsidePeriod)
            hits = TablePeriods.DemoteOutside(hits, TablePeriods.YearsIn(question));
        // The scores are the knowledge base's and no longer descend after that: callers keep this order
        // (PxWeb keeps a plugin's order, the eval harness ranks by position), so they don't re-sort by score.
        var tables = hits.Take(settings.MaxTables).ToList();
        return new SearchResult(intent, tables);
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
