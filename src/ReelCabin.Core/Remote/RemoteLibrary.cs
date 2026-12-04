using System.Globalization;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;

namespace ReelCabin.Core.Remote;

/// <summary>
/// The library of the server a viewer is signed in to, behind the interface the pages already use. Every read waits for
/// the server on the caller's thread, which is why the pages run theirs on the thread pool. Failures are thrown
/// (<see cref="ServerUnreachableException"/>, <see cref="ApiException"/>) for the page's query to show. Whatever edits the
/// library on the owner's PC is not offered to a viewer and throws <see cref="NotSupportedException"/>.
/// </summary>
public sealed class RemoteLibrary : ILibrary, IDisposable
{
    private const string LibraryChangedEvent = "library-changed";

    private readonly ApiClient _client;
    private readonly ConnectionMonitor _monitor;

    /// <param name="client">The client to read through.</param>
    /// <param name="monitor">Holds the one events connection, so this listens to it and opens none.</param>
    public RemoteLibrary(ApiClient client, ConnectionMonitor monitor)
    {
        _client = client;
        _monitor = monitor;
        monitor.EventReceived += OnEvent;
        monitor.Changed += OnConnectionChanged;
    }

    /// <summary>Raised on the monitor's thread, or on the thread of the caller that made the edit.</summary>
    public event Action? Changed;

    public IReadOnlyList<ContinueItem> ContinueWatching(int limit) => _client.Get<List<ContinueItem>>(Limited("continue", limit));

    public void DismissContinue(int titleId)
    {
        try
        {
            _client.Send(HttpMethod.Post, Route("continue/{0}/dismiss", titleId));
        }
        catch (ApiException e) when (e.Code == ApiErrorCode.NotFound)
        {
            // A title that isn't on the list changes nothing, as it doesn't locally.
            return;
        }

        Changed?.Invoke();
    }

    public IReadOnlyList<TitleCard> RecentlyAdded(int limit) => _client.Get<List<TitleCard>>(Limited("recent", limit));

    // includeHidden is not sent: hidden titles never leave the owner's PC.
    public IReadOnlyList<TitleCard> Titles(TitleKind kind, TitleSort sort, bool includeHidden) =>
        _client.Get<List<TitleCard>>($"titles?kind={kind}&sort={sort}");

    public TitleDetailsView? Title(int titleId)
    {
        try
        {
            return _client.Get<TitleDetailsView>(Route("titles/{0}", titleId));
        }
        catch (ApiException e) when (e.Code == ApiErrorCode.NotFound)
        {
            return null;
        }
    }

    // Collections belong to the owner's PC and are not shared.
    public IReadOnlyList<CollectionView> Collections(bool includeHidden) => [];

    public IReadOnlyList<ReviewItem> NeedsReview() => [];

    public int NeedsReviewCount() => 0;

    // Without a row the pages would say the library has no folders. It tells nothing about the owner's disks.
    public IReadOnlyList<FolderRow> Folders() =>
        [new FolderRow(0, string.Empty, Enabled: true, Hidden: false, Unavailable: false, FileCount: 0, IgnoredFolders: [])];

    public IReadOnlyList<TitleCard> SearchLocal(string query, int limit) =>
        _client.Get<List<TitleCard>>(RemoteSearchService.LocalRoute(query, limit));

