using System.IO;
using Microsoft.Data.Sqlite;

namespace CloudCoreMediaPlayer;

internal sealed class VideoBookmarks : IDisposable
{
    private readonly SqliteConnection _connection;

    internal VideoBookmarks(string? directory)
    {
        if (directory != null) Directory.CreateDirectory(directory);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = directory == null ? ":memory:" : Path.Combine(directory, "bookmarks.db"),
            Pooling = false, DefaultTimeout = 1
        }.ToString());
        try
        {
            _connection.Open();
            using var command = _connection.CreateCommand();
            command.CommandText = """
                PRAGMA secure_delete = ON;
                CREATE TABLE IF NOT EXISTS bookmarks (
                    path TEXT NOT NULL COLLATE NOCASE,
                    time_ms INTEGER NOT NULL CHECK(time_ms >= 0),
                    PRIMARY KEY (path, time_ms)
                ) WITHOUT ROWID;
                """;
            command.ExecuteNonQuery();
        }
        catch { _connection.Dispose(); throw; }
    }

    internal IReadOnlyList<long> Read(string source)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT time_ms FROM bookmarks WHERE path = $path ORDER BY time_ms";
        command.Parameters.AddWithValue("$path", source);
        using var reader = command.ExecuteReader();
        var positions = new List<long>();
        while (reader.Read()) positions.Add(reader.GetInt64(0));
        return positions;
    }

    internal void Set(string source, long time, bool add)
    {
        if (!MediaFiles.IsLocalPath(source) || MediaFiles.IsPlaylist(source) || time < 0) return;
        using var command = _connection.CreateCommand();
        command.CommandText = add
            ? "INSERT OR IGNORE INTO bookmarks (path, time_ms) VALUES ($path, $time)"
            : "DELETE FROM bookmarks WHERE path = $path AND time_ms = $time";
        command.Parameters.AddWithValue("$path", source);
        command.Parameters.AddWithValue("$time", time);
        command.ExecuteNonQuery();
    }

    public void Dispose() => _connection.Dispose();
}
