using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace StreamFall.Core.Engines;

/// <summary>
/// PC 안(내장·USB 디스크)에서의 파일 복사. 탐색기도 쓰는 Windows의 복사 기능(CopyFileEx)에 맡긴다.
/// 파일을 한 번씩만 열고 읽기와 쓰기를 커널이 겹쳐 처리해서 직접 읽고 쓰는 것보다 빠르며, 파일 속성과 수정 시각도 함께 옮겨진다.
/// 네트워크는 지연 때문에 사정이 달라 NativeEngine이 직접 보낸다.
/// </summary>
static class LocalCopy
{
    /// <summary>이보다 작은 파일은 금방 끝나므로 진행률을 따로 받지 않는다.</summary>
    const long ReportMin = 1 << 20;

    public static bool IsLocal(string path)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 0 } root && !root.StartsWith(@"\\") && new DriveInfo(root).DriveType != DriveType.Network; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>
    /// 큰 파일은 같은 드라이브 안에서만 맡긴다. 그때는 이 방식이 조각내어 보내는 것보다 빠른 것을 재어 확인했다.
    /// 다른 드라이브로 가는 큰 파일은 읽기와 쓰기가 서로 다른 장치라 사정이 다르므로 조각내어 동시에 보낸다.
    /// </summary>
    public static bool Suits(FileItem f) => f.Size < NativeEngine.PieceMin || SameDrive(f.Src, f.Dst);

    internal static bool SameDrive(string a, string b) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    public static void Copy(FileItem f, StrongBox<long> written, JobContext ctx)
    {
        ProgressRoutine? report = f.Size < ReportMin ? null : (_, done, _, _, _, _, _, _, _) =>
        {
            Interlocked.Add(ref ctx.Progress.BytesDone, done - written.Value);
            written.Value = done;
            try { ctx.Pause.WaitAsync(ctx.Ct).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { return Cancel; } // 쓰다 만 대상 파일은 Windows가 지운다
            return ctx.Ct.IsCancellationRequested ? Cancel : 0;
        };
        var ok = CopyFileEx(Long(f.Src), Long(f.Dst), report, 0, 0, AllowDecrypted);
        var error = Marshal.GetLastPInvokeError();
        // 전에 복사한 읽기 전용이나 숨김 파일은 그대로는 덮어쓸 수 없다. 속성은 원본의 것으로 다시 옮겨진다
        const FileAttributes blocking = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System;
        if (!ok && error == 5 && File.Exists(f.Dst) && (File.GetAttributes(f.Dst) & blocking) != 0)
        {
            File.SetAttributes(f.Dst, FileAttributes.Normal);
            ok = CopyFileEx(Long(f.Src), Long(f.Dst), report, 0, 0, AllowDecrypted);
            error = Marshal.GetLastPInvokeError();
        }
        GC.KeepAlive(report);
        if (ok) return;
        ctx.Ct.ThrowIfCancellationRequested();
        throw new IOException(new Win32Exception(error).Message, unchecked((int)0x80070000) | error);
    }

    // 260자가 넘는 경로도 되게 한다
    static string Long(string path) => path.StartsWith(@"\\") ? path : @"\\?\" + Path.GetFullPath(path);

    const uint Cancel = 1, AllowDecrypted = 8; // 암호화를 지원하지 않는 디스크(USB 등)로도 복사되게 한다

    delegate uint ProgressRoutine(long total, long done, long streamSize, long streamDone, uint stream, uint reason, nint src, nint dst, nint data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CopyFileEx(string src, string dst, ProgressRoutine? progress, nint data, nint cancel, uint flags);
}
