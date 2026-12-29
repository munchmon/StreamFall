using System.Text;
using System.Text.Json;

namespace StreamFall.Core;

/// <summary>
/// 익명 의견 보내기. 글만 보내고 버전, 기기, 설정은 붙이지 않는다.
/// 받는 서버는 CoMem과 함께 쓰며(02__CoMem/server/feedback) 글과 받은 시각만 저장한다. 어느 앱의 의견인지 알 수 있게 앞에 [StreamFall]을 붙인다.
/// </summary>
public static class Feedback
{
    public const string Url = "https://bundle.munchmon.cloud/copymem/feedback";
    const string Prefix = "[StreamFall] ";
    /// <summary>입력 칸에 쓸 수 있는 글자 수.</summary>
    public const int MaxLength = 100;

    /// <summary>보냈으면 null, 못 보냈으면 사용자에게 보여 줄 이유.</summary>
    public static async Task<string?> SendAsync(HttpClient http, string text)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            // 서버가 Content-Length를 요구해서, 길이 없이 나눠 보내는 PostAsJsonAsync는 쓸 수 없다
            using var body = new StringContent(JsonSerializer.Serialize(new { text = Prefix + text.Trim() }), Encoding.UTF8, "application/json");
            using var reply = await http.PostAsync(Url, body, limit.Token);
            return reply.IsSuccessStatusCode ? null
                : (int)reply.StatusCode == 429 ? "잠시 뒤에 다시 보내 주세요" : "보내지 못했습니다. 잠시 뒤에 다시 시도하세요";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return "보내지 못했습니다. 인터넷 연결을 확인하세요"; }
    }
}
