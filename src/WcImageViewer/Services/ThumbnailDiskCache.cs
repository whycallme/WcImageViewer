using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Data.Sqlite;

namespace WcImageViewer.Services;

public sealed record StoredThumbnail(int Width, int Height, byte[] Data);

public readonly record struct StoredInfo(long Size, long MtimeTicks, int Width, int Height, bool HasThumbnail);

/// <summary>
/// Persistent thumbnail store in one SQLite file. Each row is a JPEG thumbnail plus the original
/// pixel size, keyed by path and reused only while the file's size and last-write time still match.
/// A row with empty data records a file that could not be decoded, so it is not retried until it changes.
/// </summary>
public sealed class ThumbnailDiskCache
{
    // Matches the slider maximum (320) so no displayed size is an upscale.
    public const int CacheSide = 320;
    public const int JpegQuality = 85;
    public const long MaxStoredBytes = 2L * 1024 * 1024 * 1024;

    public static ThumbnailDiskCache Shared { get; } = new();

    private readonly string _dbPath;
    private readonly object _gate = new();
    private SqliteConnection? _connection;
    private bool _disabled;

    public ThumbnailDiskCache()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WcImageViewer",
            "thumbs");
        _dbPath = Path.Combine(root, "thumbs.db");
    }

    // Runs one operation under the lock on the shared connection. Cache failures only disable the cache.
    private T WithConnection<T>(Func<SqliteConnection, T> action, T fallback)
    {
        lock (_gate)
        {
            try
            {
                var conn = Open();
                return conn is null ? fallback : action(conn);
            }
            catch (Exception ex) when (IsCacheFailure(ex))
            {
                Disable(ex);
                return fallback;
            }
        }
    }

    public StoredThumbnail? Get(string path, long size, long mtimeTicks)
    {
        return WithConnection<StoredThumbnail?>(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT width, height, data, last_access FROM thumbs WHERE path = $p AND size = $s AND mtime = $m";
            Bind(cmd, path, size, mtimeTicks);
            StoredThumbnail result;
            long lastAccess;
            using (var reader = cmd.ExecuteReader())
            {
                if (!reader.Read())
                {
                    return null;
                }

                result = new StoredThumbnail(reader.GetInt32(0), reader.GetInt32(1), (byte[])reader.GetValue(2));
                lastAccess = reader.GetInt64(3);
            }

            // Refresh last_access at most once a day, so reads stay cheap.
            if (lastAccess < DateTime.UtcNow.AddDays(-1).Ticks)
            {
                using var touch = conn.CreateCommand();
                touch.CommandText = "UPDATE thumbs SET last_access = $a WHERE path = $p";
                touch.Parameters.AddWithValue("$a", DateTime.UtcNow.Ticks);
                touch.Parameters.AddWithValue("$p", path);
                touch.ExecuteNonQuery();
            }

            return result;
        }, null);
    }

    /// <summary>Returns stored size/date/pixel info for every image directly inside <paramref name="folder"/>.</summary>
    public Dictionary<string, StoredInfo> LoadFolderInfos(string folder)
    {
        var folderTrimmed = folder.TrimEnd('\\', '/');
        var prefix = folderTrimmed + "\\";
        return WithConnection(conn =>
        {
            var result = new Dictionary<string, StoredInfo>(StringComparer.OrdinalIgnoreCase);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT path, size, mtime, width, height, LENGTH(data) > 0 FROM thumbs WHERE path >= $lo AND path < $hi";
            cmd.Parameters.AddWithValue("$lo", prefix);
            cmd.Parameters.AddWithValue("$hi", prefix + '￿');
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var path = reader.GetString(0);
                var dir = Path.GetDirectoryName(path);
                if (dir is null || !string.Equals(dir, folderTrimmed, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result[path] = new StoredInfo(reader.GetInt64(1), reader.GetInt64(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetBoolean(5));
            }

            return result;
        }, new Dictionary<string, StoredInfo>(StringComparer.OrdinalIgnoreCase));
    }

    public void Put(string path, long size, long mtimeTicks, int width, int height, byte[] jpeg)
    {
        WithConnection(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR REPLACE INTO thumbs(path, size, mtime, width, height, data, last_access) VALUES($p, $s, $m, $w, $h, $d, $a)";
            Bind(cmd, path, size, mtimeTicks);
            cmd.Parameters.AddWithValue("$w", width);
            cmd.Parameters.AddWithValue("$h", height);
            cmd.Parameters.AddWithValue("$d", jpeg);
            cmd.Parameters.AddWithValue("$a", DateTime.UtcNow.Ticks);
            cmd.ExecuteNonQuery();
            return true;
        }, false);
    }

    /// <summary>Removes rows for files that no longer exist.</summary>
    public void Delete(IEnumerable<string> paths)
    {
        WithConnection(conn =>
        {
            using var tx = conn.BeginTransaction();
            foreach (var path in paths)
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM thumbs WHERE path = $p";
                del.Parameters.AddWithValue("$p", path);
                del.ExecuteNonQuery();
            }

            tx.Commit();
            return true;
        }, false);
    }

    /// <summary>Removes least-recently-used rows until the store is under MaxStoredBytes.</summary>
    public void Trim()
    {
        // 파일 크기가 상한 이하이면 데이터 합계도 상한 이하다. 전체 테이블을 훑는 쿼리를 락 안에서 돌리지 않도록 먼저 거른다.
        try
        {
            if (new FileInfo(_dbPath).Length <= MaxStoredBytes)
            {
                return;
            }
        }
        catch (IOException)
        {
            return;
        }

        WithConnection(conn =>
        {
            long total;
            using (var sum = conn.CreateCommand())
            {
                sum.CommandText = "SELECT COALESCE(SUM(LENGTH(data)), 0) FROM thumbs";
                total = Convert.ToInt64(sum.ExecuteScalar());
            }

            if (total <= MaxStoredBytes)
            {
                return true;
            }

            var victims = new List<string>();
            using (var pick = conn.CreateCommand())
            {
                pick.CommandText = "SELECT path, LENGTH(data) FROM thumbs ORDER BY last_access ASC";
                using var reader = pick.ExecuteReader();
                while (total > MaxStoredBytes && reader.Read())
                {
                    victims.Add(reader.GetString(0));
                    total -= reader.GetInt64(1);
                }
            }

            using var tx = conn.BeginTransaction();
            foreach (var victim in victims)
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM thumbs WHERE path = $p";
                del.Parameters.AddWithValue("$p", victim);
                del.ExecuteNonQuery();
            }

            tx.Commit();
            return true;
        }, false);
    }

    private SqliteConnection? Open()
    {
        if (_disabled)
        {
            return null;
        }

        if (_connection is not null)
        {
            return _connection;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        var conn = new SqliteConnection($"Data Source={_dbPath}");
        conn.Open();
        using (var pragma = conn.CreateCommand())
        {
            // 기본(롤백 저널 + FULL 동기화)은 썸네일 한 장을 쓸 때마다 fsync 를 해서, 하나뿐인 연결 락을 오래 잡는다.
            // 이 DB 는 다시 만들 수 있는 캐시이므로 WAL + NORMAL 로 쓰기를 가볍게 하고 락 대기를 줄인다.
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            pragma.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            // Early builds used a table without width/height; it is only a cache, so rebuild it.
            cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('thumbs') WHERE name = 'width'";
            if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
            {
                using var drop = conn.CreateCommand();
                drop.CommandText = "DROP TABLE IF EXISTS thumbs";
                drop.ExecuteNonQuery();
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS thumbs (
                    path TEXT PRIMARY KEY COLLATE NOCASE,
                    size INTEGER NOT NULL,
                    mtime INTEGER NOT NULL,
                    width INTEGER NOT NULL,
                    height INTEGER NOT NULL,
                    data BLOB NOT NULL,
                    last_access INTEGER NOT NULL);
                CREATE INDEX IF NOT EXISTS idx_thumbs_access ON thumbs(last_access);
                """;
            cmd.ExecuteNonQuery();
        }

        _connection = conn;
        return conn;
    }

    private static void Bind(SqliteCommand cmd, string path, long size, long mtimeTicks)
    {
        cmd.Parameters.AddWithValue("$p", path);
        cmd.Parameters.AddWithValue("$s", size);
        cmd.Parameters.AddWithValue("$m", mtimeTicks);
    }

    private void Disable(Exception ex)
    {
        // Database-level failures switch the cache off for this run; file-level ones are retried next time.
        if (ex is SqliteException)
        {
            _disabled = true;
        }
    }

    private static bool IsCacheFailure(Exception ex)
    {
        return ex is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException;
    }

    public static byte[] EncodeJpeg(BitmapSource source)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = JpegQuality };
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    public static BitmapSource DecodeJpeg(byte[] data)
    {
        using var ms = new MemoryStream(data);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
