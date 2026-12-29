using System.Windows;

namespace StreamFall.App;

public partial class PasteWindow : Window
{
    TaskCompletionSource<bool>? _choice;

    public PasteWindow()
    {
        Fonts.Apply(this);
        InitializeComponent();
        Water.PauseButton = PauseButton;
        // 복사 중에 ✕를 누르면 중지로 친다. 정리가 끝나면 App이 창을 닫는다
        Closing += (_, e) =>
        {
            if (DataContext is not MainViewModel { IsRunning: true } vm) return;
            e.Cancel = true;
            vm.StopCommand.Execute(null);
        };
        Closed += (_, _) => _choice?.TrySetResult(false);
    }

    /// <summary>실패 화면을 보여 주고 기다린다. 다시 시도를 누르면 true, 창을 닫으면 false.</summary>
    public async Task<bool> ShowFailureAsync()
    {
        _choice = new();
        (Progress.Visibility, Failure.Visibility) = (Visibility.Collapsed, Visibility.Visible);
        RetryButton.Focus();
        var retry = await _choice.Task;
        if (retry) (Progress.Visibility, Failure.Visibility) = (Visibility.Visible, Visibility.Collapsed);
        return retry;
    }

    void Retry_Click(object sender, RoutedEventArgs e) => _choice?.TrySetResult(true);
    void Details_Click(object sender, RoutedEventArgs e) => ((MainViewModel)DataContext).OpenLog();
}
