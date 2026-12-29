using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace StreamFall.App;

/// <summary>
/// 붙여넣기 팝업의 그림. 수위가 진행률이고, 가운데 물줄기의 굵기가 속도다(이번 복사의 최고 속도가 가장 굵다).
/// 글자는 물에 잠긴 부분만 색이 바뀌도록 같은 글자를 하늘, 물줄기, 물에 각각 다른 색으로 겹쳐 그린다.
/// </summary>
public sealed class WaterView : FrameworkElement
{
    // 그림은 이 크기를 기준으로 그리고 실제 크기에 맞춰 늘린다
    const double W = 320, H = 300, Cx = W / 2;
    const int Trail = 60; // 위에서 아래까지의 굵기 기록. 속도 변화가 물줄기를 타고 내려온다
    const double TrailStep = 0.014;

    static readonly Brush
        Sky = Rgb(0xE6F1FB), SkyDark = Rgb(0x042C53), OnSky = Rgb(0x0C447C), OnSkyDark = Rgb(0xB5D4F4),
        Stream = Rgb(0x85B7EB), Streak = Rgb(0xB5D4F4), OnStream = Rgb(0x042C53),
        Deep = Rgb(0x185FA5), Bubble = Rgb(0x378ADD), OnDeep = Rgb(0xE6F1FB),
        // 일시정지: 물이 회색으로 멈춘다
        StreamOff = Rgb(0xB3B3B3), StreakOff = Rgb(0xD1D1D1), OnStreamOff = Rgb(0x2C2C2C), DeepOff = Rgb(0x5E5E5E), OnDeepOff = Rgb(0xEFEFEF);
    static readonly Typeface Face = new(new FontFamily("Segoe UI, Malgun Gothic"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    readonly double[] _trail = Enumerable.Repeat(0.5, Trail).ToArray();
    double _time, _level, _flow = 0.5, _trailTime;
    long _last;
    string _labelKey = "";
    Geometry _label = Geometry.Empty;

    /// <summary>일시정지 그림을 누르는 버튼. 그림은 물에 따라 색이 바뀌어야 해서 여기서 그린다.</summary>
    public UIElement? PauseButton { get; set; }

    public WaterView()
    {
        ClipToBounds = true;
        _timer.Tick += (_, _) => Step();
        // 최소화하거나 실패 화면에 가려지면 멈춰서 복사에 쓸 CPU를 뺏지 않는다
        IsVisibleChanged += (_, _) => { _last = 0; _timer.IsEnabled = IsVisible; };
    }

    void Step()
    {
        if (DataContext is not MainViewModel vm || Window.GetWindow(this)?.WindowState == WindowState.Minimized) { _last = 0; return; }
        var now = Environment.TickCount64;
        var dt = _last == 0 ? 0 : Math.Min(0.1, (now - _last) / 1000.0);
        _last = now;
        if (!SystemParameters.ClientAreaAnimation) // Windows에서 애니메이션을 꺼 두었으면 수위와 굵기만 바뀐다
        {
            (_level, _flow) = (vm.Percent / 100, vm.Flow);
            Array.Fill(_trail, _flow);
        }
        else if (!vm.IsPaused)
        {
            _time += dt;
            // 값은 0.4초마다 오므로 그 사이를 부드럽게 잇는다
            _level += (vm.Percent / 100 - _level) * Math.Min(1, dt * 4);
            _flow += (vm.Flow - _flow) * Math.Min(1, dt * 4);
            for (_trailTime += dt; _trailTime >= TrailStep; _trailTime -= TrailStep)
            {
                Array.Copy(_trail, 0, _trail, 1, Trail - 1);
                _trail[0] = _flow;
            }
        }
        InvalidateVisual();
    }

    static double HalfWidth(double flow) => 3 + 92 * flow; // 거의 멈춰도 실처럼 남겨 끝난 것처럼 보이지 않게 한다

    double HalfAt(double y)
    {
        var q = Math.Clamp(y / H * (Trail - 1), 0, Trail - 1.01);
        var i = (int)q;
        return HalfWidth(_trail[i] + (_trail[i + 1] - _trail[i]) * (q - i));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (DataContext is not MainViewModel vm || ActualWidth == 0) return;
        dc.PushTransform(new ScaleTransform(ActualWidth / W, ActualHeight / H));
        var off = vm.IsPaused;
        var dark = TryFindResource("SolidBackgroundFillColorBaseBrush") is SolidColorBrush { Color.G: < 128 };
        var all = new Rect(0, 0, W, H);
        var top = H - _level * (H + 12);
        var label = Label(vm);
        var hit = (HalfAt(Math.Max(0, top)) - 3) / 92; // 지금 수면에 닿은 물줄기의 세기(0~1). 부딪히는 모습은 모두 이 값을 따른다

        dc.DrawRectangle(dark ? SkyDark : Sky, null, all);
        dc.DrawGeometry(dark ? OnSkyDark : OnSky, null, label);

        if (top > 2)
        {
            dc.PushClip(StreamShape(top + 10));
            dc.DrawRectangle(off ? StreamOff : Stream, null, all);
            for (var k = 0; k < 22; k++)
            {
                var (q, n) = Life(k, 0.8, 1.4);
                var y = q * (top + 24) - 24;
                dc.DrawRectangle(off ? StreakOff : Streak, null, new Rect(Cx + (Rand(k, n, 1) * 2 - 1) * HalfAt(y) * 0.92, y, 2, 10 + 14 * Rand(k, n, 2)));
            }
            dc.DrawGeometry(off ? OnStreamOff : OnStream, null, label);
            dc.Pop();
        }

        // 굵은 물줄기는 부딪히는 자리에 거품을 일으킨다. 가늘면 거품 없이 잔물결만 퍼진다
        var foam = Math.Clamp((hit - 0.2) / 0.6, 0, 1);
        if (foam > 0 && top > 8)
        {
            var puffs = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (var k = 0; k < 26; k++)
            {
                var (q, n) = Life(k, 0.7, 1.5);
                var r = (3 + 9 * Rand(k, n, 3)) * foam * Math.Sin(Math.PI * q);
                puffs.Children.Add(new EllipseGeometry(new Point(Cx + (Rand(k, n, 1) * 2 - 1) * HalfWidth(hit) * (1.05 + 0.25 * q), top - 2 - foam * 7 * Rand(k, n, 2)), r, r));
            }
            dc.PushClip(puffs);
            dc.DrawRectangle(off ? StreakOff : Streak, null, all);
            dc.DrawGeometry(off ? OnStreamOff : OnStream, null, label);
            dc.Pop();
        }

        // 뒤쪽 물결과 앞쪽 물
        dc.PushClip(Surface(top - 7, 5, _time * 1.3 + 2, hit));
        dc.DrawRectangle(off ? StreamOff : Stream, null, all);
        dc.DrawGeometry(off ? OnStreamOff : OnStream, null, label);
        dc.Pop();

        dc.PushClip(Surface(top, 4, _time * 2, hit));
        dc.DrawRectangle(off ? DeepOff : Deep, null, all);
        if (!off)
        {
            // 공기 방울 기둥의 폭도 속도다. 물이 거의 차서 물줄기가 짧아져도 속도가 보인다
            var count = 10 + _flow * 34;
            for (var k = 0; k < count; k++)
            {
                var (q, n) = Life(k, 0.3, 0.8);
                var x = Cx + (Rand(k, n, 1) + Rand(k, n, 2) - 1) * HalfWidth(_flow) * (1 + q * 0.4) + Math.Sin(_time * 3 + k) * 2;
                // 생길 때와 사라질 때, 속도에 따라 수가 바뀔 때 모두 크기로 서서히 나타나고 없어진다
                var r = (1 + 3.5 * Rand(k, n, 3)) * Math.Sin(Math.PI * Math.Sqrt(q)) * Math.Min(1, count - k);
                dc.DrawEllipse(Bubble, null, new Point(x, top + 4 + q * Math.Min(H - top, 50 + 100 * Rand(k, n, 4))), r, r);
            }
        }
        dc.DrawGeometry(off ? OnDeepOff : OnDeep, null, label);
        dc.Pop();

        if (top > 8 && !off)
        {
            // 물줄기 양 끝에서 튀는 물방울. 가늘면 몇 방울이 낮게, 굵으면 많이, 높고 멀리 튄다
            var drops = 3 + 37 * hit;
            for (var k = 0; k < drops; k++)
            {
                var (q, n) = Life(k, 1, 2);
                var side = Rand(k, n, 1) < 0.5 ? -1 : 1;
                var x = Cx + side * (HalfWidth(hit) * (0.8 + 0.3 * Rand(k, n, 2)) + q * Rand(k, n, 3) * (6 + 55 * hit));
                var r = (0.8 + (1 + 1.6 * hit) * Rand(k, n, 4)) * (1 - q * 0.6) * Math.Min(1, drops - k);
                dc.DrawEllipse(dark ? OnDeep : Bubble, null, new Point(x, top - (5 + 50 * hit) * Rand(k, n, 5) * 4 * q * (1 - q)), r, r);
            }
        }
        dc.Pop();
    }

    static double Frac(double x) => x - Math.Floor(x);

    /// <summary>방울 k의 지금 수명(0~1)과 몇 번째로 태어난 것인지. 수명 길이와 시작 시각이 방울마다 달라 무늬가 생기지 않는다.</summary>
    (double Age, double Birth) Life(int k, double slow, double fast)
    {
        var t = _time * (slow + (fast - slow) * Rand(k, 0, 8)) + Rand(k, 0, 9) * 10;
        return (Frac(t), Math.Floor(t));
    }

    /// <summary>방울이 새로 태어날 때마다 달라지고, 사는 동안에는 그대로인 난수(0~1).</summary>
    static double Rand(int k, double birth, int salt) => Frac(Math.Sin(k * 127.1 + birth * 311.7 + salt * 74.7) * 43758.5453);

    Geometry StreamShape(double bottom)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(Cx - HalfAt(0), 0), true, true);
            for (var y = 4.0; y < bottom; y += 4) c.LineTo(new(Cx - HalfAt(y), y), false, false);
            for (var y = bottom; y >= 0; y -= 4) c.LineTo(new(Cx + HalfAt(y), y), false, false);
            c.LineTo(new(Cx + HalfAt(0), 0), false, false);
        }
        g.Freeze();
        return g;
    }

    Geometry Surface(double y, double height, double phase, double hit)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(0, H), true, true);
            for (var x = 0.0; x <= W; x += 4)
            {
                // 물줄기 밖으로는 물결이 퍼져 나간다. 가늘면 촘촘하고 낮게 가까이만, 굵으면 크고 넓게 멀리 간다
                var away = Math.Abs(x - Cx) - HalfWidth(hit);
                var ring = (1.2 + 7 * hit) * Math.Exp(-Math.Max(0, away) / (30 + 70 * hit)) * Math.Sin(Math.Max(0, away) * (0.3 - 0.21 * hit) - _time * 7);
                // 물줄기 안쪽은 굵을수록 눌리고 들끓는다
                var boil = away < 0 ? hit * (5 * Math.Min(1, -away / 25) + 3 * Math.Sin(x * 0.23 + _time * 11) * Math.Sin(x * 0.11 - _time * 7)) : 0;
                var calm = height * (0.6 + 0.4 * hit);
                c.LineTo(new(x, y + ring + boil + calm * Math.Sin(x * 0.034 + phase) + calm * 0.4 * Math.Sin(x * 0.08 - phase)), false, false);
            }
            c.LineTo(new(W, H), false, false);
        }
        g.Freeze();
        return g;
    }

    /// <summary>글자와 일시정지 그림의 윤곽. 내용이 바뀔 때만 새로 만든다.</summary>
    Geometry Label(MainViewModel vm)
    {
        // 마우스를 올렸거나 키보드로 옮겨 왔거나 멈춰 있을 때만 일시정지 그림을 보인다
        var hot = PauseButton is { IsMouseOver: true } || (PauseButton is { IsKeyboardFocused: true } && InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        var show = hot || vm.IsPaused || Window.GetWindow(this) is { IsMouseOver: true };
        var percent = $"{Math.Floor(vm.Percent):0}%";
        var state = vm.IsPaused ? "일시정지" : vm.IsScanning ? "파일 확인 중" : vm.EtaText;
        var speed = vm.IsPaused || vm.IsScanning ? "" : vm.SpeedText;
        if (vm.FailCount > 0) speed += $"{(speed.Length > 0 ? " · " : "")}실패 {vm.FailCount:N0}개";
        var key = $"{percent}|{state}|{speed}|{show}|{hot}|{vm.IsPaused}";
        if (key == _labelKey) return _label;
        _labelKey = key;

        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        void Line(string text, double size, double baseline)
        {
            if (text.Length == 0) return;
            var f = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, Brushes.Black, 1);
            all.Children.Add(f.BuildGeometry(new(Cx - f.Width / 2, baseline - f.Baseline)));
        }
        Line(percent, 76, 0);
        // 글꼴의 위아래 여백이 아니라 보이는 숫자를 기준으로, 제목 표시줄(약 28)까지 포함한 창의 정가운데에 놓는다
        var box = all.Children[0].Bounds;
        all.Children[0].Transform = new TranslateTransform(Cx - (box.Left + box.Right) / 2, H / 2 - 14 - (box.Top + box.Bottom) / 2);
        Line(state, 17, 192);
        Line(speed, 14, 214);
        if (show)
        {
            var icon = Geometry.Parse(vm.IsPaused ? "M -10,-16 L 16,0 L -10,16 Z" : "M -12,-15 H -4 V 15 H -12 Z M 4,-15 H 12 V 15 H 4 Z").Clone();
            var scale = hot ? 1.2 : 1;
            icon.Transform = new MatrixTransform(scale, 0, 0, scale, Cx, 250);
            all.Children.Add(icon);
        }
        all.Freeze();
        return _label = all;
    }

    static SolidColorBrush Rgb(int rgb)
    {
        var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        b.Freeze();
        return b;
    }
}
