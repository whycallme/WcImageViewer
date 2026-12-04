using System.IO;
using System.Windows.Media.Imaging;

namespace WcImageViewer.Services;

public sealed record ThumbnailFile(string Path, long Size, long MtimeTicks);

public readonly record struct ThumbnailState(long Size, long MtimeTicks, int Width, int Height, bool HasThumbnail);

/// <summary>
/// Builds thumbnails for one folder in the background. Each result is written to the disk cache
/// as soon as it is ready. The builder is process-wide: it keeps running when the list window is
/// closed (for example when a file is opened in the viewer), and it only stops when another folder
/// is selected or the app exits.
/// </summary>
public sealed class ThumbnailBuilder
{
    private const int Parallelism = 3;

    public static ThumbnailBuilder Shared { get; } = new();

    private readonly ThumbnailDiskCache _disk = ThumbnailDiskCache.Shared;
    private readonly object _gate = new();
    private readonly Dictionary<string, ThumbnailState> _states = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private Task? _job;
    private string? _folder;
    private IReadOnlyList<ThumbnailFile> _files = Array.Empty<ThumbnailFile>();

    /// <summary>Raised on a worker thread whenever an item finishes or the folder changes.</summary>
    public event Action? Changed;

    public void SetFolder(string folder, IReadOnlyList<ThumbnailFile> files)
    {
        IReadOnlyList<string> removed = Array.Empty<string>();
        bool sameFolder;

        lock (_gate)
        {
            sameFolder = _folder is not null && string.Equals(_folder, folder, StringComparison.OrdinalIgnoreCase);
            if (_job is { IsCompleted: false } && sameFolder && _files.SequenceEqual(files))
            {
                return; // this folder is already being processed with the same files
            }

            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            if (sameFolder)
            {
                // 같은 폴더에서 목록만 바뀐 경우(삭제·이름 변경 등): 크기·수정시각이 그대로인 파일의 결과는 유지한다.
                // 전부 비우면 새 작업이 끝나기 전까지 모든 썸네일이 빈 칸이 되고, 이미 만든 것도 디스크에서 다시 읽어야 한다.
                var next = new Dictionary<string, ThumbnailState>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (_states.TryGetValue(file.Path, out var state) &&
                        state.Size == file.Size && state.MtimeTicks == file.MtimeTicks)
                    {
                        next[file.Path] = state;
                    }
                }

                _states.Clear();
                foreach (var pair in next)
                {
                    _states[pair.Key] = pair.Value;
                }

                if (files.Count > 0)
                {
                    var present = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                    removed = _files.Select(f => f.Path).Where(p => !present.Contains(p)).ToList();
                }
            }
            else
            {
                _states.Clear();
            }

            _folder = folder;
            _files = files;
            var token = _cts.Token;
            _job = Task.Run(() => PrepareAndRunAsync(folder, files, sameFolder, removed, token));
        }

