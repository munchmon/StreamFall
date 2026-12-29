using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using StreamFall.Core;

namespace StreamFall.Tests;

/// <summary>번역 표에 빠지거나 남는 문구가 없는지 소스와 맞춰 본다.</summary>
public partial class LangTests
{
    [GeneratedRegex("[가-힣]")] private static partial Regex Hangul();
    [GeneratedRegex(@"\b(T|F)\((\$?)""((?:[^""\\]|\\.)*)""")] private static partial Regex Call();
    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""")] private static partial Regex Literal();
    [GeneratedRegex(@"\{local:Tr '((?:[^'\\]|\\.)*)'\}")] private static partial Regex Tr();
    [GeneratedRegex(@"\{(\d+)(:[^}]*)?\}")] private static partial Regex Hole();

    static string Src([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src"));
    static IEnumerable<string> Files(string pattern) => new[] { "StreamFall.App", "StreamFall.Core" }
        .SelectMany(p => Directory.GetFiles(Path.Combine(Src(), p), pattern, SearchOption.AllDirectories))
        .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && Path.GetFileName(f) is not ("Lang.cs" or "NasPrompt.cs" or "TrExtension.cs"));

    static Dictionary<string, string[]> Table()
    {
        using var s = typeof(Lang).Assembly.GetManifestResourceStream("lang.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(s)!;
    }

    /// <summary>$"…{expr:fmt}…" 안쪽을 컴파일러가 만드는 "…{0:fmt}…" 꼴로 바꾼다.</summary>
    static string Format(string text)
    {
        var n = 0;
        return Regex.Replace(text, @"\{([^{}]*)\}", m =>
        {
            int depth = 0, colon = -1;
            for (var i = 0; i < m.Groups[1].Length; i++)
            {
                var c = m.Groups[1].Value[i];
                if (c is '(' or '[') depth++; else if (c is ')' or ']') depth--; else if (c == ':' && depth == 0) colon = i;
            }
            return "{" + n++ + (colon < 0 ? "" : m.Groups[1].Value[colon..]) + "}";
        });
    }

    static HashSet<string> Used()
    {
        var keys = new HashSet<string>();
        foreach (var f in Files("*.cs"))
            foreach (Match m in Call().Matches(File.ReadAllText(f)))
            {
                var text = Regex.Unescape(m.Groups[3].Value);
                keys.Add(m.Groups[1].Value == "F" ? Format(text) : text);
            }
        foreach (var f in Files("*.xaml"))
        {
            var xml = XDocument.Load(f);
            foreach (var a in xml.Descendants().SelectMany(e => e.Attributes()))
                if (Tr().Match(a.Value) is { Success: true } m) keys.Add(Regex.Unescape(m.Groups[1].Value));
            foreach (var e in xml.Descendants().Where(e => e.Name.LocalName == "String")) keys.Add(e.Value);
        }
        return keys;
    }

    [Fact]
    public void 쓰는_문구는_모두_번역돼_있고_안_쓰는_번역은_없다()
    {
        var (used, table) = (Used(), Table().Keys.ToHashSet());
        Assert.True(used.Count > 100);
        Assert.Empty(used.Where(k => Hangul().IsMatch(k)).Except(table));
        Assert.Empty(table.Except(used));
    }

    [Fact]
    public void 번역은_언어_수만큼_있고_빈칸과_들어갈_값이_원문과_같다()
    {
        static string Holes(string s) => string.Join(' ', Hole().Matches(s).Select(m => m.Value).Order());
        foreach (var (ko, words) in Table())
        {
            Assert.Equal(Lang.All.Length - 1, words.Length);
            foreach (var w in words)
            {
                Assert.False(string.IsNullOrWhiteSpace(w), ko);
                Assert.Equal(Holes(ko), Holes(w));
                Assert.False(Hangul().IsMatch(w), w);
                if (Reasons.Contains(ko)) Assert.Contains('(', w); // 실패 화면은 '(' 앞까지만 보여 준다. 전각 괄호면 잘리지 않는다
            }
        }
    }
    // 파일별 실패 이유로 쓰여 '(' 앞에서 잘리는 문구
    static readonly HashSet<string> Reasons =
        ["접근 권한이 없습니다(읽기 전용이거나 권한이 부족함)", "네트워크 경로를 찾을 수 없습니다(NAS 연결을 확인하세요)", "응답이 없습니다(시간 초과)"];

    [Fact]
    public void 번역을_거치지_않는_한국어가_화면_코드에_없다()
    {
        var left = new List<string>();
        foreach (var f in Files("*.cs"))
            foreach (var line in File.ReadLines(f))
            {
                var code = Regex.Replace(Call().Replace(line, ""), @"(?<!:)//.*$", "");
                if (Literal().Matches(code).Any(m => Hangul().IsMatch(m.Value))) left.Add($"{Path.GetFileName(f)}: {line.Trim()}");
            }
        foreach (var f in Files("*.xaml"))
            foreach (var a in XDocument.Load(f).Descendants().SelectMany(e => e.Attributes()))
                if (Hangul().IsMatch(Tr().Replace(a.Value, ""))) left.Add($"{Path.GetFileName(f)}: {a}");
        Assert.Empty(left);
    }
}

/// <summary>언어는 프로그램 전체에 하나라서, 한국어 문구를 보는 다른 테스트와 겹치지 않게 따로 돌린다.</summary>
[CollectionDefinition("Lang", DisableParallelization = true)]
public class LangCollection;

[Collection("Lang")]
public sealed class LangSwitchTests : IDisposable
{
    public void Dispose() => Lang.Use("ko-KR");

    [Theory]
    [InlineData("en-US", "About 3 min left", "Access denied (read-only, or not enough permission)", "PUT_YOUR_TOKEN_HERE")]
    [InlineData("ja-JP", "残り約 3 分", "アクセス権がありません(読み取り専用か権限不足)", "ここにトークンを書く")]
    [InlineData("zh-CN", "约剩 3 分钟", "没有访问权限(只读或权限不足)", "在此填写令牌")]
    [InlineData("ko-KR", "약 3분 남음", "접근 권한이 없습니다(읽기 전용이거나 권한이 부족함)", "여기에_토큰을_적으세요")]
    public void 고른_언어로_나온다(string culture, string eta, string denied, string token)
    {
        Lang.Use(culture);
        Assert.Equal(eta, Text.Eta(170));
        Assert.Equal(denied, Text.Reason(new UnauthorizedAccessException("x")));
        var prompt = NasPrompt.Build(@"C:\x\nas-agent", "STREAMFALL_TOKEN: \"secret-value\"");
        Assert.Contains(token, prompt);
        Assert.DoesNotContain("secret-value", prompt);
    }

    [Fact]
    public void 모르는_언어면_Windows_언어를_따른다()
    {
        Lang.Use("");
        var windows = Lang.Index;
        Lang.Use("xx-YY");
        Assert.Equal(windows, Lang.Index);
        Lang.Use("en-GB");
        Assert.Equal(1, Lang.Index);
    }
}
