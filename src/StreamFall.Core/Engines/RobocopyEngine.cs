using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace StreamFall.Core.Engines;

/// <summary>1단계 엔진. robocopy를 실행하고 출력을 읽어 진행 상태로 바꾼다.</summary>
public sealed partial class RobocopyEngine : ICopyEngine
{
    public static List<string> BuildArgs(CopyJob job, Leg leg, bool listOnly)
    {
        var a = new List<string> { leg.SrcDir, leg.DstDir };
        a.AddRange(leg.Files);
        // 파일을 지정한 구간에 /E를 주면 하위 폴더의 같은 이름 파일까지 복사되므로 폴더 구간에만 준다
        if (leg.Files.Length == 0) a.Add("/E");
        // /MT에서는 퍼센트 줄이 파일과 섞여 나와 쓸 수 없으므로 끈다
        if (job.Threads > 1) a.AddRange([$"/MT:{job.Threads}", "/NP"]);
        a.AddRange([$"/R:{job.Retries}", $"/W:{job.WaitSeconds}", "/BYTES", "/FP", "/NDL", "/NJH", "/NJS"]);
        if (listOnly) a.Add("/L");
        return a;
    }

    /// <summary>robocopy 종료 코드는 비트 조합이다. 8 미만이면 성공.</summary>
    public static CopyResult Interpret(int code)
    {
        if (code is < 0 or >= 32) return new(false, F($"robocopy가 비정상 종료했습니다(코드 {code})."));
        var parts = new List<string>();
        if ((code & 16) != 0) parts.Add(T("복사를 진행하지 못했습니다(경로나 권한을 확인하세요)"));
        if ((code & 8) != 0) parts.Add(T("일부 파일을 복사하지 못했습니다"));
        if ((code & 4) != 0) parts.Add(T("이름은 같은데 종류가 다른 항목이 있습니다(파일과 폴더)"));
        if ((code & 2) != 0) parts.Add(T("대상에만 있는 파일이 있습니다(그대로 둠)"));
        if ((code & 1) != 0) parts.Add(T("파일을 복사했습니다"));
        if (code == 0) parts.Add(T("복사할 것이 없습니다(이미 모두 같음)"));
        var summary = string.Join(", ", parts);
        return new(code < 8, F($"{summary} [robocopy 코드 {code}]"));
    }

    public enum LineKind { Other, File, Extra, Percent, Error }

    public readonly record struct Line(LineKind Kind, long Size = 0, string Path = "", double Percent = 0);

    /// <summary>
    /// 출력 한 줄 해석. 분류 이름("New File" 등)은 Windows 언어마다 달라서 쓰지 않고,
    /// 탭으로 나뉜 "분류, 크기, 경로" 구조만 본다.
    /// </summary>
    public static Line Parse(string line)
    {
        var pct = PercentRx().Match(line);
        if (pct.Success) return new(LineKind.Percent, Percent: double.Parse(pct.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));

        var err = ErrorRx().Match(line);
        if (err.Success)
        {
            var path = PathRx().Match(err.Groups[1].Value);
            return new(LineKind.Error, Path: path.Success ? path.Value.Trim() : err.Groups[1].Value.Trim());
        }

        var parts = line.Split('\t');
        if (parts.Length >= 3 && parts[^1].Length > 0 && long.TryParse(parts[^2].Trim(), out var size))
        {
            // 대상에만 있는 파일은 복사 대상이 아니며 분류가 *로 시작한다
            var extra = string.Concat(parts[..^2]).TrimStart().StartsWith('*');
            return new(extra ? LineKind.Extra : LineKind.File, size, parts[^1]);
        }
        return new(LineKind.Other);
    }

    [GeneratedRegex(@"^\s*(\d+(?:\.\d+)?)%\s*$")] private static partial Regex PercentRx();
    [GeneratedRegex(@"\(0x[0-9A-Fa-f]{8}\)\s*(.*)$")] private static partial Regex ErrorRx();
    [GeneratedRegex(@"([A-Za-z]:\\|\\\\).*$")] private static partial Regex PathRx();

