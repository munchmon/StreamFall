using System.Globalization;
using System.Text.Json;

namespace StreamFall.Core;

/// <summary>
/// 화면과 로그에 쓰는 말. 코드에는 한국어를 그대로 적고, 다른 언어는 lang.json에서 그 한국어를 찾아 바꾼다.
/// 표에 없으면 한국어가 나온다(빠진 문구는 LangTests가 잡는다).
/// </summary>
public static class Lang
{
    /// <summary>고를 수 있는 언어. 한국어 다음부터는 lang.json에 적는 순서와 같다.</summary>
    public static readonly (string Culture, string Name)[] All =
        [("ko-KR", "한국어"), ("en-US", "English"), ("ja-JP", "日本語"), ("zh-CN", "简体中文")];

    static readonly CultureInfo Windows = CultureInfo.CurrentUICulture;
    static readonly Lazy<Dictionary<string, string[]>> Table = new(() =>
    {
        using var s = typeof(Lang).Assembly.GetManifestResourceStream("lang.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(s)!;
    });

    /// <summary>지금 언어의 All에서의 순서. Use를 부르기 전에는 한국어다.</summary>
    public static int Index { get; private set; }

    /// <summary>쓸 언어를 정한다. 비어 있거나 모르는 값이면 Windows 언어를, 그것도 없는 언어면 영어를 쓴다.</summary>
    public static void Use(string? culture)
    {
        Index = Find(culture) is >= 0 and var i ? i : Find(Windows.Name) is >= 0 and var w ? w : 1;
        // 같은 한자라도 언어마다 글자 모양이 달라, 글꼴을 고를 때 이 값을 쓴다
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(All[Index].Culture);
    }

    static int Find(string? culture) => culture is { Length: >= 2 } c
        ? Array.FindIndex(All, l => l.Culture.StartsWith(c[..2], StringComparison.OrdinalIgnoreCase)) : -1;

    public static string T(string korean) =>
        Index > 0 && Table.Value.TryGetValue(korean, out var words) ? words[Index - 1] : korean;

    /// <summary>값이 들어가는 문구. $"{n}개 복사 실패"라면 표에서 "{0}개 복사 실패"를 찾는다.</summary>
    public static string F(FormattableString korean) =>
        string.Format(CultureInfo.CurrentCulture, T(korean.Format), korean.GetArguments());
}
