using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;

namespace StreamFall.Agent;

/// <summary>NAS 수신 서버. tar 스트림을 받는 즉시 풀어서 root 아래에 저장한다.</summary>
public static class AgentApp
{
    public static WebApplication Build(string root, string token, string url)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("토큰(STREAMFALL_TOKEN)이 비어 있습니다.");
        root = Path.GetFullPath(root);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Limits.MaxRequestBodySize = null;      // 묶음 크기 제한 없음
            k.Limits.MinRequestBodyDataRate = null;  // PC에서 일시정지해도 연결을 끊지 않는다
        });
        var app = builder.Build();

        var expected = Encoding.UTF8.GetBytes("Bearer " + token);
        app.Use(async (http, next) =>
        {
            var given = Encoding.UTF8.GetBytes(http.Request.Headers.Authorization.ToString());
            if (!CryptographicOperations.FixedTimeEquals(given, expected))
            {
                http.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            await next(http);
        });

        app.MapGet("/health", () => Results.Text("ok"));

        app.MapPost("/upload", async (HttpRequest req, CancellationToken ct) =>
        {
            var count = 0;
            await using var tar = new TarReader(req.Body);
            while (await tar.GetNextEntryAsync(copyData: false, ct) is { } entry)
            {
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
                if (Resolve(root, entry.Name) is not { } path) return Results.BadRequest($"허용되지 않는 경로: {entry.Name}");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using (var file = File.Create(path))
                    if (entry.DataStream is { } data) await data.CopyToAsync(file, ct);
                File.SetLastWriteTimeUtc(path, entry.ModificationTime.UtcDateTime);
                count++;
            }
            return Results.Text(count.ToString());
        });
        return app;
    }

    /// <summary>tar 안의 경로를 실제 경로로 바꾼다. root 밖으로 나가는 경로(.. 또는 절대 경로)는 null.</summary>
    public static string? Resolve(string root, string name)
    {
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, name));
        return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
    }
}
