using System.Windows.Markup;

namespace StreamFall.App;

/// <summary>XAML의 한국어를 지금 언어로 바꾼다. 예: Text="{local:Tr '단축키'}"</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension() { }
    public TrExtension(string text) => Text = text;
    [ConstructorArgument("text")] public string Text { get; set; } = "";
    public override object ProvideValue(IServiceProvider services) => T(Text);
}