    public int? NextEpisodeFileId(int titleId)
    {
        try
        {
            return _client.Get<NextReply>(Route("titles/{0}/next", titleId)).FileId;
        }
        catch (ApiException e) when (e.Code == ApiErrorCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>For what changes the server's answers without it saying so, such as this viewer's own progress reaching it.</summary>
    public void NotifyChanged() => Changed?.Invoke();

    public void Rename(TargetKind kind, int id, string? displayName) => throw new NotSupportedException();

    public void SetHidden(TargetKind kind, int id, bool hidden) => throw new NotSupportedException();

    public void SetWatched(int fileId, bool watched)
    {
        // No Changed: the page that edits refreshes itself afterwards.
        _client.Send(HttpMethod.Put, Route("files/{0}/watched", fileId), new WatchedRequest(watched));
    }

    public void SetTitleWatched(int titleId, IReadOnlyCollection<int> fileIds, bool watched) =>
        _client.Send(HttpMethod.Put, Route("titles/{0}/watched", titleId), new TitleWatchedRequest(watched, [.. fileIds]));

    public void ResetProgress(int fileId) => _client.Send(HttpMethod.Delete, Route("files/{0}/progress", fileId));

    public void SetShowWatched(int titleId, bool watched) =>
        _client.Send(HttpMethod.Put, Route("titles/{0}/show-watched", titleId), new WatchedRequest(watched));

    public void SetShowEpisodesWatched(int titleId, bool watched) =>
        _client.Send(HttpMethod.Put, Route("titles/{0}/episodes-watched", titleId), new WatchedRequest(watched));

    public Task FixMatchAsync(int fileId, int tmdbId, TitleKind kind, CancellationToken ct) => throw new NotSupportedException();

    public Task FixFileMatchAsync(int fileId, int tmdbId, TitleKind kind, CancellationToken ct) => throw new NotSupportedException();

    public void SetEpisode(int fileId, int episodeId, int? part) => throw new NotSupportedException();

    public IReadOnlyList<int> ForgetMatch(int titleId) => throw new NotSupportedException();

    public int? TitleOfFile(int fileId) => throw new NotSupportedException();

    public IReadOnlyList<int> FileIdsOf(int titleId) => throw new NotSupportedException();

    public void MarkNotMedia(int fileId) => throw new NotSupportedException();

    public void RestoreNotMedia(int fileId) => throw new NotSupportedException();

    public int RemoveMissing(TargetKind kind, int id) => throw new NotSupportedException();

    /// <summary>The server marks one title at a time: a show's own mark, or a movie with the files its title page lists.</summary>
    public void MarkWatched(IReadOnlyCollection<int> titleIds, IReadOnlyCollection<int> fileIds, bool watched)
    {
        foreach (var titleId in titleIds)
        {
            if (Title(titleId) is not { } title) continue;

            if (title.Kind == TitleKind.Show)
            {
                if (title.ShowMarkedWatched != watched) SetShowWatched(titleId, watched);
                continue;
            }

            // Every file goes, and the server changes those not that way already: a movie watched on a copy that is
            // gone has no watched file, and unwatching the one left takes its mark back.
            if (title.Watched != watched || title.Files.Any(f => f.Watched != watched))
                SetTitleWatched(titleId, title.Files.Select(f => f.FileId).ToList(), watched);
        }

        foreach (var fileId in fileIds) SetWatched(fileId, watched);
        Changed?.Invoke();
    }

    public void SetTitlesHidden(IReadOnlyCollection<int> titleIds, bool hidden) => throw new NotSupportedException();

    public int CreateCollection(string name, IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();

    public void RenameCollection(int collectionId, string name) => throw new NotSupportedException();

    public void DeleteCollection(int collectionId) => throw new NotSupportedException();

    public void SetCollectionImage(int collectionId, byte[]? png) => throw new NotSupportedException();

    public void AddToCollection(int collectionId, IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();

    public void RemoveFromCollection(int collectionId, IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();

    public void AddSavedToCollection(int collectionId, int tmdbId, TitleKind kind) => throw new NotSupportedException();

    public void RemoveSavedFromCollection(int collectionId, int tmdbId, TitleKind kind) => throw new NotSupportedException();

    public void ReorderCollections(IReadOnlyList<int> collectionIds) => throw new NotSupportedException();

    public void ReorderCollection(int collectionId, IReadOnlyList<int> titleIds) => throw new NotSupportedException();

    public void ReorderTitles(IReadOnlyList<int> titleIds) => throw new NotSupportedException();

    public void ReorderSavedInCollection(int collectionId, IReadOnlyList<SavedRef> saved) => throw new NotSupportedException();

    public PosterState? Poster(int titleId) => throw new NotSupportedException();

    public void SetPoster(int titleId, string? posterPath) => throw new NotSupportedException();

    public void SetPosterImage(int titleId, byte[] png) => throw new NotSupportedException();

    public DeletePreview PreviewDelete(int titleId) => throw new NotSupportedException();

    public DeletePreview PreviewDelete(IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();

    public Task<DeleteResult> DeleteFromDiskAsync(DeletePreview preview) => throw new NotSupportedException();

    public void Dispose()
    {
        _monitor.EventReceived -= OnEvent;
        _monitor.Changed -= OnConnectionChanged;
    }

    private static string Route(string format, int id) => string.Format(CultureInfo.InvariantCulture, format, id);

    private static string Limited(string route, int limit) => string.Create(CultureInfo.InvariantCulture, $"{route}?limit={limit}");

    private void OnEvent(string name)
    {
        if (name == LibraryChangedEvent) Changed?.Invoke();
    }

    // Whatever changed while the link was down went unheard, so coming back is a change too.
    private void OnConnectionChanged()
    {
        if (_monitor.State == ConnectionState.Connected) Changed?.Invoke();
    }
}
