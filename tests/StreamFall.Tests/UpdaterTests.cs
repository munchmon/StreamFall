using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StreamFall.Core;

namespace StreamFall.Tests;

public sealed class UpdaterTests : IDisposable
{
    const string Base = "https://example.test/releases";
    readonly string _tmp = Directory.CreateTempSubdirectory("streamfall-update-").FullName;
    readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    readonly byte[] _setup = RandomNumberGenerator.GetBytes(300_000);
    readonly Dictionary<string, byte[]> _files = [];

    public void Dispose() { _key.Dispose(); Directory.Delete(_tmp, true); }

    sealed class Server(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(
            files.TryGetValue(request.RequestUri!.ToString(), out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    Updater Make() => new(new HttpClient(new Server(_files)), Base, Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo()));

    void Publish(string version, ECDsa? signer = null, Func<string, string>? tamper = null)
    {
        var data = JsonSerializer.Serialize(new { version, sha256 = Convert.ToHexString(SHA256.HashData(_setup)), size = _setup.Length });
        var signature = Convert.ToBase64String((signer ?? _key).SignData(Encoding.UTF8.GetBytes(data), HashAlgorithmName.SHA256));
        _files[$"{Base}/latest/download/latest.json"] = JsonSerializer.SerializeToUtf8Bytes(new { data = tamper?.Invoke(data) ?? data, signature });
        _files[$"{Base}/download/v{version}/StreamFall-Setup-{version}.exe"] = _setup;
    }

    [Theory]
    [InlineData("0.5.1", true)]
    [InlineData("0.10.0", true)] // 글자 순서가 아니라 숫자로 비교한다
    [InlineData("0.5.0", false)]
    [InlineData("0.4.9", false)] // 예전 버전으로 되돌리지 않는다
    public async Task 새_버전만_알린다(string published, bool expected)
    {
        Publish(published);
        Assert.Equal(expected ? published : null, (await Make().CheckAsync(new Version(0, 5, 0, 0)))?.Version);
    }

    [Fact]
    public async Task 서명이_다르거나_내용이_바뀌면_거부한다()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Publish("9.0.0", other);
        Assert.Contains("서명", (await Assert.ThrowsAsync<UpdateException>(() => Make().CheckAsync(new(0, 5, 0)))).Message);
        Publish("0.6.0", tamper: d => d.Replace("0.6.0", "9.0.0"));
        Assert.Contains("서명", (await Assert.ThrowsAsync<UpdateException>(() => Make().CheckAsync(new(0, 5, 0)))).Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"data":"{}","signature":"@@"}""")]
    public async Task 깨진_정보는_UpdateException이_된다(string body)
    {
        _files[$"{Base}/latest/download/latest.json"] = Encoding.UTF8.GetBytes(body);
        await Assert.ThrowsAsync<UpdateException>(() => Make().CheckAsync(new(0, 5, 0)));
    }

    [Fact]
    public async Task 버전_자리에_경로를_넣으면_거부한다()
    {
        Publish(@"..\..\x");
        await Assert.ThrowsAsync<UpdateException>(() => Make().CheckAsync(new(0, 5, 0)));
    }

    [Fact]
    public async Task 올라온_것이_없으면_UpdateException이_된다() =>
        await Assert.ThrowsAsync<UpdateException>(() => Make().CheckAsync(new(0, 5, 0)));

    [Fact]
    public async Task 받은_파일은_검증되고_여는_동안_바꿀_수_없다()
    {
        Publish("0.6.0");
        var updater = Make();
        var info = await updater.CheckAsync(new(0, 5, 0));
        using var file = await updater.DownloadAsync(info!, _tmp);
        Assert.Equal(_setup, File.ReadAllBytes(file.Name));
        Assert.Throws<IOException>(() => File.WriteAllText(file.Name, "x"));
    }

    [Theory]
    [InlineData(false)] // 같은 크기, 다른 내용
    [InlineData(true)] // 더 큰 파일
    public async Task 설치_파일이_다르면_지우고_거부한다(bool longer)
    {
        Publish("0.6.0");
        var updater = Make();
        var info = await updater.CheckAsync(new(0, 5, 0));
        var fake = new byte[_setup.Length + (longer ? 1 : 0)];
        _files[$"{Base}/download/v0.6.0/StreamFall-Setup-0.6.0.exe"] = fake;
        await Assert.ThrowsAsync<UpdateException>(() => updater.DownloadAsync(info!, _tmp));
        Assert.Empty(Directory.GetFiles(_tmp));
    }
}
