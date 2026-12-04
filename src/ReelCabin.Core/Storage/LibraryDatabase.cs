using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using ReelCabin.Core.Parsing;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Storage;

/// <summary>Why the library database did not open, as far as the error and the step it came from tell.</summary>
public enum LibraryProblemKind
{
    /// <summary>Another program holds the file, or it can't be written.</summary>
    Busy,

    /// <summary>The file is damaged, or is not a database.</summary>
    Damaged,

    /// <summary>The copy made before an upgrade failed, so the upgrade did not start.</summary>
    BackupFailed,

    /// <summary>An upgrade step failed. The upgrade is one transaction, so the file is as it was.</summary>
    UpgradeFailed,

    /// <summary>A newer version of the app saved the file.</summary>
    NewerThanApp,

    Other,
}

/// <param name="Backup">The full path of the backup that fits this problem, or null when there is none.</param>
public sealed record LibraryProblem(LibraryProblemKind Kind, string? Backup);

/// <summary>
/// The file's schema is newer than this version reads. A <see cref="SqliteException"/>, so whoever handles a database
/// that won't open handles this too.
/// </summary>
public sealed class LibraryNewerException(long found, int supported)
    : SqliteException("The file is from a newer version of ReelCabin.", 1)
{
    public long Found { get; } = found;

    public int Supported { get; } = supported;
}

/// <summary>
/// Opens connections to the library database and brings its schema up to date.
/// Every store takes one of these and calls <see cref="Open"/> per operation.
/// </summary>
public sealed class LibraryDatabase
{
    private const int CurrentVersion = 18;
    private const string SchemaResource = "Schema.sql";

    // SQLite's primary result codes that say whose problem a failed open is.
    private const int SqlitePermission = 3;
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteReadOnly = 8;
    private const int SqliteCorrupt = 11;
    private const int SqliteCantOpen = 14;
    private const int SqliteNotADatabase = 26;

    private enum Step { Opening, BackingUp, Upgrading }

    /// <summary>The person at this PC. The migration creates the row, and it is never removed.</summary>
    public const int OwnerId = 1;

    // One count per database file this process opened, shared by every object on that file.
    private static readonly ConcurrentDictionary<string, WriteCount> Counts = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _connectionString;
    private readonly WriteCount _writes;
    private readonly object _initLock = new();
    private bool _initialized;

    // Where ApplySchema is, for Describe. Written under _initLock.
    private volatile Step _step;
    private long _upgradingFrom;

