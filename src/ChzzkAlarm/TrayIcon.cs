using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace ChzzkAlarm;

/// <summary>작업 표시줄 알림 영역 아이콘 (누가 방송 중이면 초록, 아니면 회색)</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ToolStripMenuItem _pauseItem;
    private readonly WinForms.ToolStripMenuItem _autoStartItem;
    private Drawing.Icon? _current;
    private IntPtr _currentHandle;
    private bool? _lastLive;

    public TrayIcon(App app)
    {
        _app = app;
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("열기", null, (_, _) => _app.ShowMainWindow());
        menu.Items.Add("지금 확인", null, (_, _) => _app.Poller.TriggerNow());
        menu.Items.Add("설정…", null, (_, _) => _app.ShowSettings());
        menu.Items.Add(new WinForms.ToolStripSeparator());

        _pauseItem = new WinForms.ToolStripMenuItem("알림 일시 중지") { CheckOnClick = true };
        _pauseItem.CheckedChanged += (_, _) =>
        {
            _app.NotificationsPaused = _pauseItem.Checked;
            UpdateTooltip();
        };
        menu.Items.Add(_pauseItem);

        _autoStartItem = new WinForms.ToolStripMenuItem("윈도우 시작 시 실행") { CheckOnClick = true };
        _autoStartItem.CheckedChanged += (_, _) => AutoStart.Set(_autoStartItem.Checked);
        menu.Items.Add(_autoStartItem);
        menu.Opening += (_, _) => _autoStartItem.Checked = AutoStart.IsEnabled;

        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("종료", null, (_, _) => _app.ExitApp());

        _icon = new WinForms.NotifyIcon
        {
            ContextMenuStrip = menu,
            Text = "치지직 방송 알림",
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) _app.ShowMainWindow(); };
        SetIcon(false);
    }

    private int _liveCount;
    private List<string> _liveNames = new();

    public void UpdateStatus(int liveCount, IEnumerable<string> liveNames)
    {
        _liveCount = liveCount;
        _liveNames = liveNames.ToList();
        SetIcon(liveCount > 0);
        UpdateTooltip();
    }

    private void UpdateTooltip()
    {
        var text = _liveCount == 0 ? "치지직 알림 · 방송 중 없음" : $"방송 중 {_liveCount}명: " + string.Join(", ", _liveNames);
        if (_app.NotificationsPaused) text = "[일시 중지] " + text;
        _icon.Text = text.Length > 63 ? text.Substring(0, 62) + "…" : text; // NotifyIcon 최대 63자
    }

    private void SetIcon(bool live)
    {
        if (_lastLive == live) return;
        _lastLive = live;
        var (icon, handle) = Draw(live ? Drawing.Color.FromArgb(0, 255, 163) : Drawing.Color.FromArgb(110, 114, 122), 32);
        _icon.Icon = icon;
        _current?.Dispose();
        if (_currentHandle != IntPtr.Zero) Native.DestroyIcon(_currentHandle);
        _current = icon;
        _currentHandle = handle;
    }

    /// <summary>둥근 배경에 "치" 글자 아이콘</summary>
    private static (Drawing.Icon icon, IntPtr handle) Draw(Drawing.Color color, int size)
    {
        using var bmp = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Drawing.Color.Transparent);
            using var bg = new Drawing.SolidBrush(color);
            g.FillEllipse(bg, 1, 1, size - 2, size - 2);
            using var font = new Drawing.Font("Malgun Gothic", size * 0.46f, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var fg = new Drawing.SolidBrush(Drawing.Color.FromArgb(20, 21, 23));
            var fmt = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center };
            g.DrawString("치", font, fg, new Drawing.RectangleF(0, 1, size, size), fmt);
        }
        var h = bmp.GetHicon();
        return (Drawing.Icon.FromHandle(h), h);
    }

    /// <summary>창 아이콘용 (WPF)</summary>
    public static ImageSource CreateWindowIcon()
    {
        var (icon, handle) = Draw(Drawing.Color.FromArgb(0, 255, 163), 64);
        try
        {
            var src = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            icon.Dispose();
            Native.DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _current?.Dispose();
        if (_currentHandle != IntPtr.Zero) { Native.DestroyIcon(_currentHandle); _currentHandle = IntPtr.Zero; }
    }
}
