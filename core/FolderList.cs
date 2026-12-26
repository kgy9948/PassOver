namespace ShareNow;

/// <summary>폴더째 보낼 때 안에 든 것 (PC 앱 · 명령줄이 같이 씀). 열지 못한 것은 조용히 빼지 않고 Skipped 에 적음</summary>
public sealed class FolderList
{
    /// <summary>한 번에 보낼 수 있는 파일 수 · 1.11.2 까지의 받는 쪽이 받는 수</summary>
    public const int Max = 50_000, OldMax = 5000;
    public readonly List<string> Files = new(), Names = new();
    /// <summary>빈 폴더 ("폴더/빈 폴더")</summary>
    public readonly List<string> Empty = new();
    public readonly List<string> Skipped = new();
    /// <summary>따라가지 않은 바로가기</summary>
    public readonly List<string> Links = new();

    /// <summary>root 안의 모든 파일을 더함. 이름은 "폴더/하위/파일". 바로가기 폴더(정션 · 심볼릭 링크)는 따라가지 않음 (끝없이 돌거나 폴더 밖을 보내게 됨)</summary>
    public FolderList Add(string root, CancellationToken ct = default)
    {
        root = Path.GetFullPath(root); string top = Path.GetFileName(Path.TrimEndingDirectorySeparator(root)); if (string.IsNullOrEmpty(top)) top = "folder";   // 드라이브 뿌리 (D:\\)
        Walk(new DirectoryInfo(root), Seg(top), ct); return this;
    }
    static string Seg(string n) => OperatingSystem.IsWindows() ? n : n.Replace('\\', '_');   // Linux 에서는 이름에 \ 가 들 수 있음: 폴더 구분으로 읽히지 않게
    void Walk(DirectoryInfo d, string pre, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<FileSystemInfo> kids;
        try { kids = d.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Skipped.Add(pre + "/"); return; }
        if (kids.Count == 0) { Empty.Add(pre); return; }
        foreach (var k in kids.OrderBy(k => k.Name, StringComparer.OrdinalIgnoreCase))
        {
            string name = pre + "/" + Seg(k.Name), link = null, path = k.FullName; try { if ((k.Attributes & FileAttributes.ReparsePoint) != 0) link = k.LinkTarget; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (k is DirectoryInfo sub) { if (link != null) Links.Add(name + "/"); else Walk(sub, name, ct); continue; }
            if (link != null) { FileSystemInfo t = null; try { t = k.ResolveLinkTarget(true); } catch (IOException) { } if (t is not FileInfo { Exists: true }) { Links.Add(name); continue; } path = t.FullName; }   // 파일 바로가기: 가리키는 파일의 내용
            if (!OperatingSystem.IsWindows() && !File.Exists(path)) { Skipped.Add(name); continue; }   // 이름이 UTF-8 이 아니라 열 수 없음
            if (!OperatingSystem.IsWindows() && Pipe(path)) { Links.Add(name); continue; }
            if (Files.Count >= Max) throw new InvalidOperationException(Net.T($"한 번에 {Max}개까지 보낼 수 있습니다. 나누거나 압축해서 보내세요.", $"Up to {Max} files can go at once. Split them or send an archive."));
            Files.Add(path); Names.Add(name);
        }
    }
    [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)] static extern int open([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, int flags);
    [System.Runtime.InteropServices.DllImport("libc")] static extern long lseek(int fd, long at, int whence);
    [System.Runtime.InteropServices.DllImport("libc")] static extern int close(int fd);
    /// <summary>Linux · macOS: 파일이 아니라 통로(FIFO · 소켓). 열면 끝없이 기다리게 됨</summary>
    static bool Pipe(string path)
    {
        try { if (new FileInfo(path).Length > 0) return false; int fd = open(path, OperatingSystem.IsMacOS() ? 0x4 : 0x800 /* O_NONBLOCK */); if (fd < 0) return System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == 6 /* ENXIO: 소켓 */; bool p = lseek(fd, 0, 2) < 0; close(fd); return p; }
        catch { return false; }
    }
    /// <summary>"a, b, c 외 3개"</summary>
    public static string Some(IReadOnlyList<string> l) => string.Join(", ", l.Take(3)) + (l.Count > 3 ? Net.T($" 외 {l.Count - 3}개", $" and {l.Count - 3} more") : "");
}
