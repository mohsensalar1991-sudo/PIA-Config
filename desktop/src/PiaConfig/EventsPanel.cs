using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace PiaConfig;

public sealed class EventPanelRow
{
    public ImportantEvent Event { get; init; } = new(DateTimeOffset.MinValue, "INFO", "", "");
    public string TimeText { get; init; } = "";
    public string LevelText { get; init; } = "";
    public StatusTone LevelTone { get; init; } = StatusTone.Muted;
    public string CodeText { get; init; } = "";
    public string Text { get; init; } = "";
    public string ToolTip { get; init; } = "";
}

/// <summary>Pure paging and text rules for the Events page in the new panel.</summary>
public sealed class EventsPanelViewModel : INotifyPropertyChanged
{
    public const int PageSize = 8;
    public const string EmptyText = "رویداد مهمی ثبت نشده است.";
    public const string CopyEmptyText = "رویداد مهمی ثبت نشده است.";
    public const string CopiedMessage = "گزارش رویدادها کپی شد.";
    public const string CopyFailedMessage = "کپی کردن گزارش ممکن نشد.";
    public const string RefreshMessage = "فقط رویدادهای مهم برنامه نمایش داده می شوند.";
    public const string DeleteOneMessage = "رویداد حذف شد.";
    public const string NothingToDeleteMessage = "رویدادی برای حذف نیست.";
    public const string NothingOldMessage = "رویداد قدیمی تری وجود ندارد.";
    public const string AllDeletedMessage = "همه رویدادها حذف شد.";
    public const string ClearConfirmMessage = "همه رویدادهای مهم حذف شوند؟ این کار برگشت پذیر نیست.";

    private readonly MiniRelayCommand _previousCommand;
    private readonly MiniRelayCommand _nextCommand;
    private List<ImportantEvent> _events = new();
    private IReadOnlyList<EventPanelRow> _rows = Array.Empty<EventPanelRow>();
    private int _pageIndex;
    private string _noteText = "";
    private StatusTone _noteTone = StatusTone.Muted;

    public event PropertyChangedEventHandler? PropertyChanged;

    public EventsPanelViewModel()
    {
        _previousCommand = new MiniRelayCommand(Previous);
        _nextCommand = new MiniRelayCommand(Next);
    }

    public ICommand PreviousCommand => _previousCommand;
    public ICommand NextCommand => _nextCommand;
    public IReadOnlyList<EventPanelRow> Rows => _rows;
    public int TotalCount => _events.Count;
    public int PageIndex => _pageIndex;
    public int PageCount => Math.Max(1, (_events.Count + PageSize - 1) / PageSize);
    public bool ShowEmpty => _rows.Count == 0;
    public bool ShowList => _rows.Count > 0;
    public bool CanPrevious => _pageIndex > 0;
    public bool CanNext => _pageIndex < PageCount - 1;
    public string CountText => MainLogic.Ltr(_events.Count.ToString(CultureInfo.InvariantCulture)) + " رویداد";
    public string PageText => "صفحه " + MainLogic.Ltr((_pageIndex + 1).ToString(CultureInfo.InvariantCulture)) +
                              " از " + MainLogic.Ltr(PageCount.ToString(CultureInfo.InvariantCulture));
    public string NoteText => _noteText;
    public bool HasNote => !string.IsNullOrEmpty(_noteText);
    public StatusTone NoteTone => _noteTone;
    public string EmptyStateText => EmptyText;

    public static string LevelLabel(string? level)
    {
        return (level ?? "").Trim().ToUpperInvariant() switch
        {
            "ERR" => "خطا",
            "WARN" => "هشدار",
            _ => "اطلاع",
        };
    }

    public static StatusTone LevelToneFor(string? level)
    {
        return (level ?? "").Trim().ToUpperInvariant() switch
        {
            "ERR" => StatusTone.Error,
            "WARN" => StatusTone.Accent,
            _ => StatusTone.Muted,
        };
    }

    public void UpdateEvents(IEnumerable<ImportantEvent>? events, bool resetPage = false)
    {
        _events = events?
            .Where(e => e is not null)
            .OrderByDescending(e => e.TimeUtc)
            .ToList() ?? new List<ImportantEvent>();
        if (resetPage) _pageIndex = 0;
        RebuildPage();
    }

    public void SetNote(string? text, StatusTone tone = StatusTone.Muted)
    {
        string normalized = text ?? "";
        if (!string.Equals(_noteText, normalized, StringComparison.Ordinal))
        {
            _noteText = normalized;
            OnPropertyChanged(nameof(NoteText));
            OnPropertyChanged(nameof(HasNote));
        }
        if (_noteTone != tone)
        {
            _noteTone = tone;
            OnPropertyChanged(nameof(NoteTone));
        }
    }

    public void Previous()
    {
        if (_pageIndex <= 0) return;
        _pageIndex--;
        RebuildPage();
    }

    public void Next()
    {
        if (_pageIndex >= PageCount - 1) return;
        _pageIndex++;
        RebuildPage();
    }

    public string BuildCopyText()
    {
        if (_events.Count == 0) return CopyEmptyText;
        var lines = _events.Select(item =>
            item.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
            " | " + LevelLabel(item.Level) +
            " | " + item.Code +
            " | " + item.Text);
        return string.Join(Environment.NewLine, lines);
    }

    public IReadOnlyList<ImportantEvent> SnapshotEvents() => _events.ToList();

    public EventPanelRow? FindRow(ImportantEvent? item)
    {
        if (item is null) return null;
        return _rows.FirstOrDefault(row =>
            row.Event.TimeUtc == item.TimeUtc &&
            string.Equals(row.Event.Code, item.Code, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(row.Event.Level, item.Level, StringComparison.OrdinalIgnoreCase));
    }

    private void RebuildPage()
    {
        int pages = PageCount;
        if (_pageIndex >= pages) _pageIndex = pages - 1;
        if (_pageIndex < 0) _pageIndex = 0;
        int start = _pageIndex * PageSize;
        var rows = new List<EventPanelRow>();
        for (int i = start; i < _events.Count && i < start + PageSize; i++)
        {
            var item = _events[i];
            string localTime = item.TimeUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string fullTime = item.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            string levelLabel = LevelLabel(item.Level);
            rows.Add(new EventPanelRow
            {
                Event = item,
                TimeText = MainLogic.Ltr(localTime),
                LevelText = levelLabel,
                LevelTone = LevelToneFor(item.Level),
                CodeText = MainLogic.Ltr(item.Code),
                Text = item.Text,
                ToolTip = MainLogic.Ltr(fullTime) + " — " + levelLabel + " — " + MainLogic.Ltr(item.Code) + " — " + item.Text,
            });
        }
        _rows = rows;
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(PageIndex));
        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(CanPrevious));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(PageText));
        _previousCommand.RaiseCanExecuteChanged();
        _nextCommand.RaiseCanExecuteChanged();
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
