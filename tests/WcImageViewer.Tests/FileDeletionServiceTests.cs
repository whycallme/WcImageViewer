using System.IO;
using WcImageViewer.Services;

namespace WcImageViewer.Tests;

public class FileDeletionServiceTests
{
    [Theory]
    [InlineData(@"\\server\share\photo.jpg", true)]
    [InlineData(@"\\100.113.197.31\hdd4t\photo\a.jpg", true)]
    [InlineData(@"\\?\UNC\server\share\a.jpg", true)]
    [InlineData(@"\\?\C:\temp\a.jpg", false)]
    public void IsNetworkPath_RecognizesUncPaths(string path, bool expected)
    {
        Assert.Equal(expected, FileDeletionService.IsNetworkPath(path));
    }

    [Fact]
    public void IsNetworkPath_LocalTempFolderIsNotNetwork()
    {
        Assert.False(FileDeletionService.IsNetworkPath(Path.Combine(Path.GetTempPath(), "a.jpg")));
    }

    [Fact]
    public void IsNetworkPath_InvalidPathIsNotNetwork()
    {
        Assert.False(FileDeletionService.IsNetworkPath("a\0b"));
    }

    [Fact]
    public void DeleteDirect_RemovesFile_AndIgnoresMissingFile()
    {
        var dir = TestTemp.CreateFolder();
        try
        {
            var file = Path.Combine(dir, "a.txt");
            File.WriteAllText(file, "A");

            FileDeletionService.DeleteDirect(file);
            Assert.False(File.Exists(file));

            // 이미 없는 파일은 예외 없이 지나간다(목표 상태가 이미 달성됨).
            FileDeletionService.DeleteDirect(file);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task DeleteDirect_RetriesWhileFileIsBrieflyLocked()
    {
        var dir = TestTemp.CreateFolder();
        try
        {
            var file = Path.Combine(dir, "locked.txt");
            File.WriteAllText(file, "A");

            // FileShare.None 으로 잡고 있다가 잠시 뒤 놓으면, 삭제는 "사용 중" 을 만나도 재시도로 성공해야 한다.
            var holder = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            var release = Task.Run(async () =>
            {
                await Task.Delay(300);
                holder.Dispose();
            });

            FileDeletionService.DeleteDirect(file);
            await release;

            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Delete_WithoutRecycleBin_RemovesAllFiles_AndReportsMissingAsFailure()
    {
        var dir = TestTemp.CreateFolder();
        try
        {
            var a = Path.Combine(dir, "a.txt");
            var b = Path.Combine(dir, "b.txt");
            var missing = Path.Combine(dir, "missing.txt");
            File.WriteAllText(a, "A");
            File.WriteAllText(b, "B");

            var result = FileOperationService.Delete(new[] { a, b, missing }, useRecycleBin: false);

            Assert.Equal(2, result.Succeeded);
            Assert.Single(result.Failures);
            Assert.False(File.Exists(a));
            Assert.False(File.Exists(b));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
