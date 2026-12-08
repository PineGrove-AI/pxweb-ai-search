using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;
using Refit;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <summary>
/// Hands a catalogue to the knowledge base and waits until it can be searched. Each language has two
/// files, a and b, and only the one that isn't searched is written: when embedding fails part way, the
/// knowledge base has replaced the file's passages with the ones that worked.
/// </summary>
public sealed partial class CataloguePublisher(
    IKnowledgeBaseApi knowledgeBase, KnowledgeBaseSettings kb, IndexingSettings settings, TimeProvider time,
    ILogger<CataloguePublisher> logger)
{
    // It becomes part of a file name.
    [GeneratedRegex("^[A-Za-z0-9_-]{1,35}$")]
    private static partial Regex LanguageCode();

    public static string FileName(string language, string slot) => $"table-catalogue-{language}-{slot}.json";

    /// <summary>Whether a search can still read the file.</summary>
    public async Task<bool> IsSearchableAsync(Guid fileId, CancellationToken ct)
    {
        try
        {
            return (await CallAsync(() => knowledgeBase.GetFileAsync(fileId, ct), ct)).Status == "Completed";
        }
        catch (ApiException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    /// <returns>The slot and file that can now be searched.</returns>
    public async Task<(string Slot, Guid FileId)> PublishAsync(string language, byte[] content, string? liveSlot, CancellationToken ct)
    {
        if (!LanguageCode().IsMatch(language))
            throw new IndexingException($"\"{language}\" is not a language code.");
        var folder = kb.FolderId
            ?? throw new IndexingException("KB_FOLDER_ID is not set: the catalogues' folder, made in the knowledge base app.");
        var slot = liveSlot == "a" ? "b" : "a";
        var name = FileName(language, slot);

        for (var attempt = 1; ; attempt++)
        {
            var file = await WriteAsync(folder, name, content, ct);
            file = await WaitAsync(file, ct);
            if (file.Status == "Completed")
                return (slot, file.FileId);

            var error = file.IngestionError ?? file.Status;
            if (attempt >= settings.PublishAttempts)
                throw new IndexingException($"The knowledge base could not read {name}: {error}");
            logger.LogWarning("The knowledge base could not read {File} ({Error}): trying again (attempt {Attempt} of {Attempts})",
                name, error, attempt + 1, settings.PublishAttempts);
            await Task.Delay(settings.PublishRetryDelay, time, ct);
        }
    }

    private async Task<KbFileStatus> WriteAsync(Guid folder, string name, byte[] content, CancellationToken ct)
    {
        try
        {
            var files = (await CallAsync(() => knowledgeBase.ListFilesAsync(folder, name, ct), ct)).Files;
            if (files.Count > 1)
                throw new IndexingException($"The catalogues' folder has {files.Count} files called {name}: delete them in the knowledge base app.");
            if (files is [{ Owned: false }])
                throw new IndexingException($"{name} was not uploaded by KB_API_KEY, so it can't be replaced: delete it in the knowledge base app.");
            if (files is not [var existing])
                return await CallAsync(() => knowledgeBase.UploadFileAsync(Part(), folder.ToString(), ct), ct);

            // An update that was cut off, by a restart for example, may still be read.
            await WaitAsync(existing, ct);
            return await CallAsync(() => knowledgeBase.ReplaceFileContentAsync(existing.FileId, Part(), ct), ct);
        }
        catch (ApiException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            throw new IndexingException($"The knowledge base has no folder {folder} (KB_FOLDER_ID), or {name} was deleted meanwhile.");
        }

        // A request's content can only be sent once, so each call gets its own.
        ByteArrayPart Part() => new(Unique(content), name, "application/json");
    }

    private async Task<KbFileStatus> WaitAsync(KbFileStatus file, CancellationToken ct)
    {
        var deadline = time.GetUtcNow() + settings.PublishTimeout;
        while (file.Status is not ("Completed" or "Failed"))
        {
            if (time.GetUtcNow() > deadline)
                throw new IndexingException(
                    $"The knowledge base had not read {file.FileName} after {settings.PublishTimeout.TotalMinutes:0} minutes ({file.Status}).");
            await Task.Delay(settings.PublishPollInterval, time, ct);
            file = await CallAsync(() => knowledgeBase.GetFileAsync(file.FileId, ct), ct);
        }
        return file;
    }

    /// <summary>
    /// The knowledge base takes the same bytes for the same file, also when another language has them,
    /// and doesn't embed them again. JSON may end in whitespace, so that makes them differ.
    /// </summary>
    internal static byte[] Unique(byte[] content)
    {
        Span<byte> id = stackalloc byte[8];
        RandomNumberGenerator.Fill(id);
        var unique = new byte[content.Length + 65];
        content.CopyTo(unique, 0);
        unique[content.Length] = (byte)'\n';
        for (var bit = 0; bit < 64; bit++)
            unique[content.Length + 1 + bit] = (byte)((id[bit / 8] >> (bit % 8) & 1) == 1 ? '\t' : ' ');
        return unique;
    }

    /// <summary>Rides out a knowledge base that is restarting, or a rate limit.</summary>
    private async Task<T> CallAsync<T>(Func<Task<T>> call, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await call();
            }
            catch (ApiException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new IndexingException("The knowledge base refused KB_API_KEY.");
            }
            catch (Exception e) when (!ct.IsCancellationRequested && IsTransient(e))
            {
                if (attempt >= settings.PublishAttempts)
                    throw new IndexingException($"The knowledge base did not answer: {e.Message}");
                await Task.Delay(settings.PublishPollInterval * attempt, time, ct);
            }
        }
    }

    private static bool IsTransient(Exception e) => e switch
    {
        ApiException api => (int)api.StatusCode >= 500 || api.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Conflict,
        _ => e is HttpRequestException or TaskCanceledException,
    };
}
