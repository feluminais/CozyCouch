using ReelCabin.Core.Metadata;

namespace ReelCabin.Core.Library;

public enum TargetKind { Title, Season, Episode, File, Folder }

public enum TitleSort
{
    Name,
    Year,
    DateAdded,

    /// <summary>The order made by dragging. Titles that were never placed go first, newest first.</summary>
    Custom,
}

/// <summary>
/// The one interface the UI talks to for library data. Everything it returns is display-ready: overrides are
/// applied (a display name wins over the TMDB name) and hidden items are left out unless asked for. Edits only
/// change the app's own data; <see cref="DeleteFromDiskAsync"/> is the one call that touches media files.
/// </summary>
public interface ILibrary
{
    /// <summary>In-progress files and the next episode of shows that were being watched, most recently played first.</summary>
    IReadOnlyList<ContinueItem> ContinueWatching(int limit);

    /// <summary>
    /// Takes the title off <see cref="ContinueWatching"/> without touching its progress. It returns once something
    /// of the title is played again.
    /// </summary>
    void DismissContinue(int titleId);

    /// <summary>Newest first by the date a file of the title was first seen. <c>int.MaxValue</c> returns the whole library.</summary>
    IReadOnlyList<TitleCard> RecentlyAdded(int limit);

    IReadOnlyList<TitleCard> Titles(TitleKind kind, TitleSort sort, bool includeHidden);

    /// <summary>
    /// Every collection, each with its titles, in their custom order: what was never reordered goes newest first, and
    /// what is added goes last. An empty collection is listed too. Collections belong to this PC's owner: a viewer
    /// gets none.
    /// </summary>
    IReadOnlyList<CollectionView> Collections(bool includeHidden);

    /// <summary>The title page, or null when the title has no file in the library.</summary>
    TitleDetailsView? Title(int titleId);

    IReadOnlyList<ReviewItem> NeedsReview();

    /// <summary>How many items <see cref="NeedsReview"/> would list, without building them (the sidebar badge).</summary>
    int NeedsReviewCount();

    /// <summary>Library folders with the non-media folders the last scan skipped and whether each can be read.</summary>
    IReadOnlyList<FolderRow> Folders();

    /// <summary>Files in the owner's folders that a link brings in from elsewhere, which sharing leaves out.</summary>
    int FilesBehindLinks() => 0;

    /// <summary>
    /// The shows identified with TMDB that have files linked to no episode ("Other files" on their pages), by name.
    /// Hidden files, hidden shows and files missing from disk are not counted. Empty for a library read from another PC.
    /// </summary>
    IReadOnlyList<ShowLooseFiles> ShowsWithLooseFiles() => [];

    /// <summary>Instant, offline search over the titles in the library.</summary>
    IReadOnlyList<TitleCard> SearchLocal(string query, int limit);

    /// <summary>The file the Play or Resume button starts for a title, or null when nothing can be played.</summary>
    int? NextEpisodeFileId(int titleId);

    /// <summary>Sets the display name; null (or blank) clears it. For a season, <paramref name="id"/> is <see cref="SeasonView.Id"/>.</summary>
    void Rename(TargetKind kind, int id, string? displayName);

    void SetHidden(TargetKind kind, int id, bool hidden);

    /// <summary>
    /// Marks one file watched or unwatched. Its position stays, except that unwatched forgets a position that counts
    /// as finished, so the next play starts at the beginning.
    /// </summary>
    void SetWatched(int fileId, bool watched);

    /// <summary>Forgets that the file was watched and where it was left.</summary>
    void ResetProgress(int fileId);

    /// <summary>
    /// Sets or clears the watched mark of a show as a whole. The mark is separate from the episodes: their watched flags
    /// and positions stay as they are, so clearing it gives back what was there before. A marked show counts as watched
    /// and leaves <see cref="ContinueWatching"/> until something of it is played again.
    /// </summary>
    void SetShowWatched(int titleId, bool watched);

    /// <summary>Marks every file of the show in one step, as <see cref="SetWatched"/> would each. The show's own mark stays as it is.</summary>
    void SetShowEpisodesWatched(int titleId, bool watched);

    /// <summary>Marks these files of the title in one step, so a whole title is one change, and all of it or none of it lands.</summary>
    void SetTitleWatched(int titleId, IReadOnlyCollection<int> fileIds, bool watched);

    /// <summary>
    /// Replaces the file's match with a TMDB title chosen by the user, and remembers the choice for the other
    /// episodes of the same show folder. Throws <see cref="MetadataUnavailableException"/> when TMDB cannot
    /// answer; nothing is stored then.
    /// </summary>
    Task FixMatchAsync(int fileId, int tmdbId, TitleKind kind, CancellationToken ct);

    /// <summary>
    /// <see cref="FixMatchAsync"/> for this file alone: the other files of its show folder stay where they are, now and
    /// in later scans.
    /// </summary>
    Task FixFileMatchAsync(int fileId, int tmdbId, TitleKind kind, CancellationToken ct);

    /// <summary>
    /// Links the file to an episode chosen by the user, on the episode's show: as the whole episode (one more version
    /// when the episode has a file already), or as part <paramref name="part"/> of it, counted from 1. The choice
    /// stays through later scans.
    /// </summary>
    void SetEpisode(int fileId, int episodeId, int? part);

    /// <summary>The part number in the file's name and the other parts of its story; see <see cref="NamedParts"/>.</summary>
    NamedParts PartsNamedLike(int fileId) => NamedParts.None;

