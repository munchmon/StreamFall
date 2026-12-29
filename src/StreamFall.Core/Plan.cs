namespace StreamFall.Core;

/// <summary>복사 한 구간. Files가 비어 있으면 SrcDir의 내용 전체.</summary>
public sealed record Leg(string SrcDir, string DstDir, string[] Files);

public sealed record FileItem(string Src, string Dst, long Size, DateTime MtimeUtc);

public sealed record ScanResult(List<FileItem> Files, List<string> EmptyDirs, int Skipped);

public static class Plan
{
    /// <summary>실행 전 검사. 문제가 있으면 사용자에게 보여 줄 메시지를, 없으면 null을 돌려준다.</summary>
    public static string? Validate(CopyJob job)
    {
        if (job.Sources.Count == 0) return T("원본을 넣으세요.");
        if (string.IsNullOrWhiteSpace(job.Destination)) return T("대상 폴더를 지정하세요.");
        var dst = Full(job.Destination);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in job.Sources)
        {
            if (string.IsNullOrWhiteSpace(s) || (!File.Exists(s) && !Directory.Exists(s))) return F($"원본이 없습니다: {s}");
            var p = Full(s);
            var name = Path.GetFileName(p);
            if (Directory.Exists(p) && (dst + "\\").StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))
                return F($"원본 폴더 안으로는 복사할 수 없습니다: {s}");
            if (Path.Combine(dst, name).Equals(p, StringComparison.OrdinalIgnoreCase))
                return F($"원본이 이미 대상 폴더 안에 있습니다: {s}");
            // 서로 다른 폴더에서 온 같은 이름은 대상에서 하나로 합쳐져 덮어쓰게 되므로 막는다
            if (!names.Add(name)) return F($"이름이 같은 항목이 둘 이상 있습니다: {name}. 대상에서 하나로 합쳐지므로 하나를 빼세요.");
        }
        return null;
    }

    static string Full(string p) => Path.GetFullPath(p).TrimEnd('\\');

    /// <summary>원본 목록을 복사 구간으로 바꾼다. 폴더는 대상\폴더이름 으로, 파일은 원래 있던 폴더별로 묶어 대상에 바로 넣는다.</summary>
    public static List<Leg> Legs(CopyJob job)
    {
        var legs = new List<Leg>();
        var files = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in job.Sources)
        {
            var p = Full(s);
            var name = Path.GetFileName(p);
            // 드라이브 루트는 이름이 없으므로 내용 전체를 대상에 바로 넣는다
            if (Directory.Exists(s)) legs.Add(new(s, name.Length == 0 ? job.Destination : Path.Combine(job.Destination, name), []));
            else
            {
                var dir = Path.GetDirectoryName(p)!;
                if (!files.TryGetValue(dir, out var list)) files[dir] = list = [];
                list.Add(name);
            }
        }
        legs.InsertRange(0, files.Select(kv => new Leg(kv.Key, job.Destination, [.. kv.Value])));
        return legs;
    }

    /// <summary>
    /// 자체 엔진과 가속 엔진용 파일 목록. 대상에 크기와 수정 시각이 같은 파일이 있으면 건너뛴다(이어 보내기).
    /// 대상 확인은 파일마다 하지 않고 폴더 목록을 한 번씩만 읽는다. SMB 왕복을 줄이기 위해서다.
    /// </summary>
    public static ScanResult Scan(CopyJob job, JobContext ctx)
    {
        var files = new List<FileItem>();
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nonEmpty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var listings = new Dictionary<string, Dictionary<string, (long Size, DateTime Mtime)>?>(StringComparer.OrdinalIgnoreCase);
        var skipped = 0;
        // shortcut: 숨김/시스템 파일도 포함하고 정션도 따라간다(robocopy 기본과 동일). 정션 순환이 문제가 되면 ReparsePoint 제외 추가.
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

        void Add(FileInfo f, string dst)
        {
            var dir = Path.GetDirectoryName(dst)!;
            if (!listings.TryGetValue(dir, out var listing)) listings[dir] = listing = List(dir);
            if (listing != null && listing.TryGetValue(Path.GetFileName(dst), out var d)
                && d.Size == f.Length && Math.Abs((d.Mtime - f.LastWriteTimeUtc).TotalSeconds) <= 2)
            {
                skipped++;
                return;
            }
            files.Add(new(f.FullName, dst, f.Length, f.LastWriteTimeUtc));
        }

        foreach (var leg in Legs(job))
        {
            ctx.Ct.ThrowIfCancellationRequested();
            if (leg.Files.Length > 0)
            {
                foreach (var name in leg.Files)
                {
                    var f = new FileInfo(Path.Combine(leg.SrcDir, name));
                    if (f.Exists) Add(f, Path.Combine(leg.DstDir, name));
                    else ctx.Progress.Fail(f.FullName, T("원본 파일이 없습니다."));
                }
                continue;
            }
            var root = new DirectoryInfo(leg.SrcDir);
            dirs.Add(leg.DstDir); // 고른 폴더가 비어 있어도 대상에 폴더는 만든다
            foreach (var e in root.EnumerateFileSystemInfos("*", opts))
            {
                ctx.Ct.ThrowIfCancellationRequested();
                var dst = Path.Combine(leg.DstDir, Path.GetRelativePath(root.FullName, e.FullName));
                nonEmpty.Add(Path.GetDirectoryName(dst)!);
                if (e is FileInfo f) Add(f, dst);
                else dirs.Add(dst);
            }
        }

        dirs.ExceptWith(nonEmpty);
        ctx.Progress.FilesTotal = files.Count;
        ctx.Progress.BytesTotal = files.Sum(f => f.Size);
        ctx.Log(F($"확인 완료: 보낼 파일 {files.Count}개({Text.Size(ctx.Progress.BytesTotal)}), 이미 있어서 건너뛸 파일 {skipped}개"));
        return new(files, [.. dirs], skipped);
    }

    static Dictionary<string, (long, DateTime)>? List(string dir)
    {
        try
        {
            var d = new DirectoryInfo(dir);
            return d.Exists
                ? d.EnumerateFiles().ToDictionary(f => f.Name, f => (f.Length, f.LastWriteTimeUtc), StringComparer.OrdinalIgnoreCase)
                : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
