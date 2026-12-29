using System.Windows.Controls;

namespace StreamFall.App;

/// <summary>눌러도 스스로 켜지지 않는 스위치. 등록에 실패하거나 취소할 수 있어, 실제 상태(IsChecked 바인딩)가 바뀔 때만 움직인다.</summary>
public sealed class StateSwitch : CheckBox
{
    public event EventHandler? Toggled;
    protected override void OnToggle() => Toggled?.Invoke(this, EventArgs.Empty);
}
