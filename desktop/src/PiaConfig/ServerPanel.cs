using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace PiaConfig;

public enum ServerPanelStatusFilter
{
    All = 0,
    Healthy = 1,
    Failed = 2,
    Untested = 3,
}

public enum ServerPanelSortMode
{
    Name = 0,
    Latency = 1,
    Speed = 2,
}

public sealed class ServerPanelCountryOption
{
    public string Code { get; init; } = "";
    public string Label { get; init; } = "";
    public string DisplayText { get; init; } = "";
    public string EnglishName { get; init; } = "";
    public string PersianName { get; init; } = "";
}

public readonly record struct ServerHealthCounts(int Healthy, int Failed, int Tested, int Total);

/// <summary>One row of the server panel: a server row (flat or tree child) or a country group header.</summary>
public sealed class ServerPanelRow : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isConnected;
    private bool _isFavorite;
    private bool _isSpeedSelected;
    private bool _isSpeedBusy;
    private bool _isExpanded;
    private bool _actionsEnabled = true;
    private int _groupHealthyCount;
    private int _groupServerCount;
    private string _speedText = "—";
    private string _speedToolTip = "هنوز تست سرعت انجام نشده است.";
    private string _latencyText = "—";
    private StatusTone _latencyTone = StatusTone.Muted;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ServerTarget? Target { get; init; }
    public bool IsGroup { get; init; }
    public bool IsServer => !IsGroup;
    public bool IsFlatServer => !IsGroup && !IsTreeServer;
    public bool IsTreeServer { get; init; }
    public string StreamPlusText => MainLogic.Ltr("Stream+");
    public string TargetKey { get; init; } = "";
    public string CountryCode { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string CountryPersianName { get; init; } = "";
    public string CityText { get; init; } = "";
    public bool HasCity { get; init; }
    public string IpText { get; init; } = "";
    public bool IsStreamPlus { get; init; }
    public string ToolTip { get; init; } = "";
    public string GroupEnglishName { get; init; } = "";
    public string GroupPersianName { get; init; } = "";

    public string LatencyText
    {
        get => _latencyText;
        set => SetField(ref _latencyText, value);
    }

    public StatusTone LatencyTone
    {
        get => _latencyTone;
        set => SetField(ref _latencyTone, value);
    }

    public string SpeedText => _isSpeedBusy ? "…" : _speedText;

    public bool HasSpeed => _speedText != "—";

    public string SpeedToolTip => _speedToolTip;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => SetField(ref _isConnected, value);
    }

    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            if (!SetField(ref _isFavorite, value)) return;
            OnPropertyChanged(nameof(FavoriteGlyph));
            OnPropertyChanged(nameof(FavoriteToolTip));
        }
    }

    public string FavoriteGlyph => _isFavorite ? "★" : "☆";

    public string FavoriteToolTip => _isFavorite ? "حذف از علاقه مندی ها" : "افزودن به علاقه مندی ها";

    public bool IsSpeedSelected
    {
        get => _isSpeedSelected;
        set => SetField(ref _isSpeedSelected, value);
    }

    public bool IsSpeedBusy
    {
        get => _isSpeedBusy;
        set
        {
            if (SetField(ref _isSpeedBusy, value))
            {
                OnPropertyChanged(nameof(SpeedText));
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetField(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(GroupChevron));
            }
        }
    }

    public string GroupChevron => _isExpanded ? "▾" : "▸";

    public int GroupHealthyCount
    {
        get => _groupHealthyCount;
        private set
        {
            if (SetField(ref _groupHealthyCount, value))
            {
                OnPropertyChanged(nameof(GroupHealthyText));
            }
        }
    }

    public int GroupServerCount
    {
        get => _groupServerCount;
        private set
        {
            if (SetField(ref _groupServerCount, value))
            {
                OnPropertyChanged(nameof(GroupServerText));
            }
        }
    }

    public string GroupHealthyText => MainLogic.Ltr(_groupHealthyCount.ToString(CultureInfo.InvariantCulture)) + " سالم";

    public string GroupServerText => MainLogic.Ltr(_groupServerCount.ToString(CultureInfo.InvariantCulture)) + " سرور";

    public bool ActionsEnabled
    {
        get => _actionsEnabled;
        set => SetField(ref _actionsEnabled, value);
    }

    public void SetFavorite(bool favorite)
    {
        IsFavorite = favorite;
    }

    public void SetLatency(string text, StatusTone tone)
    {
        LatencyText = string.IsNullOrWhiteSpace(text) ? "—" : text;
        LatencyTone = tone;
    }

    public void SetSpeed(string? text, DateTimeOffset? speedTestedAtUtc = null)
    {
        string normalized = string.IsNullOrWhiteSpace(text) ? "—" : text!;
        string nextToolTip = normalized == "—"
            ? "هنوز تست سرعت انجام نشده است."
            : (speedTestedAtUtc.HasValue && speedTestedAtUtc.Value > DateTimeOffset.MinValue
                ? "آخرین تست سرعت: " + MainLogic.Ltr(speedTestedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
                : "");
        bool speedChanged = _speedText != normalized;
        if (speedChanged)
        {
            _speedText = normalized;
        }
        if (_speedToolTip != nextToolTip)
        {
            _speedToolTip = nextToolTip;
            OnPropertyChanged(nameof(SpeedToolTip));
        }
        if (speedChanged)
        {
            OnPropertyChanged(nameof(SpeedText));
            OnPropertyChanged(nameof(HasSpeed));
        }
    }

    public void SetSpeedBusy(bool busy)
    {
        IsSpeedBusy = busy;
    }

    public void SetExpanded(bool expanded)
    {
        IsExpanded = expanded;
    }

    public void SetGroupCounts(int healthy, int serverCount)
    {
        GroupHealthyCount = Math.Max(0, healthy);
        GroupServerCount = Math.Max(0, serverCount);
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName ?? "");
        return true;
    }
}

/// <summary>
/// Pure filtering, sorting, grouping, health summary and speed text rules for the new server panel.
/// All strings follow the Persian UI rules (no ZWNJ or Arabic letter forms).
/// </summary>
public static class ServerPanelService
{
    public const int TopLowLatencyCount = 20;
    public const long FastLatencyThresholdMs = 250;
    public static readonly long[] SpeedSizePresetsBytes = SpeedTester.PresetDownloadBytes;

    public static bool DefaultSortDescending(ServerPanelSortMode mode)
    {
        return mode == ServerPanelSortMode.Speed;
    }

    public static string BuildSortHeader(string label, bool active, bool descending)
    {
        return active ? label + (descending ? " ↓" : " ↑") : label;
    }

    public static List<ServerPanelCountryOption> BuildCountryOptions(IEnumerable<ServerTarget>? targets)
    {
        var raw = MainLogic.BuildCountryOptions(targets ?? Array.Empty<ServerTarget>());
        var result = new List<ServerPanelCountryOption>(raw.Count);
        foreach (var option in raw)
        {
            result.Add(new ServerPanelCountryOption
            {
                Code = option.Code,
                Label = option.Label,
                DisplayText = option.Code.Length == 0 ? option.Label : MainLogic.Ltr(option.Label),
                EnglishName = option.EnglishName,
                PersianName = option.PersianName,
            });
        }
        return result;
    }

    public static List<ServerPanelCountryOption> FilterCountryOptions(
        IEnumerable<ServerPanelCountryOption>? options,
        string? search)
    {
        var list = options?.ToList() ?? new List<ServerPanelCountryOption>();
        var term = (search ?? "").Trim();
        if (term.Length == 0) return list;
        return list.Where(o =>
            o.Code.Length == 0
                ? Contains(o.Label, term)
                : Contains(o.Code, term) || Contains(o.Label, term) ||
                  Contains(o.EnglishName, term) || Contains(o.PersianName, term))
            .ToList();
    }

    public static List<ServerTarget> FilterTargets(
        IEnumerable<ServerTarget>? allTargets,
        string? searchText,
        string? countryCode,
        ServerPanelStatusFilter statusFilter,
        bool favoritesOnly,
        bool fastOnly,
        bool streamOnly,
        bool recentOnly,
        IReadOnlyCollection<string>? favorites,
        IReadOnlyCollection<string>? recent,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset now)
    {
        var favList = favorites?.ToList() ?? new List<string>();
        var recentList = recent?.ToList() ?? new List<string>();
        var filtered = MainLogic.FilterServerTargets(
            allTargets ?? Array.Empty<ServerTarget>(),
            searchText,
            favoritesOnly,
            favList,
            countryCode);
        var result = new List<ServerTarget>();
        foreach (var target in filtered)
        {
            ServerHealthRecord? record = GetRecord(records, target.Key);
            HealthStatus status = ServerHealthLogic.GetStatus(record, now, ServerHealthLogic.FailureCooldown);
            if (statusFilter == ServerPanelStatusFilter.Healthy && status != HealthStatus.Healthy) continue;
            if (statusFilter == ServerPanelStatusFilter.Failed && status != HealthStatus.Failed) continue;
            if (statusFilter == ServerPanelStatusFilter.Untested && status != HealthStatus.Untested) continue;
            if (fastOnly && !IsFastHealthy(record, now)) continue;
            if (streamOnly && !ServerNaming.IsStreaming(target.Region)) continue;
            if (recentOnly && !MainLogic.IsFavoriteTarget(recentList, target)) continue;
            result.Add(target);
        }
        return result;
    }