    /// <summary>
    /// Takes back the "Fix match" picks behind a title: every file on it is queued for identification again and the
    /// folder rules those picks left are dropped. A file keeps its title until identification places it, so a run
    /// that cannot reach TMDB loses nothing. Returns the files queued.
    /// </summary>
    IReadOnlyList<int> ForgetMatch(int titleId);

    /// <summary>The title a file is on now, or null.</summary>
    int? TitleOfFile(int fileId);

    /// <summary>
    /// Every file of the title: each version of an episode or movie, missing files, and files in a folder that is
    /// switched off. The title page lists one file for an episode; a change to the whole title needs them all.
    /// </summary>
    IReadOnlyList<int> FileIdsOf(int titleId);

    /// <summary>Where these files are on this PC's disk, missing ones included; empty for a library on another PC.</summary>
    IReadOnlyList<string> FilePaths(IReadOnlyCollection<int> fileIds) => [];

    /// <summary>
    /// The file is not a movie or show: it leaves the lists and is not identified again, until
    /// <see cref="RestoreNotMedia"/>. <see cref="Folders"/> lists the files marked so.
    /// </summary>
    void MarkNotMedia(int fileId);

    /// <summary>Takes back <see cref="MarkNotMedia"/>: the file waits for identification like a new one.</summary>
    void RestoreNotMedia(int fileId);

    /// <summary>
    /// Forgets the missing files of a title, an episode or one file: their rows go, with the watch progress and the
    /// names and hides set on them. Only a file that is gone from a library folder that can be read is removed; one
    /// whose folder is unavailable stays, since its drive may only be unplugged. Nothing on disk is touched.
    /// </summary>
    /// <returns>How many files were removed.</returns>
    int RemoveMissing(TargetKind kind, int id);

    // ---- Several titles at once: each call is one change, and all of it or none of it lands in the database. ----

    /// <summary>
    /// Marks every file of these movies, and the files named besides, watched or not. A show among the titles gets its
    /// own mark set or cleared (see <see cref="SetShowWatched"/>) and its episodes are left alone.
    /// </summary>
    void MarkWatched(IReadOnlyCollection<int> titleIds, IReadOnlyCollection<int> fileIds, bool watched);

    void SetTitlesHidden(IReadOnlyCollection<int> titleIds, bool hidden);

    // ---- Collections ----

    /// <summary>Makes a collection holding these titles; none makes an empty one. Returns its id.</summary>
    int CreateCollection(string name, IReadOnlyCollection<int> titleIds);

    void RenameCollection(int collectionId, string name);

    /// <summary>Removes the collection. Its titles stay in the library and no file is touched.</summary>
    void DeleteCollection(int collectionId);

    /// <summary>
    /// Keeps a copy of the picture (PNG) in the app's data and shows it as the collection's tile; null goes back to
    /// its titles' posters.
    /// </summary>
    void SetCollectionImage(int collectionId, byte[]? png);

    /// <summary>Adds the titles to the collection. They stay in the other collections they are in.</summary>
    void AddToCollection(int collectionId, IReadOnlyCollection<int> titleIds);

    /// <summary>Takes the titles out of the collection. The collection stays, even when empty.</summary>
    void RemoveFromCollection(int collectionId, IReadOnlyCollection<int> titleIds);

    /// <summary>Adds a watchlist title, which has no library title yet, to the collection.</summary>
    void AddSavedToCollection(int collectionId, int tmdbId, TitleKind kind);

    void RemoveSavedFromCollection(int collectionId, int tmdbId, TitleKind kind);

    /// <summary>Puts the collections in this order.</summary>
    void ReorderCollections(IReadOnlyList<int> collectionIds);

    /// <summary>Puts the collection's library titles in this order.</summary>
    void ReorderCollection(int collectionId, IReadOnlyList<int> titleIds);

    /// <summary>Puts the collection's watchlist titles in this order.</summary>
    void ReorderSavedInCollection(int collectionId, IReadOnlyList<SavedRef> saved);

    /// <summary>Puts the titles in this order on the Movies or Shows page, for <see cref="TitleSort.Custom"/>.</summary>
    void ReorderTitles(IReadOnlyList<int> titleIds);

    // ---- Posters ----

    /// <summary>The poster the title shows and TMDB's; null for a title that isn't in the library.</summary>
    PosterState? Poster(int titleId);

    /// <summary>Shows another TMDB poster for the title; null goes back to TMDB's own.</summary>
    void SetPoster(int titleId, string? posterPath);

    /// <summary>Keeps a copy of the picture (PNG) in the app's data and shows it as the title's poster.</summary>
    void SetPosterImage(int titleId, byte[] png);

    // ---- Delete from disk ----

    DeletePreview PreviewDelete(int titleId);

    /// <summary>The files of several titles in one preview, for one confirmation.</summary>
    DeletePreview PreviewDelete(IReadOnlyCollection<int> titleIds);

    /// <summary>Sends the previewed files to the Recycle Bin. Call only after the user confirmed the preview.</summary>
    Task<DeleteResult> DeleteFromDiskAsync(DeletePreview preview);

    /// <summary>Raised after every edit and after <see cref="LocalLibrary.NotifyChanged"/>, on the thread that made the change (a thread-pool thread for a delete). The UI marshals to its own thread.</summary>
    event Action? Changed;
}
