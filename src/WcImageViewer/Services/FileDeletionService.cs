using System.IO;
using System.Runtime.InteropServices;

namespace WcImageViewer.Services;

public static class FileDeletionService
{
    private const uint FoDelete = 3;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    /// <summary>Deletes a file, optionally moving it to the Recycle Bin.</summary>
    public static void Delete(string path, bool useRecycleBin)
    {
        if (!useRecycleBin)
        {
            DeleteDirect(path);
            return;
        }

        Recycle(path);
    }

    /// <summary>
    /// 영구 삭제. 다른 곳이 방금 닫은 핸들이나 SMB 서버의 늦은 정리 때문에 생기는 일시적 "사용 중" 오류는 잠깐 쉬고 다시 시도한다.
    /// </summary>
    public static void DeleteDirect(string path)
    {
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException ex) when (attempt < attempts && IsSharingViolation(ex))
            {
                Thread.Sleep(150 * attempt);
            }
        }
    }

    private static bool IsSharingViolation(IOException ex)
    {
        // ERROR_SHARING_VIOLATION(32), ERROR_LOCK_VIOLATION(33)
        var code = ex.HResult & 0xFFFF;
        return code is 32 or 33;
    }

    /// <summary>UNC 경로이거나 네트워크 드라이브(매핑 포함)에 있는 경로인지. 판단이 안 되면 false(기존 셸 경로 사용).</summary>
    public static bool IsNetworkPath(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (full.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return !full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase);
            }

            var root = Path.GetPathRoot(full);
            return !string.IsNullOrEmpty(root) && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 여러 파일을 한 번의 셸 호출로 휴지통에 보낸다. 파일마다 호출하면 호출당 수십~수백 ms 가 들기 때문이다.
    /// 하나라도 실패하면 예외를 던지며, 이때 일부는 이미 삭제됐을 수 있으므로 호출자가 파일별로 다시 확인해야 한다.
    /// </summary>
    public static void RecycleMany(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        Recycle(string.Join('\0', paths.Select(Path.GetFullPath)));
    }

    private static void Recycle(string path)
    {
        // path 는 '\0' 로 구분된 하나 이상의 전체 경로. 마샬러가 끝에 널 하나를 더 붙이므로 이중 널 종료가 된다.
        var operation = new ShFileOpStruct
        {
            wFunc = FoDelete,
            pFrom = path.Contains('\0') ? path + '\0' : Path.GetFullPath(path) + '\0',
            fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi
        };

        var result = SHFileOperation(ref operation);
        if (result != 0 || operation.fAnyOperationsAborted)
        {
            throw new IOException("파일을 휴지통으로 이동하지 못했습니다.");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOpStruct lpFileOp);
}