    public static List<ServerTarget> SortTargets(
        IEnumerable<ServerTarget>? targets,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        IReadOnlyDictionary<string, ServerNaming.NameInfo>? nameInfos,
        IReadOnlyDictionary<string, string>? displayNames,
        ServerPanelSortMode mode,
        bool descending,
        bool top20LowLatency,
        DateTimeOffset now)
    {
        var list = targets?.Where(t => t is not null).ToList() ?? new List<ServerTarget>();
        if (list.Count == 0) return list;
        if (top20LowLatency)
        {
            var healthy = list
                .Where(t => IsFastHealthy(GetRecord(records, t.Key), now, ignoreThreshold: true))
                .ToList();
            healthy.Sort((a, b) =>
            {
                long la = GetLatency(records, a.Key);
                long lb = GetLatency(records, b.Key);
                int c = la.CompareTo(lb);
                return c != 0 ? c : CompareAlphabetical(a, b, nameInfos, displayNames);
            });
            return healthy.Take(TopLowLatencyCount).ToList();
        }
        if (mode == ServerPanelSortMode.Name)
        {
            var byName = new List<ServerTarget>(list);
            byName.Sort((a, b) =>
            {
                int c = CompareAlphabetical(a, b, nameInfos, displayNames);
                return descending ? -c : c;
            });
            return byName;
        }
        var measured = new List<ServerTarget>();
        var others = new List<ServerTarget>();
        foreach (var target in list)
        {
            ServerHealthRecord? record = GetRecord(records, target.Key);
            bool hasValue = mode == ServerPanelSortMode.Latency
                ? IsHealthyWithLatency(record, now)
                : record is not null && record.DownloadMbps > 0;
            if (hasValue) measured.Add(target);
            else others.Add(target);
        }
        measured.Sort((a, b) =>
        {
            int c;
            if (mode == ServerPanelSortMode.Latency)
            {
                c = GetLatency(records, a.Key).CompareTo(GetLatency(records, b.Key));
            }
            else
            {
                c = GetSpeed(records, a.Key).CompareTo(GetSpeed(records, b.Key));
            }
            if (c == 0) c = CompareAlphabetical(a, b, nameInfos, displayNames);
            if (c != 0) return descending ? -c : c;
            return 0;
        });
        others.Sort((a, b) => CompareAlphabetical(a, b, nameInfos, displayNames));
        var result = new List<ServerTarget>(list.Count);
        result.AddRange(measured);
        result.AddRange(others);
        return result;
    }

    public static ServerHealthCounts CountHealth(
        IEnumerable<ServerTarget>? targets,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset now)
    {
        int healthy = 0;
        int failed = 0;
        int total = 0;
        foreach (var target in targets ?? Array.Empty<ServerTarget>())
        {
            if (target is null) continue;
            total++;
            ServerHealthRecord? record = GetRecord(records, target.Key);
            HealthStatus status = ServerHealthLogic.GetStatus(record, now, ServerHealthLogic.FailureCooldown);
            if (status == HealthStatus.Healthy) healthy++;
            else if (status == HealthStatus.Failed) failed++;
        }
        return new ServerHealthCounts(healthy, failed, healthy + failed, total);
    }

    public static string BuildHealthSummaryText(ServerHealthCounts counts, bool testing)
    {
        string text = "تست شده " + MainLogic.Ltr(counts.Tested.ToString(CultureInfo.InvariantCulture)) +
                      " از " + MainLogic.Ltr(counts.Total.ToString(CultureInfo.InvariantCulture)) +
                      " · " + MainLogic.Ltr(counts.Healthy.ToString(CultureInfo.InvariantCulture)) + " سالم" +
                      " · " + MainLogic.Ltr(counts.Failed.ToString(CultureInfo.InvariantCulture)) + " خراب";
        return testing ? text + " · در حال تست…" : text;
    }

    public static double ComputeSpeedProgressPercent(
        double baseBytes,
        long bytesRead,
        long bytesPerTarget,
        double totalBytes)
    {
        if (totalBytes <= 0 || bytesPerTarget <= 0) return 0;
        double read = Math.Clamp((double)bytesRead, 0, bytesPerTarget);
        double value = (baseBytes + read) * 100.0 / totalBytes;
        return double.IsFinite(value) ? Math.Clamp(value, 0, 100) : 0;
    }

    public static string BuildSpeedProgressText(
        string targetLabel,
        int index,
        int count,
        SpeedTestProgress? progress)
    {
        var p = progress ?? new SpeedTestProgress();
        int oneBased = index + 1;
        int total = Math.Max(1, count);
        string source = string.IsNullOrEmpty(p.SourceHost) ? "" : " — منبع " + MainLogic.Ltr(p.SourceHost);
        if (p.Phase == "download")
        {
            return "سرور " + MainLogic.Ltr(oneBased.ToString(CultureInfo.InvariantCulture)) + "/" +
                   MainLogic.Ltr(total.ToString(CultureInfo.InvariantCulture)) + source + " — دانلود " +
                   MainLogic.Ltr(MainWindowService.FormatMb(p.BytesRead) + " / " + MainWindowService.FormatMb(p.TotalBytes) + " مگابایت") +
                   " — " + MainLogic.Ltr(p.Mbps.ToString("0.0", CultureInfo.InvariantCulture) + " Mbps");
        }
        return "سرور " + MainLogic.Ltr(oneBased.ToString(CultureInfo.InvariantCulture)) + "/" +
               MainLogic.Ltr(total.ToString(CultureInfo.InvariantCulture)) +
               (string.IsNullOrEmpty(p.SourceHost) ? " — در حال اتصال…" : source);
    }

    public static string FormatSpeedValue(ServerHealthRecord? record)
    {
        if (record is null || record.DownloadMbps <= 0) return "—";
        return MainLogic.Ltr(record.DownloadMbps.ToString("0.0", CultureInfo.InvariantCulture));
    }

    public static string NormalizeCountryCode(string? code)
    {
        return (code ?? "").Trim().ToUpperInvariant();
    }

    public static string TargetCountryCode(ServerTarget target)
    {
        return NormalizeCountryCode(target.Country);
    }

    private static bool IsFastHealthy(ServerHealthRecord? record, DateTimeOffset now, bool ignoreThreshold = false)
    {
        if (!IsHealthyWithLatency(record, now)) return false;
        if (ignoreThreshold) return true;
        return record!.LatencyMs < FastLatencyThresholdMs;
    }

    private static bool IsHealthyWithLatency(ServerHealthRecord? record, DateTimeOffset now)
    {
        return record is not null &&
               ServerHealthLogic.GetStatus(record, now, ServerHealthLogic.FailureCooldown) == HealthStatus.Healthy &&
               record.LatencyMs > 0;
    }

    private static long GetLatency(IReadOnlyDictionary<string, ServerHealthRecord>? records, string key)
    {
        var record = GetRecord(records, key);
        return record?.LatencyMs ?? 0;
    }

    private static double GetSpeed(IReadOnlyDictionary<string, ServerHealthRecord>? records, string key)
    {
        var record = GetRecord(records, key);
        return record?.DownloadMbps ?? 0;
    }

    private static ServerHealthRecord? GetRecord(IReadOnlyDictionary<string, ServerHealthRecord>? records, string key)
    {
        if (records is null || string.IsNullOrEmpty(key)) return null;
        return records.TryGetValue(key, out var record) ? record : null;
    }

