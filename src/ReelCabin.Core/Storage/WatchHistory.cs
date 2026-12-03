using Dapper;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Storage;

/// <summary>
/// What each account watched, per episode (episode_watched) and per title (title_watched), kept after the files go.
/// Every write runs inside the caller's transaction, next to the progress change it follows from.
/// </summary>
internal static class WatchHistory
{
    /// <summary>
    /// Records the files as watched: each episode a file holds whole, an episode held in parts once every part has a
    /// watched file for the account, and a movie. A mark already there keeps its time and file.
    /// </summary>
    /// <param name="at">The time of the marks, as <see cref="FileStore.FormatTime"/> text.</param>
    public static void Mark(SqliteConnection connection, SqliteTransaction transaction, int userId, IReadOnlyCollection<int> fileIds, string at)
    {
        var rows = fileIds.Select(fileId => new { userId, fileId, at }).ToList();
        connection.Execute(
            """
            INSERT INTO episode_watched(user_id, episode_id, watched_at, via_file_id)
            SELECT @userId, fe.episode_id, @at, @fileId FROM file_episodes fe
            WHERE fe.file_id = @fileId
              AND (fe.part IS NULL
                   OR (SELECT COUNT(DISTINCT a.part) FROM file_episodes a
                       WHERE a.episode_id = fe.episode_id AND a.part IS NOT NULL)
                    = (SELECT COUNT(DISTINCT a.part) FROM file_episodes a
                       JOIN progress p ON p.file_id = a.file_id AND p.user_id = @userId AND p.watched = 1
                       WHERE a.episode_id = fe.episode_id AND a.part IS NOT NULL))
            ON CONFLICT DO NOTHING
            """,
            rows, transaction);
        connection.Execute(
            """
            INSERT INTO title_watched(user_id, title_id, watched_at, via_file_id)
            SELECT @userId, ft.title_id, @at, @fileId FROM file_titles ft JOIN titles t ON t.id = ft.title_id
            WHERE ft.file_id = @fileId AND t.kind = 'movie'
            ON CONFLICT DO NOTHING
            """,
            rows, transaction);
    }

    /// <summary>
    /// Takes back the marks of the episodes and the movie the files hold. A file that holds an episode or the movie
    /// whole also clears the watched flag of the account's other files of it, with the finished position reset as
    /// <see cref="ProgressStore.SetWatched(int, int, bool)"/> does; unmarking one part leaves the other parts alone.
    /// </summary>
    public static void Unmark(SqliteConnection connection, SqliteTransaction transaction, int userId, IReadOnlyCollection<int> fileIds)
    {
        var rows = fileIds.Select(fileId => new { userId, fileId }).ToList();
        // The CASE is WatchRules.IsWatched, written in SQL.
        connection.Execute(
            """
            UPDATE progress SET watched = 0,
                position_s = CASE WHEN duration_s > 0 AND position_s * 10 >= duration_s * 9 THEN 0 ELSE position_s END
            WHERE user_id = @userId AND watched = 1 AND file_id <> @fileId AND file_id IN (
                SELECT other.file_id FROM file_episodes mine JOIN file_episodes other ON other.episode_id = mine.episode_id
                WHERE mine.file_id = @fileId AND mine.part IS NULL
                UNION
                SELECT other.file_id FROM file_titles mine
                JOIN titles t ON t.id = mine.title_id AND t.kind = 'movie'
                JOIN file_titles other ON other.title_id = mine.title_id
                WHERE mine.file_id = @fileId)
            """,
            rows, transaction);
        connection.Execute(
            """
            DELETE FROM episode_watched
            WHERE user_id = @userId AND episode_id IN (SELECT episode_id FROM file_episodes WHERE file_id = @fileId)
            """,
            rows, transaction);
        connection.Execute(
            """
            DELETE FROM title_watched
            WHERE user_id = @userId AND title_id IN (
                SELECT ft.title_id FROM file_titles ft JOIN titles t ON t.id = ft.title_id
                WHERE ft.file_id = @fileId AND t.kind = 'movie')
            """,
            rows, transaction);
    }
}