    public LibraryDatabase(string path)
    {
        FilePath = path;
        _writes = Counts.GetOrAdd(Path.GetFullPath(path), _ => new WriteCount());
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
        }.ToString();
    }

    public string FilePath { get; }

    /// <summary>
    /// Moves each time something is written to the file through any <see cref="LibraryDatabase"/> on it, and never on a
    /// read. A write counts when its commit starts, which is before other connections can see it, and again when its
    /// connection closes. A read holds every commit so far when this is the same before and after it and
    /// <see cref="HasOpenWriter"/> is false after it.
    /// </summary>
    public long Writes => _writes.Value;

    /// <summary>Whether a connection that committed something is still open: its commits may not be over.</summary>
    public bool HasOpenWriter => _writes.OpenWriters > 0;

    /// <summary>Opens a new connection with WAL and foreign keys on. The caller disposes it.</summary>
    public SqliteConnection Open()
    {
        EnsureInitialized();
        return OpenConnection();
    }

    /// <summary>
    /// Sorts an exception from <see cref="Open"/> by what the person at this PC can do about it, and names the backup
    /// to go back to: the newest one for a damaged file, the one made before the upgrade for an upgrade that failed,
    /// and the one this version's format was saved under for a file from a newer version.
    /// </summary>
    public LibraryProblem Describe(Exception e)
    {
        var step = _step;
        var kind = e switch
        {
            LibraryNewerException => LibraryProblemKind.NewerThanApp,
            SqliteException { SqliteErrorCode: SqliteCorrupt or SqliteNotADatabase } => LibraryProblemKind.Damaged,
            SqliteException { SqliteErrorCode: SqliteBusy or SqliteLocked } => LibraryProblemKind.Busy,
            _ when step == Step.BackingUp => LibraryProblemKind.BackupFailed,
            _ when step == Step.Upgrading => LibraryProblemKind.UpgradeFailed,
            SqliteException { SqliteErrorCode: SqliteReadOnly or SqliteCantOpen or SqlitePermission } => LibraryProblemKind.Busy,
            IOException or UnauthorizedAccessException => LibraryProblemKind.Busy,
            _ => LibraryProblemKind.Other,
        };

        var backup = kind switch
        {
            LibraryProblemKind.Damaged => NewestBackup(),
            LibraryProblemKind.UpgradeFailed => ExistingBackup(Interlocked.Read(ref _upgradingFrom)),
            LibraryProblemKind.NewerThanApp => ExistingBackup(CurrentVersion),
            _ => null,
        };
        return new LibraryProblem(kind, backup);
    }

    private void EnsureInitialized()
    {
        if (Volatile.Read(ref _initialized)) return;
        lock (_initLock)
        {
            if (_initialized) return;
            ApplySchema();
            Volatile.Write(ref _initialized, true);
        }
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            // WAL is stored in the file, but setting it is cheap and keeps a copied or reset file honest.
            // NORMAL syncs the disk at checkpoints, where the default syncs on every commit (milliseconds per saved
            // position). In WAL mode a power cut can then lose the last commits and cannot damage the file.
            Execute(connection, "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL");
            CountWrites(connection);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private void ApplySchema()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(FilePath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        _step = Step.Opening;
        using var connection = OpenConnection();
        _step = Step.BackingUp;
        BackUpBeforeUpgrade(connection);
        _step = Step.Opening;
        // Not deferred: BEGIN IMMEDIATE takes the write lock up front, so two instances
        // opening a new file cannot both apply the schema.
        using var transaction = connection.BeginTransaction(deferred: false);
        var version = ReadVersion(connection);

        // A newer version may have changed what the tables mean, so this one does not read or write it.
        if (version > CurrentVersion) throw new LibraryNewerException(version, CurrentVersion);
        if (version == CurrentVersion) return;

        if (version == 0)
        {
            Execute(connection, LoadSchema());
            // A new database holds no parses yet, so none of them is out of date.
            Execute(connection,
                $"INSERT INTO meta(key, value) VALUES ('parser_version', '{PathParser.Version.ToString(CultureInfo.InvariantCulture)}')");
        }
        else
        {
            Interlocked.Exchange(ref _upgradingFrom, version);
            _step = Step.Upgrading;
            if (version < 2)
            {
                // v1 to v2: the meta table. No parser version is recorded, so the stored parses are redone once.
                Execute(connection, "CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)");
            }

            if (version < 3)
            {
                // v2 to v3: titles removed from Continue watching.
                Execute(connection,
                    "CREATE TABLE continue_dismissed (" +
                    "title_id INTEGER PRIMARY KEY REFERENCES titles(id) ON DELETE CASCADE, played_at TEXT NOT NULL)");
            }

            if (version < 4) MigrateToV4(connection);
            if (version < 5) MigrateToV5(connection);
            if (version < 6) MigrateToV6(connection);
            if (version < 7) MigrateToV7(connection);
            if (version < 8) MigrateToV8(connection);
            if (version < 9) MigrateToV9(connection);
            if (version < 10) MigrateToV10(connection);
            if (version < 11) MigrateToV11(connection);
            if (version < 12) MigrateToV12(connection);
            if (version < 13) MigrateToV13(connection);
            if (version < 14) MigrateToV14(connection);
            if (version < 15) MigrateToV15(connection);
            if (version < 16) MigrateToV16(connection);
            if (version < 17) MigrateToV17(connection);
            if (version < 18) MigrateToV18(connection);
        }

        Execute(connection, $"PRAGMA user_version = {CurrentVersion}");
        transaction.Commit();
        _step = Step.Opening;
    }

    /// <summary>
    /// An upgrade can't be undone, so an older database is backed up first, once, and the backup is never replaced:
    /// library.v3.bak for versions 1 to 3, library.vN.bak for each later version N. The SQLite backup API reads
    /// through the connection, so commits that are still only in the WAL are included. It writes to a .tmp name and
    /// moves it into place, so an interrupted backup is never mistaken for a finished one. A failure here stops the
    /// migration, which then retries on the next launch.
    /// </summary>
    private void BackUpBeforeUpgrade(SqliteConnection connection)
    {
        var version = ReadVersion(connection);
        if (version is < 1 or >= CurrentVersion) return;

        var backup = BackupPath(version);
        if (File.Exists(backup)) return;

        var temp = backup + ".tmp";
        File.Delete(temp);
        using (var destination = new SqliteConnection(
                   new SqliteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
        {
            destination.Open();
            connection.BackupDatabase(destination);
        }

        File.Move(temp, backup);
    }

    /// <summary>How old the weekly copy gets before <see cref="BackUpIfDue"/> replaces it.</summary>
    public static readonly TimeSpan BackupEvery = TimeSpan.FromDays(7);

    /// <summary>
    /// Copies the library to library.weekly.bak when the copy there is a week old or missing, and keeps the copy before
    /// it as library.weekly.old.bak. Watched marks, edits and collections exist nowhere else, and the copy made before
    /// an upgrade can be months old. A library that fails SQLite's own check is not copied, so damage never replaces a
    /// good copy. The two copies take twice the library's size on disk.
    /// </summary>
    /// <returns>Whether a copy was made.</returns>
    /// <exception cref="SqliteException">The library failed its check; <see cref="Describe"/> sorts it as damaged.</exception>
    public bool BackUpIfDue(TimeProvider time)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var weekly = WeeklyBackupPath;
        if (File.Exists(weekly) && now - File.GetLastWriteTimeUtc(weekly) < BackupEvery) return false;

        using var connection = Open();
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA quick_check(1)";
            if (check.ExecuteScalar() as string != "ok")
                throw new SqliteException("The library file failed its check.", SqliteCorrupt);
        }

        var temp = weekly + ".tmp";
        try
        {
            File.Delete(temp);
            using (var destination = new SqliteConnection(
                       new SqliteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
            {
                destination.Open();
                connection.BackupDatabase(destination);
            }

            // The file's own time is what says when the next copy is due, so it comes from the same clock.
            File.SetLastWriteTimeUtc(temp, now);
            if (File.Exists(weekly)) File.Move(weekly, WeeklyBeforePath, overwrite: true);
            File.Move(temp, weekly);
            return true;
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private string BackupFolder => Path.GetDirectoryName(Path.GetFullPath(FilePath))!;

    private string WeeklyBackupPath => Path.Combine(BackupFolder, "library.weekly.bak");

    private string WeeklyBeforePath => Path.Combine(BackupFolder, "library.weekly.old.bak");

    private string BackupPath(long version) =>
        Path.Combine(BackupFolder, string.Create(CultureInfo.InvariantCulture, $"library.v{Math.Max(version, 3)}.bak"));

    private string? ExistingBackup(long version) => version >= 1 && File.Exists(BackupPath(version)) ? BackupPath(version) : null;

    // The copy written last: a weekly one, or the one made before the latest upgrade when that came after it.
    private string? NewestBackup()
    {
        try
        {
            var beforeUpgrade = Directory.EnumerateFiles(BackupFolder, "library.v*.bak")
                .Select(path => (Path: path, Name: Path.GetFileName(path)))
                .Select(file => (file.Path, Version: int.TryParse(file.Name.AsSpan("library.v".Length, file.Name.Length - "library.v.bak".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : -1))
                .Where(file => file.Version > 0)
                .OrderByDescending(file => file.Version)
                .Select(file => file.Path)
                .FirstOrDefault();
            return new[] { beforeUpgrade, WeeklyBackupPath, WeeklyBeforePath }
                .Where(path => path is not null && File.Exists(path))
                .MaxBy(path => File.GetLastWriteTimeUtc(path!));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void MigrateToV4(SqliteConnection connection)
    {
        // SQLite can't change a primary key in place, so progress and continue_dismissed are rebuilt:
        // create, copy, drop, rename. The owner row comes first because the copies point at it.
        Execute(connection,
            """
            CREATE TABLE users (
                id            INTEGER PRIMARY KEY AUTOINCREMENT,
                name          TEXT    NOT NULL UNIQUE COLLATE NOCASE,
                password_hash TEXT,
                role          TEXT    NOT NULL CHECK (role IN ('owner', 'viewer')),
                disabled      INTEGER NOT NULL DEFAULT 0,
                all_folders   INTEGER NOT NULL DEFAULT 1,
                created_at    TEXT    NOT NULL,
                last_seen     TEXT
            );
            INSERT INTO users(id, name, role, created_at) VALUES (1, 'Owner', 'owner', strftime('%Y-%m-%dT%H:%M:%fZ', 'now'));

            CREATE TABLE user_folders (
                user_id   INTEGER NOT NULL REFERENCES users(id)   ON DELETE CASCADE,
                folder_id INTEGER NOT NULL REFERENCES folders(id) ON DELETE CASCADE,
                PRIMARY KEY (user_id, folder_id)
            );
            CREATE INDEX ix_user_folders_folder ON user_folders(folder_id);

            CREATE TABLE devices (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id      INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                name         TEXT    NOT NULL,
                token_hash   TEXT    NOT NULL UNIQUE,
                created_at   TEXT    NOT NULL,
                last_seen    TEXT,
                last_address TEXT
            );
            CREATE INDEX ix_devices_user ON devices(user_id);

            CREATE TABLE invites (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id    INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                code_hash  TEXT    NOT NULL UNIQUE,
                created_at TEXT    NOT NULL,
                expires_at TEXT    NOT NULL,
                used_at    TEXT
            );
            CREATE INDEX ix_invites_user ON invites(user_id);

            CREATE TABLE sharing_log (
                id      INTEGER PRIMARY KEY AUTOINCREMENT,
                at      TEXT    NOT NULL,
                user_id INTEGER REFERENCES users(id) ON DELETE SET NULL,
                kind    TEXT    NOT NULL,
                detail  TEXT    NOT NULL
            );

            CREATE TABLE progress_v4 (
                user_id     INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                file_id     INTEGER NOT NULL REFERENCES files(id) ON DELETE CASCADE,
                position_s  REAL    NOT NULL DEFAULT 0,
                duration_s  REAL    NOT NULL DEFAULT 0,
                watched     INTEGER NOT NULL DEFAULT 0,
                last_played TEXT,
                PRIMARY KEY (user_id, file_id)
            );
            INSERT INTO progress_v4(user_id, file_id, position_s, duration_s, watched, last_played)
                SELECT 1, file_id, position_s, duration_s, watched, last_played FROM progress;
            DROP TABLE progress;
            ALTER TABLE progress_v4 RENAME TO progress;
            CREATE INDEX ix_progress_last_played ON progress(last_played);
            CREATE INDEX ix_progress_file ON progress(file_id);

            CREATE TABLE continue_dismissed_v4 (
                user_id   INTEGER NOT NULL REFERENCES users(id)  ON DELETE CASCADE,
                title_id  INTEGER NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
                played_at TEXT    NOT NULL,
                PRIMARY KEY (user_id, title_id)
            );
            INSERT INTO continue_dismissed_v4(user_id, title_id, played_at)
                SELECT 1, title_id, played_at FROM continue_dismissed;
            DROP TABLE continue_dismissed;
            ALTER TABLE continue_dismissed_v4 RENAME TO continue_dismissed;
            CREATE INDEX ix_continue_dismissed_title ON continue_dismissed(title_id);
            """);
    }

    // v4 to v5: the metadata caches, the request counters and the recent searches. Same text as Schema.sql.
    private static void MigrateToV5(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE title_cache (
            scope           TEXT    NOT NULL CHECK (scope IN ('library', 'search')),
            kind            TEXT    NOT NULL,
            tmdb_id         INTEGER NOT NULL,
            json            TEXT    NOT NULL,
            fetched_at      TEXT    NOT NULL,
            imdb_fetched_at TEXT,
            PRIMARY KEY (scope, kind, tmdb_id)
        );

        CREATE TABLE season_cache (
            scope           TEXT    NOT NULL CHECK (scope IN ('library', 'search')),
            tmdb_id         INTEGER NOT NULL,
            season          INTEGER NOT NULL,
            json            TEXT    NOT NULL,
            fetched_at      TEXT    NOT NULL,
            imdb_fetched_at TEXT,
            PRIMARY KEY (scope, tmdb_id, season)
        );

        CREATE TABLE api_usage (
            id      INTEGER PRIMARY KEY AUTOINCREMENT,
            service TEXT    NOT NULL,
            at      TEXT    NOT NULL
        );
        CREATE INDEX ix_api_usage_service_at ON api_usage(service, at);

        CREATE TABLE recent_searches (
            query     TEXT PRIMARY KEY COLLATE NOCASE,
            last_used TEXT NOT NULL
        );
        """);

    // v5 to v6: collections and the poster override. Same text as Schema.sql.
    private static void MigrateToV6(SqliteConnection connection) => Execute(connection,
        """
        ALTER TABLE overrides ADD COLUMN poster_path TEXT;

        CREATE TABLE collections (
            id   INTEGER PRIMARY KEY AUTOINCREMENT,
            name TEXT    NOT NULL
        );

        CREATE TABLE collection_titles (
            title_id      INTEGER PRIMARY KEY REFERENCES titles(id) ON DELETE CASCADE,
            collection_id INTEGER NOT NULL REFERENCES collections(id) ON DELETE CASCADE
        );
        CREATE INDEX ix_collection_titles_collection ON collection_titles(collection_id);
        """);

    // To v7: genres and people on titles, and the watchlist. Same text as Schema.sql.
    private static void MigrateToV7(SqliteConnection connection) => Execute(connection,
        """
        ALTER TABLE titles ADD COLUMN facts TEXT;

        CREATE TABLE watchlist (
            kind     TEXT    NOT NULL,
            tmdb_id  INTEGER NOT NULL,
            added_at TEXT    NOT NULL,
            PRIMARY KEY (kind, tmdb_id)
        );
        """);

    // To v8: both ratings of a title and whose the shown one is. Until now rating held the one shown, so both values
    // come from the stored source answers; a title with none stored had TMDB's.
    private static void MigrateToV8(SqliteConnection connection) => Execute(connection,
        """
        ALTER TABLE titles ADD COLUMN tmdb_rating REAL;
        ALTER TABLE titles ADD COLUMN imdb_rating REAL;
        ALTER TABLE titles ADD COLUMN rating_source TEXT;

        UPDATE titles SET
            tmdb_rating = (SELECT json_extract(c.json, '$.rating') FROM title_cache c
                           WHERE c.scope = 'library' AND c.kind = titles.kind AND c.tmdb_id = titles.tmdb_id),
            imdb_rating = (SELECT json_extract(c.json, '$.imdbRating') FROM title_cache c
                           WHERE c.scope = 'library' AND c.kind = titles.kind AND c.tmdb_id = titles.tmdb_id)
        WHERE tmdb_id IS NOT NULL;

        UPDATE titles SET tmdb_rating = rating
        WHERE tmdb_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM title_cache c
                                                  WHERE c.scope = 'library' AND c.kind = titles.kind AND c.tmdb_id = titles.tmdb_id);

        UPDATE titles SET rating_source = CASE
            WHEN rating IS NULL THEN NULL
            WHEN imdb_rating IS NOT NULL AND rating = imdb_rating AND (tmdb_rating IS NULL OR rating <> tmdb_rating) THEN 'imdb'
            ELSE 'tmdb' END;
        """);

    // To v9: the episode ratings typed by the user. Same text as Schema.sql.
    private static void MigrateToV9(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE episode_ratings (
            show_id INTEGER NOT NULL,
            season  INTEGER NOT NULL,
            episode INTEGER NOT NULL,
            source  INTEGER NOT NULL,
            rating  REAL    NOT NULL CHECK (rating BETWEEN 0 AND 10),
            PRIMARY KEY (show_id, season, episode, source)
        );
        """);

    // To v10: the watched mark of a whole show. Same text as Schema.sql.
    private static void MigrateToV10(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE show_watched (
            user_id   INTEGER NOT NULL REFERENCES users(id)  ON DELETE CASCADE,
            title_id  INTEGER NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
            marked_at TEXT    NOT NULL,
            PRIMARY KEY (user_id, title_id)
        );
        CREATE INDEX ix_show_watched_title ON show_watched(title_id);
        """);

    // To v11: a title in several collections, and watchlist titles in collections. The key of collection_titles
    // changes, so the table is rebuilt. Same text as Schema.sql.
    private static void MigrateToV11(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE collection_titles_v11 (
            collection_id INTEGER NOT NULL REFERENCES collections(id) ON DELETE CASCADE,
            title_id      INTEGER NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
            PRIMARY KEY (collection_id, title_id)
        );
        INSERT INTO collection_titles_v11(collection_id, title_id) SELECT collection_id, title_id FROM collection_titles;
        DROP TABLE collection_titles;
        ALTER TABLE collection_titles_v11 RENAME TO collection_titles;
        CREATE INDEX ix_collection_titles_title ON collection_titles(title_id);

        CREATE TABLE collection_saved (
            collection_id INTEGER NOT NULL REFERENCES collections(id) ON DELETE CASCADE,
            kind          TEXT    NOT NULL,
            tmdb_id       INTEGER NOT NULL,
            PRIMARY KEY (collection_id, kind, tmdb_id)
        );
        """);

    // To v12: a custom order for the collections and for the titles in each. Every place starts at 0, which lists by name.
    private static void MigrateToV12(SqliteConnection connection) => Execute(connection,
        """
        ALTER TABLE collections ADD COLUMN position INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE collection_titles ADD COLUMN position INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE collection_saved ADD COLUMN position INTEGER NOT NULL DEFAULT 0;
        """);

    // To v13: a custom order for the Movies and Shows pages. No title has a place yet. Same text as Schema.sql.
    private static void MigrateToV13(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE title_order (
            title_id INTEGER PRIMARY KEY REFERENCES titles(id) ON DELETE CASCADE,
            position INTEGER NOT NULL
        );
        """);

    // To v14: the TMDB id found for a title keyed by its IMDb number, and the answers of the sources that fill a
    // title's gaps. Both start empty. Same text as Schema.sql.
    private static void MigrateToV14(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE title_ids (
            kind    TEXT    NOT NULL,
            key     INTEGER NOT NULL,
            tmdb_id INTEGER,
            PRIMARY KEY (kind, key)
        );
        CREATE INDEX ix_title_ids_tmdb ON title_ids(kind, tmdb_id);

        CREATE TABLE source_answers (
            kind       TEXT    NOT NULL,
            key        INTEGER NOT NULL,
            source     TEXT    NOT NULL,
            json       TEXT    NOT NULL,
            fetched_at TEXT    NOT NULL,
            PRIMARY KEY (kind, key, source)
        );
        """);

    // To v15: a picture for a collection's tile. No collection has one yet.
    private static void MigrateToV15(SqliteConnection connection) =>
        Execute(connection, "ALTER TABLE collections ADD COLUMN poster_path TEXT;");

    // A show's file that identification gave no episode may be a part of one ("Story. Part 2" of a film TMDB lists
    // whole), which is linked now: those files are identified again. A file matched by hand keeps its match.
    private static void MigrateToV16(SqliteConnection connection) => Execute(connection,
        """
        ALTER TABLE file_episodes ADD COLUMN part INTEGER;
        UPDATE files SET status = 'pending'
        WHERE status = 'matched'
          AND NOT EXISTS (SELECT 1 FROM file_episodes fe WHERE fe.file_id = files.id)
          AND EXISTS (SELECT 1 FROM file_titles ft JOIN titles t ON t.id = ft.title_id
                      WHERE ft.file_id = files.id AND t.kind = 'show' AND ft.source IN ('auto', 'id_tag', 'rule'));
        """);

    // To v17: watch history kept per episode and title, from the watched files (an episode in parts once every part is
    // watched) and the shows' own marks. A play with no time (rows from before v4) takes the time of the migration.
    // Same text as Schema.sql.
    private static void MigrateToV17(SqliteConnection connection) => Execute(connection,
        """
        CREATE TABLE title_watched (
            user_id     INTEGER NOT NULL REFERENCES users(id)  ON DELETE CASCADE,
            title_id    INTEGER NOT NULL REFERENCES titles(id) ON DELETE CASCADE,
            watched_at  TEXT    NOT NULL,
            via_file_id INTEGER REFERENCES files(id) ON DELETE SET NULL,
            PRIMARY KEY (user_id, title_id)
        );
        CREATE INDEX ix_title_watched_title ON title_watched(title_id);
        CREATE INDEX ix_title_watched_file ON title_watched(via_file_id);

        CREATE TABLE episode_watched (
            user_id     INTEGER NOT NULL REFERENCES users(id)    ON DELETE CASCADE,
            episode_id  INTEGER NOT NULL REFERENCES episodes(id) ON DELETE CASCADE,
            watched_at  TEXT    NOT NULL,
            via_file_id INTEGER REFERENCES files(id) ON DELETE SET NULL,
            PRIMARY KEY (user_id, episode_id)
        );
        CREATE INDEX ix_episode_watched_episode ON episode_watched(episode_id);
        CREATE INDEX ix_episode_watched_file ON episode_watched(via_file_id);

        -- The latest play wins: with one MAX, SQLite takes file_id from the row that holds it.
        WITH w AS (
            SELECT p.user_id, fe.episode_id, fe.part, p.file_id,
                   COALESCE(p.last_played, strftime('%Y-%m-%dT%H:%M:%fZ', 'now')) AS at
            FROM progress p JOIN file_episodes fe ON fe.file_id = p.file_id
            WHERE p.watched = 1)
        INSERT INTO episode_watched(user_id, episode_id, watched_at, via_file_id)
        SELECT user_id, episode_id, MAX(at), file_id FROM w
        WHERE part IS NULL
           OR (SELECT COUNT(DISTINCT w2.part) FROM w w2
               WHERE w2.user_id = w.user_id AND w2.episode_id = w.episode_id AND w2.part IS NOT NULL)
            = (SELECT COUNT(DISTINCT fe.part) FROM file_episodes fe WHERE fe.episode_id = w.episode_id AND fe.part IS NOT NULL)
        GROUP BY user_id, episode_id;

        INSERT INTO title_watched(user_id, title_id, watched_at, via_file_id)
        SELECT user_id, title_id, MAX(at), file_id FROM (
            SELECT p.user_id, ft.title_id, p.file_id,
                   COALESCE(p.last_played, strftime('%Y-%m-%dT%H:%M:%fZ', 'now')) AS at
            FROM progress p
            JOIN file_titles ft ON ft.file_id = p.file_id
            JOIN titles t ON t.id = ft.title_id
            WHERE p.watched = 1 AND t.kind = 'movie')
        GROUP BY user_id, title_id;

        INSERT INTO title_watched(user_id, title_id, watched_at) SELECT user_id, title_id, marked_at FROM show_watched;
        DROP TABLE show_watched;
        """);

    // To v18: a switch for downloads on each account. Every account keeps the downloads it had. Same text as Schema.sql.
    private static void MigrateToV18(SqliteConnection connection) => Execute(connection,
        "ALTER TABLE users ADD COLUMN can_download INTEGER NOT NULL DEFAULT 1");

    private static long ReadVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
    }

    // SQLite calls the hook as a commit that wrote something starts, before other connections can see it.
    private void CountWrites(SqliteConnection connection)
    {
        var writer = new Writer(_writes);
        SQLitePCL.raw.sqlite3_commit_hook(connection.Handle, writer.OnCommit, null);
        connection.StateChange += writer.OnStateChange;
    }

    private sealed class WriteCount
    {
        private long _value;
        private int _openWriters;

        public long Value => Interlocked.Read(ref _value);

        public int OpenWriters => Volatile.Read(ref _openWriters);

        // A reader checks the count and then the writers, so each step leaves one of the two saying "don't keep".
        public void Committing(bool first)
        {
            if (first) Interlocked.Increment(ref _openWriters);
            Interlocked.Increment(ref _value);
        }

        public void Closed()
        {
            Interlocked.Increment(ref _value);
            Interlocked.Decrement(ref _openWriters);
        }
    }

    private sealed class Writer(WriteCount count)
    {
        private int _wrote;

        public int OnCommit(object userData)
        {
            count.Committing(first: Interlocked.Exchange(ref _wrote, 1) == 0);
            return 0; // let the commit go ahead
        }

        public void OnStateChange(object sender, StateChangeEventArgs e)
        {
            if (e.CurrentState == ConnectionState.Closed && Interlocked.Exchange(ref _wrote, 0) == 1) count.Closed();
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string LoadSchema()
    {
        using var stream = typeof(LibraryDatabase).Assembly.GetManifestResourceStream(SchemaResource)
            ?? throw new InvalidOperationException($"Embedded resource {SchemaResource} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
