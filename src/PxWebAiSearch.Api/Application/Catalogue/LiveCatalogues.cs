using System.Text.Json;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <summary>The catalogue a language's searches read.</summary>
/// <param name="Slot">Which of the language's two files it is (<see cref="CataloguePublisher"/>).</param>
/// <param name="ContentHash">Of the catalogue as built: the same again needs no update.</param>
public sealed record LiveCatalogue(string Slot, Guid FileId, string ContentHash, int Tables, DateTimeOffset BuiltAt);

/// <summary>There is no catalogue for the language, so PxWeb should use its keyword search.</summary>
public sealed class NoCatalogueException(string message) : Exception(message);

/// <summary>
/// Which catalogue each language's searches read. Changed only once the next one is ready, and kept in a
/// file, so a restart goes on with the same ones.
/// </summary>
public sealed class LiveCatalogues
{
    private sealed record State(string DefaultLanguage, Dictionary<string, LiveCatalogue> Languages);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _file;
    private readonly Lock _writing = new();
    private volatile State _state;

    public LiveCatalogues(IndexingSettings settings, ILogger<LiveCatalogues> logger)
    {
        Directory.CreateDirectory(settings.StateDirectory);
        _file = Path.Combine(settings.StateDirectory, "live.json");
        _state = Load(logger);
    }

    public IReadOnlyDictionary<string, LiveCatalogue> All => _state.Languages;

    public LiveCatalogue? Find(string language) => _state.Languages.GetValueOrDefault(language);

    /// <summary>The language's catalogue, or the default language's if none is named: never another language's.</summary>
    /// <exception cref="NoCatalogueException">It has none.</exception>
    public (string Language, LiveCatalogue Catalogue) Get(string? language)
    {
        var state = _state;
        var name = string.IsNullOrWhiteSpace(language) ? state.DefaultLanguage : language.Trim();
        return state.Languages.TryGetValue(name, out var live)
            ? (name, live)
            : throw new NoCatalogueException(name.Length == 0
                ? "Nothing has been indexed yet (GET /api/reindex says how far it is)."
                : $"There is no AI search index for the language \"{name}\" (GET /api/reindex says which there are).");
    }

    public void Set(string language, LiveCatalogue live) =>
        Change(s => s with { Languages = With(s.Languages, l => l[language] = live) });

    public void Remove(string language) => Change(s => s with { Languages = With(s.Languages, l => l.Remove(language)) });

    /// <summary>Takes over PxWebApi's languages: the ones it no longer has are no longer searched.</summary>
    public void SetLanguages(IReadOnlyCollection<string> languages, string defaultLanguage)
    {
        var served = languages.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (_state.DefaultLanguage == defaultLanguage && _state.Languages.Keys.All(served.Contains))
            return;
        Change(s => new State(defaultLanguage, With(s.Languages, l =>
        {
            foreach (var gone in l.Keys.Where(k => !served.Contains(k)).ToList())
                l.Remove(gone);
        })));
    }

    private void Change(Func<State, State> change)
    {
        lock (_writing)
        {
            var next = change(_state);
            // Written before it is used, and swapped in whole: never half a file.
            var temporary = _file + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(next, Json));
            File.Move(temporary, _file, overwrite: true);
            _state = next;
        }
    }

    private State Load(ILogger logger)
    {
        try
        {
            if (File.Exists(_file) && JsonSerializer.Deserialize<State>(File.ReadAllText(_file), Json) is { Languages: not null } state)
                return state with { Languages = With(state.Languages, _ => { }) };
        }
        catch (JsonException e)
        {
            logger.LogError(e, "{File} is not readable: everything is indexed again", _file);
        }
        return new State(string.Empty, With([], _ => { }));
    }

    private static Dictionary<string, LiveCatalogue> With(
        Dictionary<string, LiveCatalogue> languages, Action<Dictionary<string, LiveCatalogue>> change)
    {
        var copy = new Dictionary<string, LiveCatalogue>(languages, StringComparer.OrdinalIgnoreCase);
        change(copy);
        return copy;
    }
}
