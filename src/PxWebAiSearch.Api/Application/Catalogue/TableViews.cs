using System.Globalization;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <summary>
/// How often each table is viewed, which search favours and PxWebApi doesn't have: an optional CSV file
/// of <c>table,views</c> (or <c>;</c>, as Excel writes it in Danish), read again for every build.
/// </summary>
public sealed class TableViews(IndexingSettings settings, ILogger<TableViews> logger)
{
    public IReadOnlyDictionary<string, long> Read()
    {
        var views = new Dictionary<string, long>(StringComparer.Ordinal);
        if (!File.Exists(settings.ViewsFile))
            return views;
        foreach (var line in File.ReadLines(settings.ViewsFile))
        {
            var fields = line.Split([',', ';'], StringSplitOptions.TrimEntries);
            if (fields.Length >= 2 && long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
                views[fields[0].Trim('"')] = count;
        }
        logger.LogInformation("View counts for {Count} tables from {File}", views.Count, settings.ViewsFile);
        return views;
    }
}
