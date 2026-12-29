using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace StreamFall.App;

/// <summary>일본어와 중국어를 그 언어의 글꼴로 그린다. 그냥 두면 Windows 언어의 글꼴(한국어 Windows는 맑은 고딕)로 나와 모양이 어색하다.</summary>
static class Fonts
{
    /// <summary>고른 언어에 맞는 글꼴. 한국어와 영어는 Windows 기본 글꼴을 쓰므로 null.</summary>
    static FontFamily? Special => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
    {
        "ja" => new("Segoe UI, Yu Gothic UI, Meiryo UI"),
        "zh" => new("Segoe UI, Microsoft YaHei UI"),
        _ => null,
    };

    /// <summary>창 밖에서 직접 그리는 글자용.</summary>
    public static FontFamily Drawing => Special ?? new("Segoe UI, Malgun Gothic");

    /// <summary>창을 만들 때 InitializeComponent보다 먼저 부른다.</summary>
    public static void Apply(Window window)
    {
        window.Language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.Name);
        const string themeKey = "ContentControlThemeFontFamily"; // Fluent 테마의 단추, 입력 칸, 툴팁이 쓰는 글꼴
        var app = Application.Current.Resources;
        if (Special is { } font) app[themeKey] = window.FontFamily = font;
        else app.Remove(themeKey);
    }
}
