using System.IO;
using Microsoft.Data.Sqlite;

namespace CloudCoreMediaPlayer;

public sealed class PlaybackHistory : IDisposable
{
    private readonly SqliteConnection _db;

    public PlaybackHistory(string dbPath)
    {
        if (dbPath != ":memory:")
        {
            dbPath = Path.GetFullPath(dbPath);
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        }
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = dbPath, Pooling = false, DefaultTimeout = 1
        }.ToString());
        try
        {
            _db.Open();
            using var command = _db.CreateCommand();
            command.CommandText = """
                PRAGMA secure_delete = ON;
                CREATE TABLE IF NOT EXISTS resume_positions (
                    path TEXT PRIMARY KEY COLLATE NOCASE,
                    position_ms INTEGER NOT NULL CHECK (position_ms > 0)
                );
                """;
            command.ExecuteNonQuery();
        }
        catch
        {
            _db.Dispose();
            throw;
        }
    }

    public void SavePosition(string source, long milliseconds)
    {
        if (!MediaFiles.IsLocalPath(source) || MediaFiles.IsPlaylist(source)) return;
        using var command = _db.CreateCommand();
        command.Parameters.AddWithValue("$path", source);
        if (milliseconds > 0)
        {
            command.CommandText = """
                INSERT INTO resume_positions (path, position_ms) VALUES ($path, $position)
                ON CONFLICT (path) DO UPDATE SET position_ms = excluded.position_ms;
                """;
            command.Parameters.AddWithValue("$position", milliseconds);
        }
        else
        {
            command.CommandText = "DELETE FROM resume_positions WHERE path = $path";
        }
        command.ExecuteNonQuery();
    }

    public long Position(string source)
    {
        if (!MediaFiles.IsLocalPath(source) || MediaFiles.IsPlaylist(source)) return 0;
        using var command = _db.CreateCommand();
        command.CommandText = "SELECT position_ms FROM resume_positions WHERE path = $path";
        command.Parameters.AddWithValue("$path", source);
        return command.ExecuteScalar() is long value ? value : 0;
    }

    public void Clear()
    {
        using var command = _db.CreateCommand();
        command.CommandText = "DELETE FROM resume_positions";
        command.ExecuteNonQuery();
    }

    public void Dispose() => _db.Dispose();
}