    private static int CompareAlphabetical(
        ServerTarget a,
        ServerTarget b,
        IReadOnlyDictionary<string, ServerNaming.NameInfo>? nameInfos,
        IReadOnlyDictionary<string, string>? displayNames)
    {
        ServerNaming.NameInfo? ia = GetNameInfo(nameInfos, a.Key);
        ServerNaming.NameInfo? ib = GetNameInfo(nameInfos, b.Key);
        string ca = ia?.Country ?? MainLogic.CountryEnglishName(a.Country);
        string cb = ib?.Country ?? MainLogic.CountryEnglishName(b.Country);
        int c = StringComparer.OrdinalIgnoreCase.Compare(ca, cb);
        if (c != 0) return c;
        string cityA = ia?.City ?? ServerNaming.CityName(a.Region);
        string cityB = ib?.City ?? ServerNaming.CityName(b.Region);
        c = StringComparer.OrdinalIgnoreCase.Compare(cityA, cityB);
        if (c != 0) return c;
        c = (ia?.Number ?? 0).CompareTo(ib?.Number ?? 0);
        if (c != 0) return c;
        c = StringComparer.OrdinalIgnoreCase.Compare(GetDisplayName(displayNames, a), GetDisplayName(displayNames, b));
        if (c != 0) return c;
        c = StringComparer.OrdinalIgnoreCase.Compare(a.Server.Ip, b.Server.Ip);
        if (c != 0) return c;
        return StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);
    }

    private static ServerNaming.NameInfo? GetNameInfo(IReadOnlyDictionary<string, ServerNaming.NameInfo>? infos, string key)
    {
        if (infos is null || string.IsNullOrEmpty(key)) return null;
        return infos.TryGetValue(key, out var info) ? info : null;
    }

    private static string GetDisplayName(IReadOnlyDictionary<string, string>? displayNames, ServerTarget target)
    {
        if (displayNames is not null && !string.IsNullOrEmpty(target.Key) &&
            displayNames.TryGetValue(target.Key, out var name) && !string.IsNullOrWhiteSpace(name))
        {
            return name;
        }
        return ServerNaming.SingleName(target);
    }

    private static bool Contains(string? value, string term)
    {
        return (value ?? "").Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// View model for the Servers page of the new panel. It owns filter, sort, tree, selection, test and
/// status state; the window only runs the real connect, health and speed operations.
/// </summary>
public sealed class ServerPanelViewModel : INotifyPropertyChanged
{
    private readonly Func<Task>? _refreshList;
    private readonly Action? _runHealthDefault;
    private readonly Action? _runHealthAll;
    private readonly Action? _runHealthFiltered;
    private readonly Action? _cancelHealth;
    private readonly Action? _runGroupSpeed;
    private readonly Action? _cancelSpeed;
    private readonly MiniRelayCommand _clearSearchCommand;
    private readonly MiniRelayCommand _clearCountryCommand;
    private readonly MiniRelayCommand _toggleFilterMenuCommand;
    private readonly MiniRelayCommand _toggleAllCommand;
    private readonly MiniRelayCommand _toggleTop20Command;
    private readonly MiniRelayCommand _toggleFavoritesOnlyCommand;
    private readonly MiniRelayCommand _toggleTreeViewCommand;
    private readonly MiniRelayCommand _toggleFastCommand;
    private readonly MiniRelayCommand _toggleStreamCommand;
    private readonly MiniRelayCommand _toggleRecentCommand;
    private readonly MiniRelayCommand _statusAllCommand;
    private readonly MiniRelayCommand _statusHealthyCommand;
    private readonly MiniRelayCommand _statusFailedCommand;
    private readonly MiniRelayCommand _statusUntestedCommand;
    private readonly MiniRelayCommand _clearFiltersCommand;
    private readonly MiniRelayCommand _sortNameCommand;
    private readonly MiniRelayCommand _sortLatencyCommand;
    private readonly MiniRelayCommand _sortSpeedCommand;
    private readonly MiniRelayCommand _closeAllCountriesCommand;
    private readonly MiniRelayCommand _flatViewCommand;
    private readonly MiniRelayCommand _toggleCountryPickerCommand;
    private readonly MiniRelayCommand _healthDefaultCommand;
    private readonly MiniRelayCommand _healthAllOrCancelCommand;
    private readonly MiniRelayCommand _healthFilteredCommand;
    private readonly MiniRelayCommand _speedCancelCommand;
    private readonly MiniRelayCommand _groupSpeedCommand;
    private readonly MiniRelayCommand _refreshCommand;

    private readonly HashSet<string> _expandedCountries = new(StringComparer.OrdinalIgnoreCase);
    private List<ServerTarget> _targets = new();
    private Dictionary<string, string> _displayNames = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ServerNaming.NameInfo> _nameInfos = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<string, ServerHealthRecord> _records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
    private List<string> _favorites = new();
    private List<string> _recent = new();
    private List<string> _speedSelectionKeys = new();
    private List<ServerPanelCountryOption> _allCountryOptions = new();
    private List<ServerPanelCountryOption> _countryOptions = new();
    private IReadOnlyList<ServerPanelRow> _rows = Array.Empty<ServerPanelRow>();
    private IReadOnlyList<ServerTarget> _filteredTargets = Array.Empty<ServerTarget>();
    private Dictionary<string, ServerPanelRow> _rowByKey = new(StringComparer.OrdinalIgnoreCase);
    private string _selectionAnchorKey = "";

    private DateTimeOffset _now;
    private DateTimeOffset _lastTimeSyncUtc = DateTimeOffset.MinValue;
    private ServerHealthCounts _healthCounts = new(0, 0, 0, 0);

    private string _searchText = "";
    private string _countryCode = "";
    private string _countrySearchText = "";
    private bool _countryPickerOpen;
    private bool _filterMenuOpen;
    private ServerPanelStatusFilter _statusFilter = ServerPanelStatusFilter.All;
    private bool _favoritesOnly;
    private bool _fastOnly;
    private bool _streamOnly;
    private bool _recentOnly;
    private bool _top20LowLatency;
    private bool _treeView;
    private ServerPanelSortMode _sortMode = ServerPanelSortMode.Name;
    private bool _sortDescending;

    private string _footerSummaryText = "";
    private string _emptyStateText = "";
    private bool _emptyStateVisible;
    private string _lastUpdatedText = "";
    private string _lastUpdatedToolTip = "";
    private string _listNoteText = "";
    private bool _isRefreshing;
    private DateTimeOffset? _listFetchedAtUtc;
    private bool _listFromCache;

    private string _selectedTargetKey = "";
    private string _connectedTargetKey = "";
    private bool _busy;
    private bool _loggedIn;
    private bool _isHealthTesting;
    private bool _isSpeedTesting;
    private string _healthStatusText = "";
    private double _healthProgressPercent;
    private string _speedStatusText = "";
    private double _speedProgressPercent;
    private string _speedBusyKey = "";
    private long _speedDownloadBytes = SpeedTester.DefaultDownloadBytes;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event Action<ServerTarget>? TargetSelected;

    public ServerPanelViewModel(
        UiSettings? initialSettings = null,
        Func<Task>? refreshList = null,
        Action? runHealthDefault = null,
        Action? runHealthAll = null,
        Action? cancelHealth = null,
        Action? runGroupSpeed = null,
        Action? cancelSpeed = null,
        Action? runHealthFiltered = null)
    {
        _refreshList = refreshList;
        _runHealthDefault = runHealthDefault;
        _runHealthAll = runHealthAll;
        _runHealthFiltered = runHealthFiltered;
        _cancelHealth = cancelHealth;
        _runGroupSpeed = runGroupSpeed;
        _cancelSpeed = cancelSpeed;

        var settings = initialSettings ?? new UiSettings();
        _searchText = settings.SearchText ?? "";
        _countryCode = ServerPanelService.NormalizeCountryCode(settings.SelectedCountryCode);
        _favoritesOnly = settings.FavoritesOnly;
        _favorites = settings.Favorites?.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList() ?? new List<string>();
        _recent = settings.RecentServers?.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList() ?? new List<string>();
        if (!string.IsNullOrWhiteSpace(settings.SortMode) &&
            Enum.TryParse<ServerSortMode>(settings.SortMode, true, out var mode) && Enum.IsDefined(mode))
        {
            if (mode == ServerSortMode.Latency)
            {
                _sortMode = ServerPanelSortMode.Latency;
                _sortDescending = settings.SortDescending;
            }
            else if (mode == ServerSortMode.Speed)
            {
                _sortMode = ServerPanelSortMode.Speed;
                _sortDescending = settings.SortDescending;
            }
        }
        _speedDownloadBytes = SpeedTester.NormalizePresetBytes(settings.SpeedTestSizeBytes);

        _clearSearchCommand = new MiniRelayCommand(() => SearchText = "");
        _clearCountryCommand = new MiniRelayCommand(ClearCountry);
        _toggleFilterMenuCommand = new MiniRelayCommand(ToggleFilterMenu);
        _toggleAllCommand = new MiniRelayCommand(ToggleAllChip);
        _toggleTop20Command = new MiniRelayCommand(ToggleTop20);
        _toggleFavoritesOnlyCommand = new MiniRelayCommand(() =>
        {
            _favoritesOnly = !_favoritesOnly;
            if (_favoritesOnly) _top20LowLatency = false;
            RebuildRows();
        });
        _toggleTreeViewCommand = new MiniRelayCommand(ToggleTreeView);
        _toggleFastCommand = new MiniRelayCommand(() =>
        {
            _fastOnly = !_fastOnly;
            if (_fastOnly) _top20LowLatency = false;
            RebuildRows();
        });
        _toggleStreamCommand = new MiniRelayCommand(() =>
        {
            _streamOnly = !_streamOnly;
            if (_streamOnly) _top20LowLatency = false;
            RebuildRows();
        });
        _toggleRecentCommand = new MiniRelayCommand(() =>
        {
            _recentOnly = !_recentOnly;
            if (_recentOnly) _top20LowLatency = false;
            RebuildRows();
        });
        _statusAllCommand = new MiniRelayCommand(() => SetStatusFilter(ServerPanelStatusFilter.All));
        _statusHealthyCommand = new MiniRelayCommand(() => SetStatusFilter(ServerPanelStatusFilter.Healthy));
        _statusFailedCommand = new MiniRelayCommand(() => SetStatusFilter(ServerPanelStatusFilter.Failed));
        _statusUntestedCommand = new MiniRelayCommand(() => SetStatusFilter(ServerPanelStatusFilter.Untested));
        _clearFiltersCommand = new MiniRelayCommand(ClearFilters);
        _sortNameCommand = new MiniRelayCommand(() => ToggleSort(ServerPanelSortMode.Name));
        _sortLatencyCommand = new MiniRelayCommand(() => ToggleSort(ServerPanelSortMode.Latency));
        _sortSpeedCommand = new MiniRelayCommand(() => ToggleSort(ServerPanelSortMode.Speed));
        _closeAllCountriesCommand = new MiniRelayCommand(CloseAllCountries);
        _flatViewCommand = new MiniRelayCommand(() => SetTreeView(false));
        _toggleCountryPickerCommand = new MiniRelayCommand(ToggleCountryPicker);
        _healthDefaultCommand = new MiniRelayCommand(() =>
        {
            if (CanStartHealthTest) _runHealthDefault?.Invoke();
        });
        _healthAllOrCancelCommand = new MiniRelayCommand(() =>
        {
            if (IsHealthTesting) _cancelHealth?.Invoke();
            else if (CanStartHealthTest) _runHealthAll?.Invoke();
        });
        _healthFilteredCommand = new MiniRelayCommand(() =>
        {
            if (HealthFilteredVisible && CanStartHealthTest) _runHealthFiltered?.Invoke();
        });
        _speedCancelCommand = new MiniRelayCommand(() =>
        {
            if (IsSpeedTesting) _cancelSpeed?.Invoke();
        });
        _groupSpeedCommand = new MiniRelayCommand(() =>
        {
            if (CanStartSpeedTest && _targets.Count > 0) _runGroupSpeed?.Invoke();
        });
        _refreshCommand = new MiniRelayCommand(() =>
        {
            if (!_isRefreshing) _ = _refreshList?.Invoke();
        });

        _emptyStateText = "فهرست سرورها خالی است؛ بروزرسانی را بزنید.";
        _emptyStateVisible = true;
        _lastUpdatedText = MainWindowService.BuildLastUpdatedText(null, false);
        _lastUpdatedToolTip = MainWindowService.BuildLastUpdatedToolTip(null, false);
        _footerSummaryText = BuildFooterText(0, 0, 0, false);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            string normalized = value ?? "";
            if (!SetField(ref _searchText, normalized)) return;
            OnPropertyChanged(nameof(SearchPlaceholderVisible));
            OnPropertyChanged(nameof(SearchClearVisible));
            OnPropertyChanged(nameof(HasActiveFilters));
            RebuildRows();
        }
    }

    public bool SearchPlaceholderVisible => string.IsNullOrEmpty(_searchText);
    public bool SearchClearVisible => !string.IsNullOrEmpty(_searchText);

    public string CountryCode
    {
        get => _countryCode;
        set => SetCountry(value);
    }

    public string CountrySearchText
    {
        get => _countrySearchText;
        set
        {
            if (!SetField(ref _countrySearchText, value ?? "")) return;
            _countryOptions = ServerPanelService.FilterCountryOptions(_allCountryOptions, _countrySearchText);
            OnPropertyChanged(nameof(CountryOptions));
        }
    }

    public bool CountryPickerOpen
    {
        get => _countryPickerOpen;
        private set
        {
            if (!SetField(ref _countryPickerOpen, value)) return;
            if (value)
            {
                _countrySearchText = "";
                OnPropertyChanged(nameof(CountrySearchText));
                _countryOptions = ServerPanelService.FilterCountryOptions(_allCountryOptions, "");
                OnPropertyChanged(nameof(CountryOptions));
            }
        }
    }

    public bool FilterMenuOpen
    {
        get => _filterMenuOpen;
        private set => SetField(ref _filterMenuOpen, value);
    }

    public ServerPanelStatusFilter StatusFilter => _statusFilter;
    public bool IsStatusAll => _statusFilter == ServerPanelStatusFilter.All;
    public bool IsStatusHealthy => _statusFilter == ServerPanelStatusFilter.Healthy;
    public bool IsStatusFailed => _statusFilter == ServerPanelStatusFilter.Failed;
    public bool IsStatusUntested => _statusFilter == ServerPanelStatusFilter.Untested;

    public bool IsFavoritesOnly => _favoritesOnly;
    public bool IsFastOnly => _fastOnly;
    public bool IsStreamOnly => _streamOnly;
    public bool IsRecentOnly => _recentOnly;
    public bool IsTop20Active => _top20LowLatency;
    public bool IsTreeView => _treeView;
    public bool IsAllChipActive => !_top20LowLatency && !_favoritesOnly && !_fastOnly && !_streamOnly && !_recentOnly;
    public bool IsFilterMenuActive => _statusFilter != ServerPanelStatusFilter.All || _fastOnly || _streamOnly || _recentOnly;
    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(_searchText) || _countryCode.Length > 0 ||
        _statusFilter != ServerPanelStatusFilter.All || _favoritesOnly || _fastOnly ||
        _streamOnly || _recentOnly || _top20LowLatency;

    public string FilterButtonText => IsFilterMenuActive ? "فیلتر فعال" : "فیلتر";
    public string Top20Label => MainLogic.Ltr("20") + " کم تاخیر";
    public string FastFilterLabel => "تاخیر زیر " + MainLogic.Ltr("250");
    public string SpeedSize5Label => MainLogic.Ltr("5");
    public string SpeedSize10Label => MainLogic.Ltr("10");
    public string SpeedSize15Label => MainLogic.Ltr("15");
    public string SpeedSize25Label => MainLogic.Ltr("25");
    public string SpeedUnitLabel => "مگابایت";
    public string CountryButtonText
    {
        get
        {
            var selected = _allCountryOptions.FirstOrDefault(o =>
                o.Code.Length > 0 && string.Equals(o.Code, _countryCode, StringComparison.OrdinalIgnoreCase));
            if (selected is null) return "همه کشورها";
            return selected.PersianName.Length > 0 ? selected.PersianName : selected.EnglishName;
        }
    }

    public bool CountryClearVisible => _countryCode.Length > 0;

    public IReadOnlyList<ServerPanelCountryOption> CountryOptions => _countryOptions;

    public ServerPanelSortMode SortMode => _sortMode;
    public bool SortDescending => _sortDescending;
    public bool IsSortName => _sortMode == ServerPanelSortMode.Name;
    public bool IsSortLatency => _sortMode == ServerPanelSortMode.Latency;
    public bool IsSortSpeed => _sortMode == ServerPanelSortMode.Speed;
    public string SortNameHeader => ServerPanelService.BuildSortHeader("سرور", IsSortName, _sortDescending);
    public string SortLatencyHeader => ServerPanelService.BuildSortHeader("تاخیر", IsSortLatency, _sortDescending);
    public string SortSpeedHeader => ServerPanelService.BuildSortHeader(MainLogic.Ltr("Mbps"), IsSortSpeed, _sortDescending);

    public IReadOnlyList<ServerPanelRow> Rows => _rows;
    public IReadOnlyList<ServerTarget> FilteredTargets => _filteredTargets;
    public bool HasRows => _rows.Count > 0;
    public bool EmptyStateVisible => _emptyStateVisible;
    public string EmptyStateText => _emptyStateText;
    public string FooterSummaryText => _footerSummaryText;
    public int VisibleServerCount { get; private set; }
    public int VisibleCountryCount { get; private set; }
    public int TotalCount => _targets.Count;
    public bool ShowTreeActions => _treeView;
    public bool ShowFlatHeader => !_treeView;
    public bool ShowCloseAllCountries => _treeView && _expandedCountries.Count > 0;
    public bool GroupSpeedVisible => !_treeView;
    public bool GroupSpeedEnabled => CanStartSpeedTest && _targets.Count > 0;

    public string LastUpdatedText => _lastUpdatedText;
    public string LastUpdatedToolTip => _lastUpdatedToolTip;
    public string ListNoteText => _listNoteText;
    public bool HasListNote => !string.IsNullOrEmpty(_listNoteText);
    public bool IsRefreshing => _isRefreshing;
    public string RefreshButtonText => _isRefreshing ? "در حال بروزرسانی…" : "بروزرسانی";
    public bool RefreshEnabled => !_isRefreshing;

    public string SelectedTargetKey => _selectedTargetKey;
    public string SelectionAnchorKey => _selectionAnchorKey;
    public string ConnectedTargetKey => _connectedTargetKey;
    public IReadOnlyList<string> SpeedSelectionKeys => _speedSelectionKeys;
    public bool HasSpeedSelection => _speedSelectionKeys.Count > 0;
    public bool IsLoggedIn => _loggedIn;

    public int HealthyCount => _healthCounts.Healthy;
    public int FailedCount => _healthCounts.Failed;
    public int TestedCount => _healthCounts.Tested;
    public int HealthTotalCount => _healthCounts.Total;
    public string HealthTestedText => "تست شده " + MainLogic.Ltr(_healthCounts.Tested.ToString(CultureInfo.InvariantCulture)) +
                                      " از " + MainLogic.Ltr(_healthCounts.Total.ToString(CultureInfo.InvariantCulture));
    public string HealthHealthyText => MainLogic.Ltr(_healthCounts.Healthy.ToString(CultureInfo.InvariantCulture)) + " سالم";
    public string HealthFailedText => MainLogic.Ltr(_healthCounts.Failed.ToString(CultureInfo.InvariantCulture)) + " خراب";
    public string HealthSummaryText => ServerPanelService.BuildHealthSummaryText(_healthCounts, _isHealthTesting);
    public bool IsHealthTesting => _isHealthTesting;
    public string HealthStatusText => _healthStatusText;
    public bool HasHealthStatus => !string.IsNullOrEmpty(_healthStatusText);
    public double HealthProgressPercent => _healthProgressPercent;
    public bool HealthDefaultEnabled => CanStartHealthTest;
    public bool HealthAllEnabled => IsHealthTesting || CanStartHealthTest;
    public string HealthAllButtonText => IsHealthTesting ? "توقف" : "تست همه";
    public bool HealthFilteredVisible => HasActiveFilters && VisibleServerCount > 0;
    public bool HealthFilteredEnabled => HealthFilteredVisible && CanStartHealthTest;
    public string HealthFilteredButtonText => "تست فیلترشده";
    public string HealthFilteredToolTip => "تست سرورهای فیلترشده فعلی (" +
                                          MainLogic.Ltr(VisibleServerCount.ToString(CultureInfo.InvariantCulture)) + " سرور)";

    public bool IsSpeedTesting => _isSpeedTesting;
    public string SpeedStatusText => _speedStatusText;
    public bool HasSpeedStatus => !string.IsNullOrEmpty(_speedStatusText);
    public double SpeedProgressPercent => _speedProgressPercent;
    public bool SpeedProgressVisible => IsSpeedTesting;
    public long SpeedDownloadBytes => _speedDownloadBytes;
    public bool IsSpeedSize5 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[0];
    public bool IsSpeedSize10 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[1];
    public bool IsSpeedSize15 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[2];
    public bool IsSpeedSize25 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[3];
    public bool SpeedSizeEnabled => !_isSpeedTesting;
    public bool CanStartSpeedTest => !_busy && !_isHealthTesting && !_isSpeedTesting;
    public bool CanStartHealthTest => !_busy && !_isHealthTesting && !_isSpeedTesting;
    public bool CanRunRowActions => !_busy && !_isHealthTesting && !_isSpeedTesting;

    public ICommand ClearSearchCommand => _clearSearchCommand;
    public ICommand ClearCountryCommand => _clearCountryCommand;
    public ICommand ToggleFilterMenuCommand => _toggleFilterMenuCommand;
    public ICommand ToggleAllCommand => _toggleAllCommand;
    public ICommand ToggleTop20Command => _toggleTop20Command;
    public ICommand ToggleFavoritesOnlyCommand => _toggleFavoritesOnlyCommand;
    public ICommand ToggleTreeViewCommand => _toggleTreeViewCommand;
    public ICommand ToggleFastCommand => _toggleFastCommand;
    public ICommand ToggleStreamCommand => _toggleStreamCommand;
    public ICommand ToggleRecentCommand => _toggleRecentCommand;
    public ICommand StatusAllCommand => _statusAllCommand;
    public ICommand StatusHealthyCommand => _statusHealthyCommand;
    public ICommand StatusFailedCommand => _statusFailedCommand;
    public ICommand StatusUntestedCommand => _statusUntestedCommand;
    public ICommand ClearFiltersCommand => _clearFiltersCommand;
    public ICommand SortNameCommand => _sortNameCommand;
    public ICommand SortLatencyCommand => _sortLatencyCommand;
    public ICommand SortSpeedCommand => _sortSpeedCommand;
    public ICommand CloseAllCountriesCommand => _closeAllCountriesCommand;
    public ICommand FlatViewCommand => _flatViewCommand;
    public ICommand ToggleCountryPickerCommand => _toggleCountryPickerCommand;
    public ICommand HealthDefaultCommand => _healthDefaultCommand;
    public ICommand HealthAllOrCancelCommand => _healthAllOrCancelCommand;
    public ICommand HealthFilteredCommand => _healthFilteredCommand;
    public ICommand SpeedCancelCommand => _speedCancelCommand;
    public ICommand GroupSpeedCommand => _groupSpeedCommand;
    public ICommand RefreshCommand => _refreshCommand;

    public void UpdateSource(
        IReadOnlyList<ServerTarget>? targets,
        IReadOnlyDictionary<string, string>? displayNames,
        IReadOnlyDictionary<string, ServerNaming.NameInfo>? nameInfos,
        IReadOnlyDictionary<string, ServerHealthRecord>? records,
        DateTimeOffset now)
    {
        _targets = targets?.Where(t => t is not null).ToList() ?? new List<ServerTarget>();
        _displayNames = displayNames is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : displayNames.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        _nameInfos = nameInfos is null
            ? new Dictionary<string, ServerNaming.NameInfo>(StringComparer.OrdinalIgnoreCase)
            : nameInfos.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        _records = records ?? new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
        _now = now;
        RebuildCountryOptions();
        RebuildRows();
    }

    public void UpdateHealth(IReadOnlyDictionary<string, ServerHealthRecord>? records, DateTimeOffset now)
    {
        _records = records ?? new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
        _now = now;
        RebuildRows();
    }

    public void RefreshTime(DateTimeOffset now)
    {
        if (now - _lastTimeSyncUtc < TimeSpan.FromSeconds(20)) return;
        _lastTimeSyncUtc = now;
        var next = ServerPanelService.CountHealth(_targets, _records, now);
        _now = now;
        if (next != _healthCounts) RebuildRows();
    }

    public void SetFavorites(IEnumerable<string>? favorites)
    {
        var next = favorites?.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList() ?? new List<string>();
        if (next.SequenceEqual(_favorites, StringComparer.OrdinalIgnoreCase)) return;
        _favorites = next;
        if (_favoritesOnly)
        {
            RebuildRows();
            return;
        }
        foreach (var row in _rows)
        {
            if (row.IsGroup || row.Target is null) continue;
            row.SetFavorite(MainLogic.IsFavoriteTarget(_favorites, row.Target));
        }
    }

    public void SetRecent(IEnumerable<string>? recent)
    {
        var next = recent?.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList() ?? new List<string>();
        if (next.SequenceEqual(_recent, StringComparer.OrdinalIgnoreCase)) return;
        _recent = next;
        if (_recentOnly) RebuildRows();
    }

    public void SetListMeta(DateTimeOffset? fetchedAtUtc, bool fromCache, string? note)
    {
        _listFetchedAtUtc = fetchedAtUtc;
        _listFromCache = fromCache;
        _listNoteText = note ?? "";
        _lastUpdatedText = MainWindowService.BuildLastUpdatedText(_listFetchedAtUtc, _listFromCache);
        _lastUpdatedToolTip = MainWindowService.BuildLastUpdatedToolTip(_listFetchedAtUtc, _listFromCache);
        OnPropertyChanged(nameof(LastUpdatedText));
        OnPropertyChanged(nameof(LastUpdatedToolTip));
        OnPropertyChanged(nameof(ListNoteText));
        OnPropertyChanged(nameof(HasListNote));
    }

    public void SetRefreshing(bool refreshing)
    {
        if (!SetField(ref _isRefreshing, refreshing)) return;
        OnPropertyChanged(nameof(RefreshButtonText));
        OnPropertyChanged(nameof(RefreshEnabled));
    }

    public void SyncLive(string? connectedKey, bool busy, bool loggedIn)
    {
        string nextConnected = connectedKey ?? "";
        if (!string.Equals(_connectedTargetKey, nextConnected, StringComparison.OrdinalIgnoreCase))
        {
            if (_rowByKey.TryGetValue(_connectedTargetKey, out var oldRow)) oldRow.IsConnected = false;
            _connectedTargetKey = nextConnected;
            if (_rowByKey.TryGetValue(_connectedTargetKey, out var newRow)) newRow.IsConnected = true;
        }
        bool testStateChanged = _busy != busy;
        _busy = busy;
        if (_loggedIn != loggedIn)
        {
            _loggedIn = loggedIn;
            OnPropertyChanged(nameof(IsLoggedIn));
        }
        if (testStateChanged)
        {
            RaiseTestStateProperties();
            UpdateRowActionState();
        }
    }

    public void SyncSelection(string? key)
    {
        string next = key ?? "";
        if (string.Equals(_selectedTargetKey, next, StringComparison.OrdinalIgnoreCase)) return;
        string old = _selectedTargetKey;
        _selectedTargetKey = next;
        UpdateSelectionRows(old, next);
        OnPropertyChanged(nameof(SelectedTargetKey));
    }

    public void SelectTarget(string key, bool clearSpeedSelection = true)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        if (clearSpeedSelection && !_isSpeedTesting) ClearSpeedSelectionInternal();
        _selectionAnchorKey = key;
        OnPropertyChanged(nameof(SelectionAnchorKey));
        SetActiveTarget(key);
    }

    public void SetSelectionAnchor(string key)
    {
        string next = (key ?? "").Trim();
        if (string.Equals(_selectionAnchorKey, next, StringComparison.OrdinalIgnoreCase)) return;
        _selectionAnchorKey = next;
        OnPropertyChanged(nameof(SelectionAnchorKey));
    }

    public void ClearSpeedSelection()
    {
        if (_isSpeedTesting) return;
        ClearSpeedSelectionInternal();
    }

    public void ToggleSpeedSelection(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || _isSpeedTesting) return;
        _selectionAnchorKey = key;
        OnPropertyChanged(nameof(SelectionAnchorKey));
        int idx = _speedSelectionKeys.FindIndex(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        bool nowSelected;
        if (idx >= 0)
        {
            _speedSelectionKeys.RemoveAt(idx);
            nowSelected = false;
        }
        else
        {
            _speedSelectionKeys.Add(key);
            nowSelected = true;
        }
        if (_rowByKey.TryGetValue(key, out var row)) row.IsSpeedSelected = nowSelected;
        OnPropertyChanged(nameof(HasSpeedSelection));
        if (string.IsNullOrEmpty(_selectedTargetKey) && nowSelected)
        {
            SelectTarget(key, clearSpeedSelection: false);
        }
    }

    public void SelectRangeTo(string key, bool addToExisting)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        var visibleKeys = VisibleServerKeys();
        int targetIndex = IndexOfKey(visibleKeys, key);
        if (targetIndex < 0) return;
        if (_isSpeedTesting)
        {
            _selectionAnchorKey = key;
            OnPropertyChanged(nameof(SelectionAnchorKey));
            SetActiveTarget(key);
            return;
        }
        int anchorIndex = IndexOfKey(visibleKeys, _selectionAnchorKey);
        if (anchorIndex < 0)
        {
            if (!addToExisting) ClearSpeedSelectionInternal();
            if (!_speedSelectionKeys.Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)))
            {
                _speedSelectionKeys.Add(key);
            }
            SyncSpeedSelectionRows();
            OnPropertyChanged(nameof(HasSpeedSelection));
            _selectionAnchorKey = key;
            OnPropertyChanged(nameof(SelectionAnchorKey));
            SetActiveTarget(key);
            return;
        }
        int start = Math.Min(anchorIndex, targetIndex);
        int end = Math.Max(anchorIndex, targetIndex);
        if (!addToExisting) ClearSpeedSelectionInternal();
        for (int i = start; i <= end; i++)
        {
            string rangeKey = visibleKeys[i];
            if (!_speedSelectionKeys.Any(k => string.Equals(k, rangeKey, StringComparison.OrdinalIgnoreCase)))
            {
                _speedSelectionKeys.Add(rangeKey);
            }
        }
        SyncSpeedSelectionRows();
        OnPropertyChanged(nameof(HasSpeedSelection));
        SetActiveTarget(key);
    }

    public void SelectAllFiltered()
    {
        if (_isSpeedTesting) return;
        var keys = _filteredTargets
            .Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Key))
            .Select(t => t.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (keys.Count == 0) return;
        ClearSpeedSelectionInternal();
        _speedSelectionKeys.AddRange(keys);
        SyncSpeedSelectionRows();
        OnPropertyChanged(nameof(HasSpeedSelection));
        if (string.IsNullOrEmpty(_selectedTargetKey) ||
            !keys.Any(k => string.Equals(k, _selectedTargetKey, StringComparison.OrdinalIgnoreCase)))
        {
            SetSelectionAnchor(keys[0]);
            SetActiveTarget(keys[0]);
        }
        else
        {
            SetSelectionAnchor(_selectedTargetKey);
        }
    }

    public void MoveActiveBy(int delta, bool extendRange = false, bool keepMultiSelection = false)
    {
        if (delta == 0) return;
        var visibleKeys = VisibleServerKeys();
        if (visibleKeys.Count == 0) return;
        int currentIndex = IndexOfKey(visibleKeys, _selectedTargetKey);
        int targetIndex = currentIndex < 0
            ? (delta > 0 ? 0 : visibleKeys.Count - 1)
            : Math.Clamp(currentIndex + delta, 0, visibleKeys.Count - 1);
        MoveActiveToIndex(visibleKeys, targetIndex, extendRange, keepMultiSelection);
    }

    public void MoveActiveToEdge(bool toEnd, bool extendRange = false)
    {
        var visibleKeys = VisibleServerKeys();
        if (visibleKeys.Count == 0) return;
        MoveActiveToIndex(visibleKeys, toEnd ? visibleKeys.Count - 1 : 0, extendRange, keepMultiSelection: false);
    }

    public void MoveActiveByPage(int direction, bool extendRange, int pageSize)
    {
        if (direction == 0) return;
        int step = Math.Max(1, pageSize);
        MoveActiveBy(direction > 0 ? step : -step, extendRange, keepMultiSelection: false);
    }

    public void ToggleActiveSpeedSelection()
    {
        if (_isSpeedTesting) return;
        var visibleKeys = VisibleServerKeys();
        if (visibleKeys.Count == 0) return;
        if (string.IsNullOrEmpty(_selectedTargetKey) || IndexOfKey(visibleKeys, _selectedTargetKey) < 0)
        {
            SetSelectionAnchor(visibleKeys[0]);
            SelectTarget(visibleKeys[0], clearSpeedSelection: false);
        }
        ToggleSpeedSelection(_selectedTargetKey);
    }

    public void ToggleCountry(string countryCode)
    {
        string code = ServerPanelService.NormalizeCountryCode(countryCode);
        if (code.Length == 0) return;
        if (!_expandedCountries.Add(code)) _expandedCountries.Remove(code);
        RebuildRows();
    }

    public void CloseAllCountries()
    {
        if (_expandedCountries.Count == 0) return;
        _expandedCountries.Clear();
        RebuildRows();
    }

    public void SetCountry(string? countryCode)
    {
        string code = ServerPanelService.NormalizeCountryCode(countryCode);
        if (code.Length > 0 && !_allCountryOptions.Any(o => string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase)))
        {
            code = "";
        }
        if (string.Equals(_countryCode, code, StringComparison.OrdinalIgnoreCase)) return;
        _countryCode = code;
        _countryPickerOpen = false;
        OnPropertyChanged(nameof(CountryCode));
        OnPropertyChanged(nameof(CountryButtonText));
        OnPropertyChanged(nameof(CountryClearVisible));
        OnPropertyChanged(nameof(CountryPickerOpen));
        _countrySearchText = "";
        OnPropertyChanged(nameof(CountrySearchText));
        _countryOptions = ServerPanelService.FilterCountryOptions(_allCountryOptions, "");
        OnPropertyChanged(nameof(CountryOptions));
        RebuildRows();
    }

    public void ClearCountry()
    {
        if (_countryCode.Length == 0) return;
        SetCountry("");
    }

    public void ToggleCountryPicker()
    {
        CountryPickerOpen = !_countryPickerOpen;
    }

    public void CloseCountryPicker()
    {
        CountryPickerOpen = false;
    }

    public void ToggleFilterMenu()
    {
        FilterMenuOpen = !_filterMenuOpen;
    }

    public void SetStatusFilter(ServerPanelStatusFilter status)
    {
        if (_statusFilter == status) return;
        _statusFilter = status;
        RebuildRows();
    }

    public void SetTreeView(bool tree)
    {
        if (_treeView == tree) return;
        _treeView = tree;
        if (_treeView && !string.IsNullOrEmpty(_selectedTargetKey) && TryFindTarget(_selectedTargetKey, out var selected))
        {
            string c = ServerPanelService.TargetCountryCode(selected);
            if (c.Length > 0) _expandedCountries.Add(c);
        }
        RebuildRows();
    }

    public void ToggleSort(ServerPanelSortMode mode)
    {
        if (_sortMode == mode)
        {
            _sortDescending = !_sortDescending;
        }
        else
        {
            _sortMode = mode;
            _sortDescending = ServerPanelService.DefaultSortDescending(mode);
        }
        RebuildRows();
    }

    public void SetSpeedSizeMb(long mb)
    {
        SetSpeedDownloadBytes(mb * 1_000_000L);
    }

    public void SetSpeedDownloadBytes(long bytes)
    {
        long normalized = SpeedTester.NormalizePresetBytes(bytes);
        if (_speedDownloadBytes == normalized) return;
        _speedDownloadBytes = normalized;
        OnPropertyChanged(nameof(SpeedDownloadBytes));
        OnPropertyChanged(nameof(IsSpeedSize5));
        OnPropertyChanged(nameof(IsSpeedSize10));
        OnPropertyChanged(nameof(IsSpeedSize15));
        OnPropertyChanged(nameof(IsSpeedSize25));
    }

    public void BeginHealthTest(string label, int targetCount)
    {
        _isHealthTesting = true;
        _healthProgressPercent = 0;
        _healthStatusText = MainWindowService.BuildHealthInitialText(label, targetCount);
        OnPropertyChanged(nameof(IsHealthTesting));
        OnPropertyChanged(nameof(HealthProgressPercent));
        OnPropertyChanged(nameof(HealthSummaryText));
        OnPropertyChanged(nameof(HealthAllButtonText));
        RaiseHealthStatusProperties();
        RaiseTestStateProperties();
        UpdateRowActionState();
    }

    public void UpdateHealthProgress(string label, HealthProgress progress)
    {
        if (progress is null) return;
        _healthProgressPercent = progress.Total > 0
            ? Math.Clamp(progress.Completed * 100.0 / progress.Total, 0, 100)
            : 0;
        _healthStatusText = MainWindowService.BuildHealthProgressText(label, progress);
        OnPropertyChanged(nameof(HealthProgressPercent));
        RaiseHealthStatusProperties();
    }

    public void SetHealthStatus(string? text)
    {
        _healthStatusText = text ?? "";
        RaiseHealthStatusProperties();
    }

    public void EndHealthTest(string? finalText)
    {
        _isHealthTesting = false;
        _healthProgressPercent = 0;
        _healthStatusText = finalText ?? "";
        OnPropertyChanged(nameof(IsHealthTesting));
        OnPropertyChanged(nameof(HealthProgressPercent));
        OnPropertyChanged(nameof(HealthSummaryText));
        OnPropertyChanged(nameof(HealthAllButtonText));
        RaiseHealthStatusProperties();
        RaiseTestStateProperties();
        UpdateRowActionState();
    }

    public void BeginSpeedTest(long bytesPerTarget)
    {
        _speedDownloadBytes = SpeedTester.NormalizePresetBytes(bytesPerTarget);
        _isSpeedTesting = true;
        _speedProgressPercent = 0;
        _speedStatusText = "در حال آماده سازی تست سرعت…";
        SetSpeedBusyTarget("");
        OnPropertyChanged(nameof(SpeedDownloadBytes));
        OnPropertyChanged(nameof(IsSpeedSize5));
        OnPropertyChanged(nameof(IsSpeedSize10));
        OnPropertyChanged(nameof(IsSpeedSize15));
        OnPropertyChanged(nameof(IsSpeedSize25));
        OnPropertyChanged(nameof(IsSpeedTesting));
        OnPropertyChanged(nameof(SpeedProgressVisible));
        OnPropertyChanged(nameof(SpeedProgressPercent));
        RaiseSpeedStatusProperties();
        RaiseTestStateProperties();
        UpdateRowActionState();
    }

    public void SetSpeedBusyTarget(string? key)
    {
        string next = key ?? "";
        if (string.Equals(_speedBusyKey, next, StringComparison.OrdinalIgnoreCase)) return;
        if (_speedBusyKey.Length > 0 && _rowByKey.TryGetValue(_speedBusyKey, out var oldRow)) oldRow.SetSpeedBusy(false);
        _speedBusyKey = next;
        if (_speedBusyKey.Length > 0 && _rowByKey.TryGetValue(_speedBusyKey, out var newRow)) newRow.SetSpeedBusy(true);
    }

    public void UpdateSpeedProgress(
        string targetLabel,
        int index,
        int count,
        long bytesPerTarget,
        SpeedTestProgress? progress)
    {
        var p = progress ?? new SpeedTestProgress();
        double baseBytes = (double)bytesPerTarget * index;
        double totalBytes = (double)bytesPerTarget * Math.Max(1, count);
        _speedProgressPercent = ServerPanelService.ComputeSpeedProgressPercent(baseBytes, p.BytesRead, bytesPerTarget, totalBytes);
        _speedStatusText = ServerPanelService.BuildSpeedProgressText(targetLabel, index, count, p);
        OnPropertyChanged(nameof(SpeedProgressPercent));
        RaiseSpeedStatusProperties();
    }

    public void SetSpeedStatus(string? text)
    {
        _speedStatusText = text ?? "";
        RaiseSpeedStatusProperties();
    }

    public void EndSpeedTest(string? finalStatus)
    {
        _isSpeedTesting = false;
        _speedProgressPercent = 0;
        SetSpeedBusyTarget("");
        _speedStatusText = finalStatus ?? "";
        OnPropertyChanged(nameof(IsSpeedTesting));
        OnPropertyChanged(nameof(SpeedProgressVisible));
        OnPropertyChanged(nameof(SpeedProgressPercent));
        RaiseSpeedStatusProperties();
        RaiseTestStateProperties();
        UpdateRowActionState();
    }

    public void SaveTo(UiSettings settings)
    {
        if (settings is null) return;
        settings.SearchText = _searchText;
        settings.SelectedCountryCode = _countryCode;
        settings.FavoritesOnly = _favoritesOnly;
        settings.SortMode = _sortMode == ServerPanelSortMode.Latency
            ? ServerSortMode.Latency.ToString()
            : _sortMode == ServerPanelSortMode.Speed
                ? ServerSortMode.Speed.ToString()
                : ServerSortMode.Default.ToString();
        settings.SortDescending = _sortDescending;
        settings.SpeedTestSizeBytes = _speedDownloadBytes;
    }

    private void ToggleAllChip()
    {
        _top20LowLatency = false;
        _favoritesOnly = false;
        _fastOnly = false;
        _streamOnly = false;
        _recentOnly = false;
        RebuildRows();
    }

    private void ToggleTop20()
    {
        bool next = !_top20LowLatency;
        _top20LowLatency = next;
        if (next)
        {
            _favoritesOnly = false;
            _fastOnly = false;
            _streamOnly = false;
            _recentOnly = false;
        }
        RebuildRows();
    }

    private void ToggleTreeView()
    {
        SetTreeView(!_treeView);
    }

    private void ClearFilters()
    {
        _searchText = "";
        _countryCode = "";
        _statusFilter = ServerPanelStatusFilter.All;
        _favoritesOnly = false;
        _fastOnly = false;
        _streamOnly = false;
        _recentOnly = false;
        _top20LowLatency = false;
        _countryPickerOpen = false;
        _countrySearchText = "";
        _countryOptions = ServerPanelService.FilterCountryOptions(_allCountryOptions, "");
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(SearchPlaceholderVisible));
        OnPropertyChanged(nameof(CountryCode));
        OnPropertyChanged(nameof(CountryButtonText));
        OnPropertyChanged(nameof(CountryClearVisible));
        OnPropertyChanged(nameof(CountryPickerOpen));
        OnPropertyChanged(nameof(CountrySearchText));
        OnPropertyChanged(nameof(CountryOptions));
        RebuildRows();
    }

    private void RebuildCountryOptions()
    {
        _allCountryOptions = ServerPanelService.BuildCountryOptions(_targets);
        string code = _countryCode;
        if (code.Length > 0 && !_allCountryOptions.Any(o => string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase)))
        {
            code = "";
        }
        bool changed = !string.Equals(code, _countryCode, StringComparison.OrdinalIgnoreCase);
        _countryCode = code;
        _countryOptions = ServerPanelService.FilterCountryOptions(_allCountryOptions, _countrySearchText);
        if (changed)
        {
            OnPropertyChanged(nameof(CountryCode));
            OnPropertyChanged(nameof(CountryClearVisible));
        }
        OnPropertyChanged(nameof(CountryButtonText));
        OnPropertyChanged(nameof(CountryOptions));
    }

    private void RebuildRows()
    {
        _healthCounts = ServerPanelService.CountHealth(_targets, _records, _now);
        var filtered = ServerPanelService.FilterTargets(
            _targets,
            _searchText,
            _countryCode,
            _statusFilter,
            _favoritesOnly,
            _fastOnly,
            _streamOnly,
            _recentOnly,
            _favorites,
            _recent,
            _records,
            _now);
        var sorted = ServerPanelService.SortTargets(
            filtered,
            _records,
            _nameInfos,
            _displayNames,
            _sortMode,
            _sortDescending,
            _top20LowLatency,
            _now);
        var rows = new List<ServerPanelRow>();
        var rowByKey = new Dictionary<string, ServerPanelRow>(StringComparer.OrdinalIgnoreCase);
        _filteredTargets = sorted;
        int visibleCountries = 0;
        if (_treeView)
        {
            var groups = sorted
                .GroupBy(ServerPanelService.TargetCountryCode, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => MainLogic.CountryEnglishName(g.Key), StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            visibleCountries = groups.Count;
            foreach (var group in groups)
            {
                string code = group.Key;
                var groupTargets = group.ToList();
                var counts = ServerPanelService.CountHealth(groupTargets, _records, _now);
                bool expanded = _expandedCountries.Contains(code);
                string english = MainLogic.CountryEnglishName(code);
                string persian = MainLogic.CountryDisplayName(code);
                var groupRow = new ServerPanelRow
                {
                    IsGroup = true,
                    CountryCode = code,
                    GroupEnglishName = MainLogic.Ltr(english),
                    GroupPersianName = persian,
                    IsExpanded = expanded,
                };
                groupRow.SetGroupCounts(counts.Healthy, groupTargets.Count);
                rows.Add(groupRow);
                if (!expanded) continue;
                foreach (var target in groupTargets)
                {
                    var row = BuildServerRow(target, isTreeServer: true);
                    rows.Add(row);
                    rowByKey[target.Key] = row;
                }
            }
        }
        else
        {
            foreach (var target in sorted)
            {
                var row = BuildServerRow(target, isTreeServer: false);
                rows.Add(row);
                rowByKey[target.Key] = row;
            }
        }
        _rows = rows;
        _rowByKey = rowByKey;
        VisibleServerCount = sorted.Count;
        VisibleCountryCount = visibleCountries;
        _emptyStateVisible = rows.Count == 0;
        _emptyStateText = _targets.Count == 0
            ? "فهرست سرورها خالی است؛ بروزرسانی را بزنید."
            : "سروری با این فیلترها پیدا نشد. فیلترها را پاک کنید.";

        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(FilteredTargets));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(EmptyStateVisible));
        OnPropertyChanged(nameof(EmptyStateText));
        OnPropertyChanged(nameof(FooterSummaryText));
        OnPropertyChanged(nameof(VisibleServerCount));
        OnPropertyChanged(nameof(VisibleCountryCount));
        OnPropertyChanged(nameof(TotalCount));
        RaiseFilterStateProperties();
        RaiseHealthProperties();
    }

    private ServerPanelRow BuildServerRow(ServerTarget target, bool isTreeServer)
    {
        string displayName = GetDisplayName(target);
        bool streaming = ServerNaming.IsStreaming(target.Region);
        string rowName = streaming ? ServerNaming.StripStreamingSuffix(displayName) : displayName;
        if (rowName.Length == 0) rowName = displayName;
        ServerHealthRecord? record = GetRecord(target.Key);
        var (latencyText, tone) = MiniHomeCardsService.DescribeLatency(record, _now);
        bool favorite = MainLogic.IsFavoriteTarget(_favorites, target);
        bool connected = !string.IsNullOrEmpty(_connectedTargetKey) &&
                         string.Equals(_connectedTargetKey, target.Key, StringComparison.OrdinalIgnoreCase);
        bool selected = !string.IsNullOrEmpty(_selectedTargetKey) &&
                        string.Equals(_selectedTargetKey, target.Key, StringComparison.OrdinalIgnoreCase);
        bool speedSelected = _speedSelectionKeys.Any(k => string.Equals(k, target.Key, StringComparison.OrdinalIgnoreCase));
        bool speedBusy = !string.IsNullOrEmpty(_speedBusyKey) &&
                         string.Equals(_speedBusyKey, target.Key, StringComparison.OrdinalIgnoreCase);
        string country = ServerPanelService.TargetCountryCode(target);
        string city = ServerNaming.CityName(target.Region).Trim();
        string lastTest = record is not null && record.TestedAtUtc > DateTimeOffset.MinValue
            ? "آخرین تست: " + MainLogic.FormatTestTime(record.TestedAtUtc)
            : "هنوز تست نشده";
        string toolTip = isTreeServer
            ? lastTest
            : "IP: " + MainLogic.Ltr(target.Server.Ip ?? "") + " — " + lastTest;
        var row = new ServerPanelRow
        {
            Target = target,
            IsTreeServer = isTreeServer,
            TargetKey = target.Key,
            CountryCode = country,
            DisplayName = MainLogic.Ltr(rowName),
            CountryPersianName = MainLogic.CountryDisplayName(country),
            CityText = city.Length > 0 ? MainLogic.Ltr(city) : "",
            HasCity = city.Length > 0,
            IpText = MainLogic.Ltr(target.Server.Ip ?? ""),
            IsStreamPlus = streaming,
            ToolTip = toolTip,
            IsFavorite = favorite,
            IsSelected = selected,
            IsConnected = connected,
            IsSpeedSelected = speedSelected,
            ActionsEnabled = CanRunRowActions,
        };
        row.SetLatency(latencyText, tone);
        row.SetSpeed(ServerPanelService.FormatSpeedValue(record), record?.SpeedTestedAtUtc);
        if (speedBusy) row.SetSpeedBusy(true);
        return row;
    }

    private void UpdateSelectionRows(string oldKey, string newKey)
    {
        if (!string.IsNullOrEmpty(oldKey) && _rowByKey.TryGetValue(oldKey, out var oldRow)) oldRow.IsSelected = false;
        if (!string.IsNullOrEmpty(newKey) && _rowByKey.TryGetValue(newKey, out var newRow)) newRow.IsSelected = true;
    }

    private void SetActiveTarget(string key)
    {
        string old = _selectedTargetKey;
        bool changed = SetField(ref _selectedTargetKey, key, nameof(SelectedTargetKey));
        if (changed) UpdateSelectionRows(old, key);
        if (changed && TryFindTarget(key, out var target)) TargetSelected?.Invoke(target);
    }

    private void MoveActiveToIndex(List<string> visibleKeys, int targetIndex, bool extendRange, bool keepMultiSelection)
    {
        if (targetIndex < 0 || targetIndex >= visibleKeys.Count) return;
        string newKey = visibleKeys[targetIndex];
        if (extendRange)
        {
            if (_isSpeedTesting)
            {
                SetSelectionAnchor(newKey);
                SetActiveTarget(newKey);
                return;
            }
            int anchorIndex = IndexOfKey(visibleKeys, _selectionAnchorKey);
            if (anchorIndex < 0)
            {
                int currentIndex = IndexOfKey(visibleKeys, _selectedTargetKey);
                anchorIndex = currentIndex >= 0 ? currentIndex : targetIndex;
                SetSelectionAnchor(visibleKeys[anchorIndex]);
            }
            ClearSpeedSelectionInternal();
            int start = Math.Min(anchorIndex, targetIndex);
            int end = Math.Max(anchorIndex, targetIndex);
            for (int i = start; i <= end; i++) _speedSelectionKeys.Add(visibleKeys[i]);
            SyncSpeedSelectionRows();
            OnPropertyChanged(nameof(HasSpeedSelection));
            SetActiveTarget(newKey);
            return;
        }
        if (keepMultiSelection)
        {
            SetSelectionAnchor(newKey);
            SetActiveTarget(newKey);
            return;
        }
        if (_isSpeedTesting)
        {
            SetSelectionAnchor(newKey);
            SetActiveTarget(newKey);
            return;
        }
        SelectTarget(newKey);
    }

    private List<string> VisibleServerKeys()
    {
        var keys = new List<string>();
        foreach (var row in _rows)
        {
            if (row.IsServer && !string.IsNullOrEmpty(row.TargetKey)) keys.Add(row.TargetKey);
        }
        return keys;
    }

    private static int IndexOfKey(IReadOnlyList<string> keys, string? key)
    {
        if (string.IsNullOrEmpty(key)) return -1;
        for (int i = 0; i < keys.Count; i++)
        {
            if (string.Equals(keys[i], key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private void SyncSpeedSelectionRows()
    {
        foreach (var row in _rows)
        {
            if (!row.IsServer) continue;
            row.IsSpeedSelected = _speedSelectionKeys.Any(k =>
                string.Equals(k, row.TargetKey, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void ClearSpeedSelectionInternal()
    {
        if (_speedSelectionKeys.Count == 0) return;
        foreach (var key in _speedSelectionKeys)
        {
            if (_rowByKey.TryGetValue(key, out var row)) row.IsSpeedSelected = false;
        }
        _speedSelectionKeys.Clear();
        OnPropertyChanged(nameof(HasSpeedSelection));
    }

    private void UpdateRowActionState()
    {
        bool enabled = CanRunRowActions;
        foreach (var row in _rows)
        {
            if (row.IsServer) row.ActionsEnabled = enabled;
        }
    }

    private string GetDisplayName(ServerTarget target)
    {
        if (_displayNames.TryGetValue(target.Key, out var name) && !string.IsNullOrWhiteSpace(name)) return name;
        return ServerNaming.SingleName(target);
    }

    private bool TryFindTarget(string key, out ServerTarget target)
    {
        foreach (var item in _targets)
        {
            if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                target = item;
                return true;
            }
        }
        target = new ServerTarget();
        return false;
    }

    private ServerHealthRecord? GetRecord(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        return _records.TryGetValue(key, out var record) ? record : null;
    }

    private static string BuildFooterText(int visibleServers, int totalServers, int visibleCountries, bool treeView)
    {
        if (treeView)
        {
            return "نمایش " + MainLogic.Ltr(visibleCountries.ToString(CultureInfo.InvariantCulture)) +
                   " کشور · " + MainLogic.Ltr(visibleServers.ToString(CultureInfo.InvariantCulture)) + " سرور";
        }
        return "نمایش " + MainLogic.Ltr(visibleServers.ToString(CultureInfo.InvariantCulture)) +
               " از " + MainLogic.Ltr(totalServers.ToString(CultureInfo.InvariantCulture)) + " سرور";
    }

    private void RaiseFilterStateProperties()
    {
        _footerSummaryText = BuildFooterText(VisibleServerCount, _targets.Count, VisibleCountryCount, _treeView);
        OnPropertyChanged(nameof(FooterSummaryText));
        OnPropertyChanged(nameof(SearchPlaceholderVisible));
        OnPropertyChanged(nameof(CountryButtonText));
        OnPropertyChanged(nameof(IsStatusAll));
        OnPropertyChanged(nameof(IsStatusHealthy));
        OnPropertyChanged(nameof(IsStatusFailed));
        OnPropertyChanged(nameof(IsStatusUntested));
        OnPropertyChanged(nameof(IsFavoritesOnly));
        OnPropertyChanged(nameof(IsFastOnly));
        OnPropertyChanged(nameof(IsStreamOnly));
        OnPropertyChanged(nameof(IsRecentOnly));
        OnPropertyChanged(nameof(IsTop20Active));
        OnPropertyChanged(nameof(IsTreeView));
        OnPropertyChanged(nameof(IsAllChipActive));
        OnPropertyChanged(nameof(IsFilterMenuActive));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(FilterButtonText));
        OnPropertyChanged(nameof(SearchClearVisible));
        OnPropertyChanged(nameof(IsSortName));
        OnPropertyChanged(nameof(IsSortLatency));
        OnPropertyChanged(nameof(IsSortSpeed));
        OnPropertyChanged(nameof(SortNameHeader));
        OnPropertyChanged(nameof(SortLatencyHeader));
        OnPropertyChanged(nameof(SortSpeedHeader));
        OnPropertyChanged(nameof(ShowTreeActions));
        OnPropertyChanged(nameof(ShowFlatHeader));
        OnPropertyChanged(nameof(ShowCloseAllCountries));
        OnPropertyChanged(nameof(GroupSpeedVisible));
        OnPropertyChanged(nameof(GroupSpeedEnabled));
        OnPropertyChanged(nameof(HealthFilteredVisible));
        OnPropertyChanged(nameof(HealthFilteredEnabled));
        OnPropertyChanged(nameof(HealthFilteredToolTip));
        OnPropertyChanged(nameof(HealthFilteredButtonText));
    }

    private void RaiseHealthProperties()
    {
        OnPropertyChanged(nameof(HealthyCount));
        OnPropertyChanged(nameof(FailedCount));
        OnPropertyChanged(nameof(TestedCount));
        OnPropertyChanged(nameof(HealthTotalCount));
        OnPropertyChanged(nameof(HealthTestedText));
        OnPropertyChanged(nameof(HealthHealthyText));
        OnPropertyChanged(nameof(HealthFailedText));
        OnPropertyChanged(nameof(HealthSummaryText));
        OnPropertyChanged(nameof(HealthProgressPercent));
        OnPropertyChanged(nameof(HealthStatusText));
        OnPropertyChanged(nameof(HasHealthStatus));
        OnPropertyChanged(nameof(HealthFilteredVisible));
        OnPropertyChanged(nameof(HealthFilteredEnabled));
        OnPropertyChanged(nameof(HealthFilteredToolTip));
    }

    private void RaiseHealthStatusProperties()
    {
        OnPropertyChanged(nameof(HealthStatusText));
        OnPropertyChanged(nameof(HasHealthStatus));
    }

    private void RaiseSpeedStatusProperties()
    {
        OnPropertyChanged(nameof(SpeedStatusText));
        OnPropertyChanged(nameof(HasSpeedStatus));
    }

    private void RaiseTestStateProperties()
    {
        OnPropertyChanged(nameof(CanStartHealthTest));
        OnPropertyChanged(nameof(CanStartSpeedTest));
        OnPropertyChanged(nameof(CanRunRowActions));
        OnPropertyChanged(nameof(HealthDefaultEnabled));
        OnPropertyChanged(nameof(HealthAllEnabled));
        OnPropertyChanged(nameof(HealthAllButtonText));
        OnPropertyChanged(nameof(GroupSpeedEnabled));
        OnPropertyChanged(nameof(SpeedSizeEnabled));
        OnPropertyChanged(nameof(HealthSummaryText));
        OnPropertyChanged(nameof(HealthTestedText));
        OnPropertyChanged(nameof(HealthHealthyText));
        OnPropertyChanged(nameof(HealthFailedText));
        OnPropertyChanged(nameof(HealthFilteredEnabled));
        OnPropertyChanged(nameof(HealthFilteredVisible));
        OnPropertyChanged(nameof(HealthFilteredToolTip));
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName ?? "");
        return true;
    }
}
