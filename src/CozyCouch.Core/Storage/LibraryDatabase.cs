using System.Globalization;
using CozyCouch.Core.Parsing;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Storage;

/// <summary>
/// Opens connections to the library database and brings its schema up to date.
/// Every store takes one of these and calls <see cref="Open"/> per operation.
/// </summary>
public sealed class LibraryDatabase
{
    private const int CurrentVersion = 10;
    private const string SchemaResource = "Schema.sql";

    /// <summary>The person at this PC. The migration creates the row, and it is never removed.</summary>
    public const int OwnerId = 1;

    private readonly string _connectionString;
    private readonly object _initLock = new();
    private bool _initialized;

    public LibraryDatabase(string path)
    {
        FilePath = path;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
        }.ToString();
    }

    public string FilePath { get; }

    /// <summary>Opens a new connection with WAL and foreign keys on. The caller disposes it.</summary>
    public SqliteConnection Open()
    {
        EnsureInitialized();
        return OpenConnection();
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
            Execute(connection, "PRAGMA journal_mode = WAL");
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

        using var connection = OpenConnection();
        BackUpBeforeUpgrade(connection);
        // Not deferred: BEGIN IMMEDIATE takes the write lock up front, so two instances
        // opening a new file cannot both apply the schema.
        using var transaction = connection.BeginTransaction(deferred: false);
        var version = ReadVersion(connection);
        if (version >= CurrentVersion) return;

        if (version == 0)
        {
            Execute(connection, LoadSchema());
            // A new database holds no parses yet, so none of them is out of date.
            Execute(connection,
                $"INSERT INTO meta(key, value) VALUES ('parser_version', '{PathParser.Version.ToString(CultureInfo.InvariantCulture)}')");
        }
        else
        {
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
        }

        Execute(connection, $"PRAGMA user_version = {CurrentVersion}");
        transaction.Commit();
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

        var name = string.Create(CultureInfo.InvariantCulture, $"library.v{Math.Max(version, 3)}.bak");

        var backup = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(FilePath))!, name);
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

    private static long ReadVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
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
