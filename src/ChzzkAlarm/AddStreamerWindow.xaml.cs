using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ChzzkAlarm.Core;

namespace ChzzkAlarm;

public partial class AddStreamerWindow : Window
{
    private readonly App _app = App.Instance;
    private bool _searching;

    public AddStreamerWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => QueryBox.Focus();
    }

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        var q = QueryBox.Text.Trim();
        if (q.Length == 0 || _searching) return;
        _searching = true;
        StatusText.Text = "검색 중…";
        try
        {
            List<ChannelInfo> results;
            var id = ChannelIdParser.TryParse(q);
            if (id != null)
            {
                var ch = await _app.Api.GetChannelAsync(id);
                results = ch != null ? new List<ChannelInfo> { ch } : new List<ChannelInfo>();
            }
            else
            {
                results = await _app.Api.SearchChannelsAsync(q, 20);
            }

            ResultList.ItemsSource = results.Select(r => new ResultItem(r, _app.IsRegistered(r.ChannelId))).ToList();
            StatusText.Text = results.Count == 0
                ? "찾는 채널이 없어요. 채널 주소(https://chzzk.naver.com/…)를 붙여넣어 보세요."
                : $"{results.Count}개 찾음 — 추가 버튼을 누르세요.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "검색 실패: 인터넷 연결을 확인하거나 잠시 후 다시 해 보세요. (" + ex.GetType().Name + ")";
        }
        finally
        {
            _searching = false;
        }
    }

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ResultItem item } || !item.CanAdd) return;
        _app.AddStreamer(item.Info);
        item.MarkAdded();
        StatusText.Text = $"{item.Info.Name} 추가됨. 계속 추가하거나 창을 닫으세요.";
    }

    public sealed class ResultItem : INotifyPropertyChanged
    {
        public ChannelInfo Info { get; }
        private bool _registered;

        public ResultItem(ChannelInfo info, bool registered)
        {
            Info = info;
            _registered = registered;
        }

        public string Name => Info.Name;
        public string? ImageUrl => Info.ImageUrl;
        public int Followers => Info.Followers;
        public bool IsLive => Info.IsLive;
        public bool Verified => Info.Verified;
        public bool CanAdd => !_registered;
        public string ButtonText => _registered ? "등록됨" : "추가";

        public event PropertyChangedEventHandler? PropertyChanged;

        public void MarkAdded()
        {
            _registered = true;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanAdd)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ButtonText)));
        }
    }
}
