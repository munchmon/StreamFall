using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StreamFall.Core;

/// <summary>서명된 새 버전 안내. 설치 파일 이름은 버전에서 정해진다.</summary>
public sealed record UpdateInfo(string Version, string Sha256, long Size)
{
    public string FileName => $"StreamFall-Setup-{Version}.exe";
}

/// <summary>사용자에게 그대로 보여 줄 업데이트 실패 이유.</summary>
public sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// 새 버전을 확인하고 설치 파일을 받는다. 저장소 계정이 뚫려도 가짜 버전이 설치되지 않도록
/// latest.json의 서명(ECDSA P-256)과 설치 파일의 SHA-256이 모두 맞을 때만 돌려준다.
/// 서명은 tools/release.ps1이 배포하는 PC에만 있는 개인 키로 만든다.
/// </summary>
/// <param name="releases">GitHub 저장소의 releases 주소(끝에 / 없이)</param>
/// <param name="publicKey">서명을 확인할 공개 키(SubjectPublicKeyInfo, base64)</param>
public sealed class Updater(HttpClient http, string releases, string publicKey)
{
    /// <summary>latest.json의 겉껍질. Data는 UpdateInfo를 적은 JSON 글이고 Signature는 그 UTF-8 바이트의 서명이다.</summary>
    sealed record Envelope(string? Data, string? Signature);

    static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);

    /// <summary>current보다 새 버전이 있으면 그 정보, 없으면 null.</summary>
    public async Task<UpdateInfo?> CheckAsync(Version current, CancellationToken ct = default)
    {
        string json;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Stall);
            using var reply = await http.GetAsync($"{releases}/latest/download/latest.json", limit.Token);
            if (reply.StatusCode == HttpStatusCode.NotFound) throw new UpdateException(T("올라온 버전 정보를 찾지 못했습니다."));
            json = await reply.EnsureSuccessStatusCode().Content.ReadAsStringAsync(limit.Token);
        }
        catch (Exception e) when (IsNetwork(e, ct)) { throw new UpdateException(T("업데이트 서버에 연결하지 못했습니다."), e); }

        var info = Read(json);
        // 어셈블리 버전은 네 자리(0.6.0.0)라 앞의 세 자리만 비교한다
        return Version.Parse(info.Version) > new Version(current.Major, current.Minor, Math.Max(0, current.Build)) ? info : null;
    }

    UpdateInfo Read(string json)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(json, JsonSerializerOptions.Web);
            if (envelope is not { Data: { } data, Signature: { } signature }) throw new FormatException();
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            if (!key.VerifyData(Encoding.UTF8.GetBytes(data), Convert.FromBase64String(signature), HashAlgorithmName.SHA256))
                throw new UpdateException(T("업데이트 정보의 서명이 맞지 않아 중단했습니다."));
            var info = JsonSerializer.Deserialize<UpdateInfo>(data, JsonSerializerOptions.Web);
            if (info is not { Sha256.Length: 64, Size: > 0 } || !Version.TryParse(info.Version, out var v) || v.ToString(3) != info.Version) throw new FormatException();
            return info;
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException or CryptographicException)
        {
            throw new UpdateException(T("업데이트 정보를 읽지 못했습니다."), e);
        }
    }

    /// <summary>
    /// 설치 파일을 folder에 받아 검증한다. 돌려준 스트림을 열어 두는 동안에는 다른 프로그램이 파일을 바꿀 수 없으므로,
    /// 설치 파일을 실행한 뒤에 닫는다. 실패하면 받은 파일을 지운다.
    /// </summary>
    public async Task<FileStream> DownloadAsync(UpdateInfo info, string folder, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, info.FileName);
        try
        {
            await FetchAsync(info, path, progress, ct);
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                // 받으면서가 아니라 잠근 파일을 다시 읽어 확인한다. 그래야 확인한 내용과 실행할 내용이 같다
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
                if (!hash.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase)) throw new UpdateException(T("받은 설치 파일이 원본과 달라 중단했습니다."));
                return file;
            }
            catch { file.Dispose(); throw; }
        }
        catch (Exception e)
        {
            try { File.Delete(path); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            if (IsNetwork(e, ct)) throw new UpdateException(T("설치 파일을 받지 못했습니다. 인터넷 연결과 디스크 여유 공간을 확인하세요."), e);
            throw;
        }
    }

    async Task FetchAsync(UpdateInfo info, string path, IProgress<double>? progress, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Stall); // 전체 시간이 아니라 30초 동안 아무것도 오지 않을 때 끊는다
        using var reply = await http.GetAsync($"{releases}/download/v{info.Version}/{info.FileName}", HttpCompletionOption.ResponseHeadersRead, limit.Token);
        await using var from = await reply.EnsureSuccessStatusCode().Content.ReadAsStreamAsync(limit.Token);
        await using var to = File.Create(path);
        var buffer = new byte[128 * 1024];
        long done = 0;
        int n;
        while ((n = await from.ReadAsync(buffer, limit.Token)) > 0)
        {
            limit.CancelAfter(Stall);
            if ((done += n) > info.Size) throw new UpdateException(T("받은 설치 파일이 원본과 달라 중단했습니다."));
            await to.WriteAsync(buffer.AsMemory(0, n), limit.Token);
            progress?.Report((double)done / info.Size);
        }
    }

    /// <summary>연결 실패, 시간 초과, 쓰기 실패. 호출한 쪽이 취소한 것은 뺀다.</summary>
    static bool IsNetwork(Exception e, CancellationToken ct) =>
        e is HttpRequestException or IOException or UnauthorizedAccessException || e is OperationCanceledException && !ct.IsCancellationRequested;
}
