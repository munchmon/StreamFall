using System.Net;
using System.Text.Json;
using StreamFall.Core;

namespace StreamFall.Tests;

public sealed class FeedbackTests
{
    sealed class Server(HttpStatusCode code) : HttpMessageHandler
    {
        public string Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.NotNull(request.Content!.Headers.ContentLength); // 받는 서버는 Content-Length가 없으면 거절한다
            Body = await request.Content.ReadAsStringAsync(ct);
            return new(code);
        }
    }

    [Fact]
    public async Task 글만_보낸다()
    {
        var server = new Server(HttpStatusCode.NoContent);
        Assert.Null(await Feedback.SendAsync(new(server), " 좋아요\n"));
        var fields = JsonDocument.Parse(server.Body).RootElement.EnumerateObject().ToList();
        Assert.Equal("text", Assert.Single(fields).Name);
        Assert.Equal("[StreamFall] 좋아요", fields[0].Value.GetString());
    }

    [Fact]
    public async Task 실패하면_이유를_돌려준다() => Assert.NotNull(await Feedback.SendAsync(new(new Server(HttpStatusCode.TooManyRequests)), "x"));
}
