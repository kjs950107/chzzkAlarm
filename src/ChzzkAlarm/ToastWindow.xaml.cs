using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ChzzkAlarm;

public sealed class ToastContent
{
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = "";
    public string Title { get; init; } = "";
    public string Keyword { get; init; } = "";
    public string? ImageUrl { get; init; }
    public bool Highlight { get; init; }
    /// <summary>0 이하 = 직접 닫을 때까지</summary>
    public int Seconds { get; init; } = 10;
    public Action? OnClick { get; init; }
}

/// <summary>오른쪽 아래에 뜨는 알림 팝업 (포커스를 뺏지 않음)</summary>
public partial class ToastWindow : Window
{
    private readonly ToastContent _c;
    private readonly DispatcherTimer? _timer;
    private bool _closing;

    public ToastWindow(ToastContent c)
    {
        InitializeComponent();
        _c = c;

        KindText.Text = c.Kind;
        NameText.Text = c.Name;
        CategoryText.Text = c.Category;
        TitleText.Text = c.Title;
        TitleText.Visibility = string.IsNullOrWhiteSpace(c.Title) ? Visibility.Collapsed : Visibility.Visible;
        KeywordText.Text = c.Keyword;
        KeywordText.Visibility = string.IsNullOrWhiteSpace(c.Keyword) ? Visibility.Collapsed : Visibility.Visible;
        InitialText.Text = string.IsNullOrEmpty(c.Name) ? "" : c.Name.Substring(0, 1);

        if (c.ImageUrl == "") AvatarBox.Visibility = Visibility.Collapsed; // 요약 알림
        else if (c.ImageUrl != null)
        {
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(c.ImageUrl);
                img.DecodePixelWidth = 100;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                AvatarImage.Fill = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            }
            catch { }
        }

        if (c.Highlight)
        {
            var star = (Brush)FindResource("StarBrush");
            Card.BorderBrush = star;
            AvatarRing.Stroke = star;
            KindText.Foreground = star;
        }

        if (c.Seconds > 0)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(c.Seconds) };
            _timer.Tick += (_, _) =>
            {
                if (IsMouseOver) return; // 마우스 올려 두면 안 닫힘
                FadeOutAndClose();
            };
        }

        Loaded += (_, _) =>
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            _timer?.Start();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.MakeNoActivate(new WindowInteropHelper(this).Handle);
    }

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        _c.OnClick?.Invoke();
        FadeOutAndClose();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => FadeOutAndClose();

    public void FadeOutAndClose()
    {
        if (_closing) return;
        _closing = true;
        _timer?.Stop();
        var anim = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160));
        anim.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, anim);
    }
}