    public async Task<CopyResult> RunAsync(CopyJob job, JobContext ctx)
    {
        var legs = Plan.Legs(job);
        var p = ctx.Progress;

        // 1차: /L(목록만)로 실제 복사될 파일 수와 용량을 구한다. 이어 보내기에서도 정확하다.
        foreach (var leg in legs)
            await RunProcessAsync(BuildArgs(job, leg, true), ctx, line =>
            {
                var l = Parse(line);
                if (l.Kind != LineKind.File) return;
                Interlocked.Increment(ref p.FilesTotal);
                Interlocked.Add(ref p.BytesTotal, l.Size);
            });
        ctx.Log(F($"확인 완료: 보낼 파일 {p.FilesTotal}개({Text.Size(p.BytesTotal)}). 이미 같은 파일은 건너뜁니다."));

        // 2차: 실제 복사
        var code = 0;
        var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var leg in legs)
        {
            await ctx.Pause.WaitAsync(ctx.Ct);
            var args = BuildArgs(job, leg, false);
            ctx.Log(F($"실행한 명령: robocopy {string.Join(' ', args)}"));
            long curSize = 0, curReported = 0;
            var hasCur = false;
            string? errorPath = null;

            void Finish()
            {
                if (!hasCur) return;
                Interlocked.Add(ref p.BytesDone, curSize - curReported);
                Interlocked.Increment(ref p.FilesDone);
                hasCur = false;
            }

            code |= await RunProcessAsync(args, ctx, line =>
            {
                var l = Parse(line);
                // 파일 줄은 다른 엔진과 같은 문구로 적고, 그 밖의 줄(오류, 재시도 안내)은 robocopy가 낸 그대로 둔다
                if (l.Kind == LineKind.File) ctx.Log(F($"복사함: {l.Path}"));
                else if (l.Kind is LineKind.Other or LineKind.Error && line.Trim().Length > 0) ctx.Log(line.Trim());
                if (errorPath != null && l.Kind == LineKind.Other && line.Trim().Length > 0)
                {
                    // 오류 줄 다음 줄이 사유. 재시도마다 같은 오류가 반복되므로 파일당 한 번만 기록한다.
                    // shortcut: 재시도 끝에 성공한 파일도 목록에 남는다. 최종 성공 여부는 종료 코드로 판단한다.
                    if (failed.Add(errorPath)) p.Fail(errorPath, line.Trim());
                    errorPath = null;
                    return;
                }
                switch (l.Kind)
                {
                    case LineKind.File:
                        Finish();
                        (hasCur, curSize, curReported) = (true, l.Size, 0);
                        p.Current = l.Path;
                        if (job.Threads > 1) Finish(); // 퍼센트 줄이 없으므로 바로 완료 처리
                        break;
                    case LineKind.Percent when hasCur:
                        var target = (long)(curSize * Math.Min(l.Percent, 100) / 100);
                        Interlocked.Add(ref p.BytesDone, target - curReported);
                        curReported = target;
                        break;
                    case LineKind.Error:
                        errorPath = l.Path;
                        break;
                }
            });
            Finish();
        }
        return Interpret(code);
    }

    static readonly Encoding OemEncoding = CodePagesEncodingProvider.Instance
        .GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage) ?? Encoding.UTF8;

    static async Task<int> RunProcessAsync(List<string> args, JobContext ctx, Action<string> onLine)
    {
        var psi = new ProcessStartInfo("robocopy.exe")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            // robocopy는 파이프로 내보낼 때 /UNICODE를 줘도 OEM 코드 페이지(한국어 Windows는 949)로 쓴다.
            // shortcut: 코드 페이지에 없는 글자(일본어, 이모지 등)는 화면과 로그에서만 깨져 보인다(복사 자체는 정상).
            // 문제가 되면 /UNILOG 파일을 읽는 방식으로 바꾼다.
            StandardOutputEncoding = OemEncoding,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException(T("robocopy를 실행할 수 없습니다."));

        void OnPause(bool paused)
        {
            try { _ = paused ? NtSuspendProcess(proc.Handle) : NtResumeProcess(proc.Handle); }
            catch (InvalidOperationException) { } // 이미 끝난 프로세스
        }
        ctx.Pause.Changed += OnPause;
        using var reg = ctx.Ct.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
        try
        {
            while (await proc.StandardOutput.ReadLineAsync() is { } line) onLine(line);
            await proc.WaitForExitAsync();
            ctx.Ct.ThrowIfCancellationRequested();
            return proc.ExitCode;
        }
        finally { ctx.Pause.Changed -= OnPause; }
    }

    [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr handle);
    [DllImport("ntdll.dll")] static extern int NtResumeProcess(IntPtr handle);
}