        Changed?.Invoke();
    }

    // The disk lookup happens here, not on the UI thread that calls SetFolder.
    private async Task PrepareAndRunAsync(
        string folder,
        IReadOnlyList<ThumbnailFile> files,
        bool sameFolder,
        IReadOnlyList<string> removed,
        CancellationToken token)
    {
        // 같은 폴더의 재호출은 이전 목록에서 처리 중이던 것만 남아 있으므로 디스크 조회가 필요 없다.
        Dictionary<string, StoredInfo>? known = null;
        if (!sameFolder)
        {
            known = _disk.LoadFolderInfos(folder);
            if (files.Count > 0)
            {
                // An empty listing may just mean the folder is unreachable, so only prune when files exist.
                var present = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                var gone = known.Keys.Where(path => !present.Contains(path)).ToList();
                if (gone.Count > 0)
                {
                    _disk.Delete(gone);
                }
            }
        }

        var pending = new List<ThumbnailFile>();
        lock (_gate)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            foreach (var file in files)
            {
                if (_states.TryGetValue(file.Path, out var kept) &&
                    kept.Size == file.Size && kept.MtimeTicks == file.MtimeTicks)
                {
                    continue;
                }

                if (known is not null && known.TryGetValue(file.Path, out var info) &&
                    info.Size == file.Size && info.MtimeTicks == file.MtimeTicks)
                {
                    _states[file.Path] = new ThumbnailState(file.Size, file.MtimeTicks, info.Width, info.Height, info.HasThumbnail);
                }
                else
                {
                    pending.Add(file);
                }
            }
        }

        Changed?.Invoke();
        await RunAsync(pending, token).ConfigureAwait(false);

        if (removed.Count > 0)
        {
            _disk.Delete(removed);
        }
    }

    /// <summary>
    /// 진행 중인 생성을 멈춘다(이미 만든 결과는 그대로 둔다). 다른 폴더로 이동할 때 새 폴더의 목록을 읽기 전에 부른다.
    /// 네트워크 공유에서는 썸네일 읽기가 대역폭을 차지해 목록 열거가 수십 초 걸리기 때문이다.
    /// </summary>
    public void CancelCurrent()
    {
        lock (_gate)
        {
            _cts?.Cancel();
        }
    }

    /// <summary>
    /// 생성을 멈추고, 이미 파일을 읽던 작업자가 끝날 때까지 기다린다(최대 timeout).
    /// 삭제·이동 직전에 부른다. 취소는 신호일 뿐이라 읽는 중이던 파일은 끝까지 열려 있어, 바로 지우면 사용 중 오류가 난다.
    /// </summary>
    public async Task CancelAndWaitAsync(TimeSpan timeout)
    {
        Task? job;
        lock (_gate)
        {
            _cts?.Cancel();
            job = _job;
        }

        if (job is { IsCompleted: false })
        {
            await Task.WhenAny(job, Task.Delay(timeout)).ConfigureAwait(false);
        }
    }

    public bool TryGetState(string path, out ThumbnailState state)
    {
        lock (_gate)
        {
            return _states.TryGetValue(path, out state);
        }
    }

    /// <summary>Loads a finished thumbnail from disk. Returns null while the item is still pending.</summary>
    public async Task<BitmapSource?> GetThumbnailAsync(string path, CancellationToken ct)
    {
        ThumbnailState state;
        lock (_gate)
        {
            if (!_states.TryGetValue(path, out state) || !state.HasThumbnail)
            {
                return null;
            }
        }

        return await Task.Run<BitmapSource?>(() =>
        {
            var stored = _disk.Get(path, state.Size, state.MtimeTicks);
            return stored is null ? null : ThumbnailDiskCache.DecodeJpeg(stored.Data);
        }, ct).ConfigureAwait(false);
    }

    // 파일마다 Task 를 만들지 않고 고정된 수의 작업자가 공용 인덱스로 가져간다.
    // 파일이 수천 개여도 대기 작업이 쌓이지 않고, 취소하면 작업자가 다음 파일을 집기 전에 바로 멈춘다.
    private async Task RunAsync(List<ThumbnailFile> pending, CancellationToken token)
    {
        if (pending.Count == 0)
        {
            return;
        }

        var next = -1;
        var workers = new Task[Math.Min(Parallelism, pending.Count)];
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = Task.Run(() =>
            {
                while (!token.IsCancellationRequested)
                {
                    var index = Interlocked.Increment(ref next);
                    if (index >= pending.Count)
                    {
                        return;
                    }

                    ProcessOne(pending[index], token);
                }
            });
        }

        await Task.WhenAll(workers).ConfigureAwait(false);

        // 취소된 작업은 곧 새 작업이 이어받으므로 정리는 끝까지 간 작업만 한다.
        if (!token.IsCancellationRequested)
        {
            _disk.Trim();
        }
    }

    private void ProcessOne(ThumbnailFile file, CancellationToken token)
    {
        var width = 0;
        var height = 0;
        byte[] jpeg = Array.Empty<byte>();
        var persist = true;

        try
        {
            // FileShare.Delete 를 허용해, 읽는 도중에도 사용자가 그 파일을 지우거나 옮길 수 있게 한다.
            byte[] bytes;
            using (var fs = new FileStream(file.Path, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan))
            {
                bytes = new byte[checked((int)fs.Length)];
                fs.ReadExactly(bytes);
            }

            token.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(bytes, writable: false);
            var (thumb, w, h) = ImageLoader.LoadThumbnailWithSize(stream, ThumbnailDiskCache.CacheSide, token);
            width = w;
            height = h;
            jpeg = ThumbnailDiskCache.EncodeJpeg(thumb);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Read failure (share offline, locked file): shown without a thumbnail now, retried next time.
            persist = false;
        }
        catch (Exception)
        {
            // Undecodable file: stored as a row without data, so it is not decoded again until it changes.
        }

        if (persist)
        {
            _disk.Put(file.Path, file.Size, file.MtimeTicks, width, height, jpeg);
        }

        lock (_gate)
        {
            if (!token.IsCancellationRequested)
            {
                _states[file.Path] = new ThumbnailState(file.Size, file.MtimeTicks, width, height, jpeg.Length > 0);
            }
        }

        Changed?.Invoke();
    }
}
