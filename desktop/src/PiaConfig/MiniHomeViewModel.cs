using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace PiaConfig;

public enum MiniConnectionState
{
    Disconnected,
    NotLoggedIn,
    Connecting,
    Disconnecting,
    Connected,
    Reconnecting,
    Error,
    IncompleteCleanup,
    Snoozed,
}

public sealed record MiniQuickTarget(
    bool Available,
    string DisplayName,
    string RegionId,
    string ServerIp,
    string Explanation,
    string Source);

public sealed record MiniServerCardSelection(
    ServerTarget? Target,
    string DisplayName,
    string Title,
    StatusTone TitleTone);

public sealed record MiniHomeUpdate(
    QuickStatus Status,
    bool StatusReadFailed,
    bool LoggedIn,
    bool Busy,
    bool BusyConnecting,
    bool Reconnecting,
    bool CleanupRetryPending,
    bool CancelRequested,
    int LastConnectCode,
    string LastError,
    string ConnectingTargetName,
    MiniQuickTarget QuickTarget,
    string ConnectedDisplayName,
    DateTimeOffset NowUtc,
    bool SessionExpired = false,
    DateTimeOffset? SnoozeUntilUtc = null,
    bool SnoozeFeatureEnabled = false);

/// <summary>
/// Picks the quick-connect target for Mini Home: the last connected server when it is still in
/// the list, otherwise the server with the lowest latency from existing health results, otherwise
/// none with an explanation.
/// </summary>
public static class MiniHomeService
{
    public static MiniQuickTarget SelectQuickTarget(
        IEnumerable<ServerTarget>? targets,
        IReadOnlyDictionary<string, ServerHealthRecord>? healthRecords,
        UiSettings? settings,
        IReadOnlyDictionary<string, string>? displayNames = null)
    {
        var list = targets?.Where(t => t is not null).ToList() ?? new List<ServerTarget>();
        if (list.Count == 0)
        {
            return new MiniQuickTarget(false, "", "", "",
                "فهرست سرورها هنوز آماده نیست؛ کمی بعد دوباره تلاش کنید یا از پنل فهرست را بروزرسانی کنید.",
                "none");
        }
        var names = displayNames ?? ServerNaming.BuildNames(list);
        string NameOf(ServerTarget target)
        {
            return names.TryGetValue(target.Key, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : ServerNaming.SingleName(target);
        }

        var current = settings ?? new UiSettings();
        var lastRegion = !string.IsNullOrWhiteSpace(current.LastServerRegion)
            ? current.LastServerRegion
            : current.LastRegion;
        var last = MainLogic.ResolveLastConnectedTarget(list, lastRegion, current.LastServerIp, current.LastServerCn);
        if (last is not null)
        {
            return new MiniQuickTarget(true, NameOf(last), last.RegionId, last.Server.Ip, "", "last");
        }

        if (healthRecords is not null && healthRecords.Count > 0)
        {
            ServerTarget? best = null;
            long bestLatency = long.MaxValue;
            string bestName = "";
            foreach (var target in list)
            {
                if (!healthRecords.TryGetValue(target.Key, out var record) || record is null) continue;
                if (!record.Healthy || record.LatencyMs <= 0) continue;
                string name = NameOf(target);
                if (best is null || record.LatencyMs < bestLatency ||
                    (record.LatencyMs == bestLatency && string.CompareOrdinal(name, bestName) < 0))
                {
                    best = target;
                    bestLatency = record.LatencyMs;
                    bestName = name;
                }
            }
            if (best is not null)
            {
                return new MiniQuickTarget(true, bestName, best.RegionId, best.Server.Ip, "", "fastest");
            }
        }

        return new MiniQuickTarget(false, "", "", "",
            "هنوز نتیجه تست سروری ثبت نشده و سرور قبلی هم موجود نیست؛ از پنل یک سرور انتخاب کنید.",
            "none");
    }

    /// <summary>Region and server IP the Power button connects to for the current state and quick target.</summary>
    public static (string RegionId, string ServerIp) SelectPowerTarget(
        MiniConnectionState state,
        MiniQuickTarget? quick,
        ServerTarget? lastAttempt)
    {
        if (state == MiniConnectionState.Error && lastAttempt is not null &&
            !string.IsNullOrWhiteSpace(lastAttempt.RegionId))
        {
            return (lastAttempt.RegionId, lastAttempt.Server.Ip ?? "");
        }
        if (quick is not null && quick.Available && !string.IsNullOrWhiteSpace(quick.RegionId))
        {
            return (quick.RegionId, quick.ServerIp ?? "");
        }
        return ("", "");
    }

    /// <summary>
    /// Picks the server shown in the cards server card. The card always follows the server the
    /// Power button works with, independent of the row selected in the server list.
    /// </summary>
    public static MiniServerCardSelection SelectServerCard(
        MiniConnectionState state,
        QuickStatus? status,
        IEnumerable<ServerTarget>? targets,
        IReadOnlyDictionary<string, ServerHealthRecord>? healthRecords,
        UiSettings? settings,
        IReadOnlyDictionary<string, string>? displayNames = null,
        ServerTarget? lastAttempt = null,
        ServerTarget? previous = null,
        string connectingRegion = "",
        string connectingIp = "")
    {
        var list = targets?.Where(t => t is not null).ToList() ?? new List<ServerTarget>();
        var names = displayNames ?? ServerNaming.BuildNames(list);
        string NameOf(ServerTarget target)
        {
            if (names.TryGetValue(target.Key, out var name) && !string.IsNullOrWhiteSpace(name)) return name;
            string resolved = ServerNaming.ResolveDisplayName(target.RegionId, target.Server.Ip, target.Server.Cn);
            if (resolved.Length > 0) return resolved;
            string single = ServerNaming.SingleName(target);
            if (!string.IsNullOrWhiteSpace(single)) return single;
            return ServerNaming.ResolveCountryName(target.RegionId);
        }

        static ServerTarget? Match(List<ServerTarget> all, string? region, string? ip, string? cn, bool fallbackToRegion)
        {
            string regionId = (region ?? "").Trim();
            if (regionId.Length == 0) return null;
            var inRegion = all
                .Where(t => string.Equals(t.RegionId, regionId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (inRegion.Count == 0) return null;
            string ipValue = (ip ?? "").Trim();
            bool hasIp = ipValue.Length > 0;
            if (hasIp)
            {
                var byIp = inRegion.FirstOrDefault(t =>
                    string.Equals(t.Server.Ip, ipValue, StringComparison.OrdinalIgnoreCase));
                if (byIp is not null) return byIp;
            }
            string cnValue = (cn ?? "").Trim();
            bool hasCn = cnValue.Length > 0;
            if (hasCn)
            {
                var byCn = inRegion.FirstOrDefault(t =>
                    string.Equals(t.Server.Cn, cnValue, StringComparison.OrdinalIgnoreCase));
                if (byCn is not null) return byCn;
            }
            if (!fallbackToRegion && (hasIp || hasCn)) return null;
            return inRegion[0];
        }

        static ServerTarget Synthetic(string region, string ip, string cn)
        {
            return new ServerTarget
            {
                Region = new RegionInfo
                {
                    Id = region,
                    Name = region,
                    Country = MainLogic.CountryCodeForRegionId(region),
                },
                Server = new ServerEntry(ip ?? "", cn ?? "", 1338),
            };
        }

        ServerTarget? Revalidate(ServerTarget? candidate)
        {
            if (candidate is null) return null;
            return Match(list, candidate.RegionId, candidate.Server.Ip, candidate.Server.Cn, fallbackToRegion: false) ?? candidate;
        }

        ServerTarget? StatusTarget(bool requireConnected)
        {
            if (status is null) return null;
            if (requireConnected && !status.Connected) return null;
            string region = (status.Region ?? "").Trim();
            if (region.Length == 0) return null;
            bool hasIdentity = !string.IsNullOrWhiteSpace(status.ServerIp) ||
                               !string.IsNullOrWhiteSpace(status.ServerCn);
            var match = Match(list, region, status.ServerIp, status.ServerCn, fallbackToRegion: !hasIdentity);
            if (match is not null) return match;
            if (!requireConnected && !hasIdentity) return null;
            return Synthetic(region, status.ServerIp ?? "", status.ServerCn ?? "");
        }

        ServerTarget? ConnectingTarget()
        {
            string region = (connectingRegion ?? "").Trim();
            if (region.Length == 0) return null;
            string ipValue = (connectingIp ?? "").Trim();
            return Match(list, region, ipValue, "", fallbackToRegion: ipValue.Length == 0) ??
                   Synthetic(region, ipValue, "");
        }

        var quick = SelectQuickTarget(list, healthRecords, settings, names);
        ServerTarget? quickTarget = null;
        if (quick.Available && !string.IsNullOrWhiteSpace(quick.RegionId))
        {
            string ipValue = (quick.ServerIp ?? "").Trim();
            quickTarget = Match(list, quick.RegionId, ipValue, "", fallbackToRegion: ipValue.Length == 0) ??
                          Synthetic(quick.RegionId, ipValue, "");
        }

        var connected = StatusTarget(requireConnected: true);
        ServerTarget? selected = state switch
        {
            MiniConnectionState.Connected => connected,
            MiniConnectionState.Connecting => ConnectingTarget() ?? Revalidate(lastAttempt) ?? Revalidate(previous) ?? quickTarget,
            MiniConnectionState.Reconnecting => ConnectingTarget() ?? Revalidate(lastAttempt) ?? StatusTarget(false) ?? Revalidate(previous) ?? quickTarget,
            MiniConnectionState.Disconnecting => connected ?? StatusTarget(false) ?? Revalidate(previous) ?? quickTarget,
            MiniConnectionState.Error => Revalidate(lastAttempt) ?? quickTarget,
            _ => quickTarget,
        };
        var header = MiniHomeCardsService.ServerCardHeader(state, selected is not null);
        return new MiniServerCardSelection(
            selected,
            selected is null ? "" : NameOf(selected),
            header.Title,
            header.Tone);
    }
}

public sealed class MiniRelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public MiniRelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter)) _execute();
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// View model for the Mini Home window. It has no WPF or I/O dependencies so every
/// state, text, colour tone, button state, timer and command path can be unit tested.
/// </summary>
public sealed class MiniHomeViewModel : INotifyPropertyChanged
{
    private readonly Func<Task>? _connect;
    private readonly Func<Task>? _cancelConnect;
    private readonly Func<Task>? _disconnect;
    private readonly Action? _openLogin;
    private readonly MiniRelayCommand _powerCommand;
    private readonly MiniRelayCommand _primaryActionCommand;
    private readonly MiniRelayCommand _panelCommand;
    private readonly MiniRelayCommand _toggleCardsCommand;
    private readonly MiniRelayCommand _openServersPanelCommand;
    private readonly MiniRelayCommand _goToAccountCommand;

    private DateTimeOffset? _connectedSinceUtc;
    private MiniConnectionState _state = MiniConnectionState.Disconnected;
    private StatusTone _tone = StatusTone.Muted;
    private string _statusText = "قطع";
    private string _serverText = "";
    private string _hintText = "";
    private string _timerText = "";
    private bool _showTimer;
    private bool _showPrimaryAction = true;
    private string _primaryActionText = "اتصال سریع به سریع ترین";
    private bool _primaryActionEnabled;
    private string _primaryActionToolTip = "";
    private bool _showSnooze;
    private bool _powerEnabled;
    private string _powerToolTip = "اتصال";
    private bool _isSpinning;
    private bool _cardsExpanded;
    private bool _panelOpen;
    private bool _showCards;
    private bool _serverCardVisible = true;
    private bool _showGoToAccount;
    private bool _maximizeEnabled;
    private string _toggleCardsToolTip = "نمایش کارت ها";
    private string _panelToolTip = "پنل: سرورها، حساب، تنظیمات و رویدادها";
    private MiniPanelTab _activePanelTab = MiniPanelTab.Servers;
    private MiniSelectedServer _selectedServer = new(false, "", "", "—", StatusTone.Muted, false, false,
        "سروری برای اتصال موجود نیست.", "سروری انتخاب نشده");
    private IReadOnlyList<MiniServerTile> _recentServers = Array.Empty<MiniServerTile>();
    private IReadOnlyList<MiniServerTile> _favoriteServers = Array.Empty<MiniServerTile>();
    private IReadOnlyList<MiniFavoriteSlot> _favoriteSlots = MiniHomeCardsService.BuildEmptyFavoriteSlots();
    private string _publicIpText = "—";
    private string _vpnIpText = "—";
    private string _downloadText = "—";
    private string _uploadText = "—";
    private string _downloadSpeedText = "—";
    private string _uploadSpeedText = "—";
    private string _speedSummaryText = MainLogic.Ltr("↓ 0.00 · ↑ 0.00 MB/s");
    private bool _snoozeVisible = true;
    private bool _snoozeFeatureEnabled;
    private IReadOnlyList<double> _trafficSamples = new double[MiniHomeCardsService.TrafficSampleCount];
    private bool _ipv6Blocked;
    private bool _dnsFromTunnel;
    private string _protectionToolTip = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string AppTitle => "PiaConfig";
    public string VersionText { get; }

    public MiniConnectionState State
    {
        get => _state;
        private set => SetField(ref _state, value);
    }

    public StatusTone Tone
    {
        get => _tone;
        private set => SetField(ref _tone, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public string ServerText
    {
        get => _serverText;
        private set => SetField(ref _serverText, value);
    }

    public string HintText
    {
        get => _hintText;
        private set => SetField(ref _hintText, value);
    }

    public string TimerText
    {
        get => _timerText;
        private set => SetField(ref _timerText, value);
    }

    public bool ShowTimer
    {
        get => _showTimer;
        private set => SetField(ref _showTimer, value);
    }

    public bool ShowPrimaryAction
    {
        get => _showPrimaryAction;
        private set => SetField(ref _showPrimaryAction, value);
    }

    public string PrimaryActionText
    {
        get => _primaryActionText;
        private set => SetField(ref _primaryActionText, value);
    }

    public bool PrimaryActionEnabled
    {
        get => _primaryActionEnabled;
        private set => SetField(ref _primaryActionEnabled, value);
    }

    public string PrimaryActionToolTip
    {
        get => _primaryActionToolTip;
        private set => SetField(ref _primaryActionToolTip, value);
    }

    public bool ShowSnooze => _showSnooze && _snoozeVisible;

    public bool SnoozeEnabled => _state == MiniConnectionState.Connected && _snoozeFeatureEnabled;
    public string SnoozeToolTip => !_snoozeFeatureEnabled
        ? "برای فعال شدن توقف موقت، آن را در تنظیمات » اتصال روشن کنید."
        : (_state == MiniConnectionState.Connected
            ? "توقف موقت اتصال و وصل خودکار پس از مدت انتخاب شده"
            : "برای توقف موقت باید متصل باشید.");

    public bool PowerEnabled
    {
        get => _powerEnabled;
        private set => SetField(ref _powerEnabled, value);
    }

    public string PowerToolTip
    {
        get => _powerToolTip;
        private set => SetField(ref _powerToolTip, value);
    }

    public bool IsSpinning
    {
        get => _isSpinning;
        private set => SetField(ref _isSpinning, value);
    }

    public ICommand PowerCommand => _powerCommand;
    public ICommand PrimaryActionCommand => _primaryActionCommand;
    public ICommand PanelCommand => _panelCommand;
    public ICommand ToggleCardsCommand => _toggleCardsCommand;
    public ICommand TogglePanelCommand => _panelCommand;
    public ICommand OpenServersPanelCommand => _openServersPanelCommand;
    public ICommand GoToAccountCommand => _goToAccountCommand;

    public bool CardsExpanded => _cardsExpanded;
    public bool PanelOpen => _panelOpen;
    public bool ShowCards => _showCards;
    public bool ShowHeroServerName => !ShowCards || !_serverCardVisible;
    public bool ShowGoToAccount
    {
        get => _showGoToAccount;
        private set => SetField(ref _showGoToAccount, value);
    }
    public string GoToAccountText => "رفتن به حساب";
    public string GoToAccountToolTip => "رفتن به صفحه حساب برای بروزرسانی اعتبار نشست";
    public bool MaximizeEnabled => _maximizeEnabled;
    public string ToggleCardsToolTip => _toggleCardsToolTip;
    public string PanelToolTip => _panelToolTip;
    public MiniPanelTab ActivePanelTab => _activePanelTab;
    public bool IsServersTab => _activePanelTab == MiniPanelTab.Servers;
    public bool IsAccountTab => _activePanelTab == MiniPanelTab.Account;
    public bool IsSettingsTab => _activePanelTab == MiniPanelTab.Settings;
    public bool IsEventsTab => _activePanelTab == MiniPanelTab.Events;

    public MiniSelectedServer SelectedServer
    {
        get => _selectedServer;
        private set => SetField(ref _selectedServer, value);
    }

    public IReadOnlyList<MiniServerTile> RecentServers
    {
        get => _recentServers;
        private set => SetField(ref _recentServers, value);
    }

    public IReadOnlyList<MiniServerTile> FavoriteServers
    {
        get => _favoriteServers;
        private set => SetField(ref _favoriteServers, value);
    }

    public IReadOnlyList<MiniFavoriteSlot> FavoriteSlots
    {
        get => _favoriteSlots;
        private set => SetField(ref _favoriteSlots, value);
    }

    public bool HasRecentServers => _recentServers.Count > 0;
    public bool HasFavoriteServers => _favoriteServers.Count > 0 || _favoriteSlots.Any(s => !s.IsEmpty);

    public string PublicIpText
    {
        get => _publicIpText;
        private set => SetField(ref _publicIpText, value);
    }

    public string VpnIpText
    {
        get => _vpnIpText;
        private set => SetField(ref _vpnIpText, value);
    }

    public string DownloadSpeedText
    {
        get => _downloadSpeedText;
        private set => SetField(ref _downloadSpeedText, value);
    }

    public string UploadSpeedText
    {
        get => _uploadSpeedText;
        private set => SetField(ref _uploadSpeedText, value);
    }

    public void SetSnoozeVisible(bool visible)
    {
        if (_snoozeVisible == visible) return;
        _snoozeVisible = visible;
        OnPropertyChanged(nameof(ShowSnooze));
    }

    public void SetServerCardVisible(bool visible)
    {
        if (_serverCardVisible == visible) return;
        _serverCardVisible = visible;
        OnPropertyChanged(nameof(ShowHeroServerName));
    }

    public string DownloadText
    {
        get => _downloadText;
        private set => SetField(ref _downloadText, value);
    }

    public string UploadText
    {
        get => _uploadText;
        private set => SetField(ref _uploadText, value);
    }

    public string SpeedSummaryText
    {
        get => _speedSummaryText;
        private set => SetField(ref _speedSummaryText, value);
    }

    public IReadOnlyList<double> TrafficSamples
    {
        get => _trafficSamples;
        private set => SetField(ref _trafficSamples, value);
    }

    public bool Ipv6Blocked
    {
        get => _ipv6Blocked;
        private set => SetField(ref _ipv6Blocked, value);
    }

    public bool DnsFromTunnel
    {
        get => _dnsFromTunnel;
        private set => SetField(ref _dnsFromTunnel, value);
    }

    public string ProtectionToolTip
    {
        get => _protectionToolTip;
        private set => SetField(ref _protectionToolTip, value);
    }

    public string KillSwitchLabel => MainLogic.Ltr("Kill-switch");
    public string Ipv6Label => MainLogic.Ltr("IPv6");
    public string DnsLabel => MainLogic.Ltr("DNS");
    public string BypassLabel => MainLogic.Ltr("Bypass");
    public string KillSwitchText => "خاموش";
    public string BypassText => "به زودی";
    public string Ipv6Text => _ipv6Blocked ? "مسدود" : "—";
    public string DnsText => _dnsFromTunnel ? "از تونل" : "—";
    public string StreamPlusText => MainLogic.Ltr("Stream+");
    public string SelectedFavoriteToolTip => _selectedServer.IsFavorite ? "حذف از علاقه مندی ها" : "افزودن به علاقه مندی ها";
    public bool SelectedServerAvailable => _selectedServer.Available;

    public MiniHomeViewModel(
        string version,
        Func<Task>? connect = null,
        Func<Task>? cancelConnect = null,
        Func<Task>? disconnect = null,
        Action? openPanel = null,
        Action? openLogin = null,
        bool cardsExpanded = false)
    {
        VersionText = "نسخه " + MainLogic.Ltr(version ?? "");
        _connect = connect;
        _cancelConnect = cancelConnect;
        _disconnect = disconnect;
        _openLogin = openLogin ?? openPanel;
        _cardsExpanded = cardsExpanded;
        _panelOpen = false;
        _showCards = cardsExpanded;
        _maximizeEnabled = cardsExpanded;
        _toggleCardsToolTip = cardsExpanded ? "بستن کارت ها و برگشت به Mini Home" : "نمایش کارت ها";
        _powerCommand = new MiniRelayCommand(ExecutePower, () => PowerEnabled);
        _primaryActionCommand = new MiniRelayCommand(ExecutePrimary, () => ShowPrimaryAction && PrimaryActionEnabled);
        _panelCommand = new MiniRelayCommand(TogglePanel);
        _toggleCardsCommand = new MiniRelayCommand(ToggleCards);
        _openServersPanelCommand = new MiniRelayCommand(() => SelectPanelTab(MiniPanelTab.Servers));
        _goToAccountCommand = new MiniRelayCommand(() => _openLogin?.Invoke(), () => ShowGoToAccount);
    }

    private void ToggleCards()
    {
        bool wasMini = !_cardsExpanded && !_panelOpen;
        SetField(ref _panelOpen, false, nameof(PanelOpen));
        SetField(ref _cardsExpanded, wasMini, nameof(CardsExpanded));
        UpdateShellState();
    }

    private void TogglePanel()
    {
        SetField(ref _panelOpen, !_panelOpen, nameof(PanelOpen));
        UpdateShellState();
    }

    public void SelectPanelTab(MiniPanelTab tab)
    {
        if (SetField(ref _activePanelTab, tab, nameof(ActivePanelTab)))
        {
            OnPropertyChanged(nameof(IsServersTab));
            OnPropertyChanged(nameof(IsAccountTab));
            OnPropertyChanged(nameof(IsSettingsTab));
            OnPropertyChanged(nameof(IsEventsTab));
        }
        SetField(ref _panelOpen, true, nameof(PanelOpen));
        UpdateShellState();
    }

    private void UpdateShellState()
    {
        bool cards = _cardsExpanded || _panelOpen;
        SetField(ref _showCards, cards, nameof(ShowCards));
        OnPropertyChanged(nameof(ShowHeroServerName));
        SetField(ref _maximizeEnabled, cards, nameof(MaximizeEnabled));
        string tip = cards ? "بستن کارت ها و برگشت به Mini Home" : "نمایش کارت ها";
        SetField(ref _toggleCardsToolTip, tip, nameof(ToggleCardsToolTip));
        string panelTip = _panelOpen ? "بستن پنل" : "پنل: سرورها، حساب، تنظیمات و رویدادها";
        SetField(ref _panelToolTip, panelTip, nameof(PanelToolTip));
        _toggleCardsCommand.RaiseCanExecuteChanged();
        _panelCommand.RaiseCanExecuteChanged();
        _openServersPanelCommand.RaiseCanExecuteChanged();
    }

    public void UpdateCards(MiniCardsUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        bool oldHasRecent = HasRecentServers;
        bool oldHasFavorite = HasFavoriteServers;

        var selected = update.Selected ?? new MiniSelectedServer(false, "", "", "—", StatusTone.Muted, false, false,
            "سروری برای اتصال موجود نیست.", "سروری انتخاب نشده");
        if (!Equals(_selectedServer, selected))
        {
            _selectedServer = selected;
            OnPropertyChanged(nameof(SelectedServer));
            OnPropertyChanged(nameof(SelectedFavoriteToolTip));
            OnPropertyChanged(nameof(SelectedServerAvailable));
        }

        var recent = update.RecentServers?.ToList() ?? new List<MiniServerTile>();
        if (!_recentServers.SequenceEqual(recent))
        {
            _recentServers = recent;
            OnPropertyChanged(nameof(RecentServers));
        }
        var favorite = update.FavoriteServers?.ToList() ?? new List<MiniServerTile>();
        if (!_favoriteServers.SequenceEqual(favorite))
        {
            _favoriteServers = favorite;
            OnPropertyChanged(nameof(FavoriteServers));
        }
        var favoriteSlots = update.FavoriteSlots is not null
            ? MiniHomeCardsService.NormalizeFavoriteSlots(update.FavoriteSlots)
            : MiniHomeCardsService.FavoriteSlotsFromTiles(favorite);
        if (!_favoriteSlots.SequenceEqual(favoriteSlots))
        {
            _favoriteSlots = favoriteSlots;
            OnPropertyChanged(nameof(FavoriteSlots));
        }
        if (oldHasRecent != HasRecentServers) OnPropertyChanged(nameof(HasRecentServers));
        if (oldHasFavorite != HasFavoriteServers) OnPropertyChanged(nameof(HasFavoriteServers));

        PublicIpText = string.IsNullOrWhiteSpace(update.PublicIp) ? "—" : MainLogic.Ltr(update.PublicIp.Trim());
        VpnIpText = string.IsNullOrWhiteSpace(update.VpnIp) ? "—" : MainLogic.Ltr(update.VpnIp.Trim());
        bool connected = update.Connected;
        DownloadText = connected ? MainLogic.Ltr(MainLogic.FormatBytes(update.RxBytes)) : "—";
        UploadText = connected ? MainLogic.Ltr(MainLogic.FormatBytes(update.TxBytes)) : "—";
        string dlSpeed = Math.Max(0, update.DownloadSpeedMbps).ToString("0.00", CultureInfo.InvariantCulture);
        string upSpeed = Math.Max(0, update.UploadSpeedMbps).ToString("0.00", CultureInfo.InvariantCulture);
        DownloadSpeedText = connected ? MainLogic.Ltr(dlSpeed) : "—";
        UploadSpeedText = connected ? MainLogic.Ltr(upSpeed) : "—";
        SpeedSummaryText = MainLogic.Ltr("↓ " + dlSpeed + " · ↑ " + upSpeed + " MB/s");
        var samples = update.TrafficSamples?
            .Select(v => double.IsFinite(v) && v > 0 ? v : 0)
            .ToArray() ?? Array.Empty<double>();
        if (samples.Length == 0)
        {
            samples = new double[MiniHomeCardsService.TrafficSampleCount];
        }
        else if (samples.Length > MiniHomeCardsService.TrafficSampleCount)
        {
            samples = samples.Skip(samples.Length - MiniHomeCardsService.TrafficSampleCount).ToArray();
        }
        if (!_trafficSamples.SequenceEqual(samples))
        {
            _trafficSamples = samples;
            OnPropertyChanged(nameof(TrafficSamples));
        }
        if (SetField(ref _ipv6Blocked, update.Ipv6Blocked, nameof(Ipv6Blocked)))
        {
            OnPropertyChanged(nameof(Ipv6Text));
        }
        if (SetField(ref _dnsFromTunnel, update.DnsFromTunnel, nameof(DnsFromTunnel)))
        {
            OnPropertyChanged(nameof(DnsText));
        }
        ProtectionToolTip = update.ProtectionToolTip ?? "";
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public void Update(MiniHomeUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        var status = update.Status ?? new QuickStatus();
        bool connected = !update.StatusReadFailed && status.Connected;

        MiniConnectionState state;
        if (update.StatusReadFailed) state = MiniConnectionState.Error;
        else if (update.CleanupRetryPending) state = MiniConnectionState.IncompleteCleanup;
        else if (update.Reconnecting) state = MiniConnectionState.Reconnecting;
        else if (update.Busy && update.BusyConnecting) state = MiniConnectionState.Connecting;
        else if (update.Busy) state = MiniConnectionState.Disconnecting;
        else if (connected) state = MiniConnectionState.Connected;
        else if (TrayLogic.NeedsDisconnectPrompt(status)) state = MiniConnectionState.IncompleteCleanup;
        else if (!update.LoggedIn) state = MiniConnectionState.NotLoggedIn;
        else if (update.LastConnectCode != 0 && update.LastConnectCode != 2 && !string.IsNullOrWhiteSpace(update.LastError))
            state = MiniConnectionState.Error;
        else state = MiniConnectionState.Disconnected;
        DateTimeOffset? snoozeUntil = update.SnoozeUntilUtc;
        bool snoozeActive = AutomationLogic.IsSnoozeActive(snoozeUntil, update.NowUtc);
        if (state == MiniConnectionState.Disconnected && snoozeActive && snoozeUntil.HasValue)
        {
            state = MiniConnectionState.Snoozed;
        }

        StatusTone tone = state switch
        {
            MiniConnectionState.Connected => StatusTone.Success,
            MiniConnectionState.Error => StatusTone.Error,
            MiniConnectionState.Connecting or MiniConnectionState.Disconnecting or
                MiniConnectionState.Reconnecting or MiniConnectionState.IncompleteCleanup => StatusTone.Accent,
            _ => StatusTone.Muted,
        };

        string statusText = "";
        string serverText = "";
        string hintText = "";
        string timerText = "";
        bool showTimer = false;
        bool showPrimary = true;
        string primaryText = "";
        bool primaryEnabled = false;
        string primaryToolTip = "";
        bool showSnooze = false;
        bool powerEnabled = false;
        string powerToolTip = "اتصال";
        bool showGoToAccount = false;
        bool spinning = state is MiniConnectionState.Connecting or MiniConnectionState.Reconnecting;

        if (connected && state == MiniConnectionState.Connected)
        {
            if (status.StartedAtUtc.HasValue)
            {
                _connectedSinceUtc = status.StartedAtUtc.Value;
            }
            else if (_connectedSinceUtc is null)
            {
                _connectedSinceUtc = update.NowUtc;
            }
            var since = _connectedSinceUtc ?? update.NowUtc;
            timerText = FormatElapsed(update.NowUtc - since);
            showTimer = true;
        }
        else
        {
            _connectedSinceUtc = null;
        }

        var quick = update.QuickTarget ?? new MiniQuickTarget(false, "", "", "", "سروری برای اتصال موجود نیست.", "none");
        switch (state)
        {
            case MiniConnectionState.Connected:
                statusText = "متصل";
                serverText = string.IsNullOrWhiteSpace(update.ConnectedDisplayName)
                    ? ""
                    : MainLogic.Ltr(update.ConnectedDisplayName);
                powerEnabled = true;
                powerToolTip = "قطع اتصال";
                showSnooze = true;
                showPrimary = false;
                break;

            case MiniConnectionState.Connecting:
                statusText = "در حال اتصال…";
                string connectingName = !string.IsNullOrWhiteSpace(update.ConnectingTargetName)
                    ? update.ConnectingTargetName
                    : quick.Available ? quick.DisplayName : "";
                serverText = connectingName.Length > 0
                    ? "در حال اتصال به " + MainLogic.Ltr(connectingName)
                    : "در حال اتصال…";
                primaryText = update.CancelRequested ? "در حال لغو اتصال…" : "لغو اتصال";
                primaryEnabled = !update.CancelRequested;
                primaryToolTip = update.CancelRequested ? "در حال لغو اتصال…" : "لغو اتصال";
                powerEnabled = !update.CancelRequested;
                powerToolTip = primaryToolTip;
                break;

            case MiniConnectionState.Disconnecting:
                statusText = "در حال قطع اتصال…";
                serverText = "صبر کنید…";
                showPrimary = false;
                powerToolTip = "در حال قطع اتصال…";
                break;

            case MiniConnectionState.Reconnecting:
                statusText = "اتصال مجدد…";
                serverText = "در حال تلاش برای اتصال مجدد";
                showPrimary = false;
                powerEnabled = false;
                powerToolTip = "در حال اتصال مجدد…";
                break;

            case MiniConnectionState.Snoozed:
                statusText = "توقف موقت";
                serverText = quick.Available ? MainLogic.Ltr(quick.DisplayName) : "";
                hintText = "اتصال خودکار پس از " +
                           MainLogic.Ltr(AutomationLogic.FormatCountdown(snoozeUntil!.Value - update.NowUtc)) +
                           " دیگر";
                primaryText = "ادامه اتصال";
                primaryEnabled = true;
                primaryToolTip = "اتصال دوباره به سرور قبل از پایان توقف موقت";
                powerEnabled = true;
                powerToolTip = "ادامه اتصال";
                break;

            case MiniConnectionState.Error:
                if (update.StatusReadFailed)
                {
                    statusText = "وضعیت نامشخص";
                    hintText = "خواندن وضعیت اتصال ناموفق بود.";
                }
                else
                {
                    statusText = "اتصال ناموفق بود";
                    hintText = quick.Available || string.IsNullOrWhiteSpace(quick.Explanation)
                        ? "جزئیات در بخش رویدادها ثبت شد."
                        : quick.Explanation;
                    if (update.SessionExpired)
                    {
                        hintText = AccountPanelService.SessionExpiredMessage;
                        showGoToAccount = true;
                    }
                }
                primaryText = "تلاش دوباره";
                primaryEnabled = quick.Available;
                primaryToolTip = quick.Available
                    ? (string.IsNullOrWhiteSpace(update.LastError) ? "تلاش دوباره برای اتصال" : "تلاش دوباره برای اتصال — " + update.LastError)
                    : hintText;
                powerEnabled = quick.Available;
                powerToolTip = primaryToolTip;
                break;

            case MiniConnectionState.IncompleteCleanup:
                statusText = "قطع — باقیمانده اتصال قبلی";
                serverText = "بخشی از اتصال قبلی روی سیستم مانده است.";
                hintText = update.CleanupRetryPending
                    ? "پاکسازی خودکار باقیمانده ادامه دارد…"
                    : "برای پاک کردن باقیمانده دکمه را بزنید.";
                primaryText = "پاکسازی باقیمانده";
                primaryEnabled = !update.Busy && !update.Reconnecting;
                primaryToolTip = hintText;
                powerEnabled = primaryEnabled;
                powerToolTip = "پاکسازی باقیمانده";
                break;

            case MiniConnectionState.NotLoggedIn:
                statusText = "قطع";
                serverText = "";
                hintText = "برای اتصال ابتدا وارد حساب کاربری شوید.";
                primaryText = "ورود به حساب کاربری";
                primaryEnabled = true;
                primaryToolTip = "باز کردن پنجره برای ورود به حساب کاربری";
                powerEnabled = false;
                powerToolTip = "برای اتصال ابتدا وارد حساب کاربری شوید.";
                break;

            default:
                statusText = "قطع";
                if (update.SessionExpired)
                {
                    hintText = AccountPanelService.SessionExpiredMessage;
                    showGoToAccount = true;
                }
                primaryText = quick.Source == "last" ? "اتصال به آخرین سرور" : "اتصال سریع به سریع ترین";
                if (quick.Available)
                {
                    serverText = MainLogic.Ltr(quick.DisplayName);
                    primaryEnabled = true;
                    powerEnabled = true;
                    powerToolTip = "اتصال";
                    primaryToolTip = quick.Source == "last"
                        ? "اتصال به آخرین سرور"
                        : "اتصال به سریع ترین سرور بر اساس کمترین تاخیر ثبت شده";
                }
                else
                {
                    if (!update.SessionExpired)
                    {
                        hintText = string.IsNullOrWhiteSpace(quick.Explanation)
                            ? "سروری برای اتصال موجود نیست."
                            : quick.Explanation;
                    }
                    primaryEnabled = false;
                    powerEnabled = false;
                    powerToolTip = hintText;
                    primaryToolTip = hintText;
                }
                break;
        }

        State = state;
        Tone = tone;
        StatusText = statusText;
        ServerText = serverText;
        HintText = hintText;
        TimerText = timerText;
        ShowTimer = showTimer;
        ShowPrimaryAction = showPrimary;
        PrimaryActionText = primaryText;
        PrimaryActionEnabled = primaryEnabled;
        PrimaryActionToolTip = primaryToolTip;
        if (_showSnooze != showSnooze)
        {
            _showSnooze = showSnooze;
            OnPropertyChanged(nameof(ShowSnooze));
        }
        _snoozeFeatureEnabled = update.SnoozeFeatureEnabled;
        OnPropertyChanged(nameof(SnoozeEnabled));
        OnPropertyChanged(nameof(SnoozeToolTip));
        PowerEnabled = powerEnabled;
        PowerToolTip = powerToolTip;
        IsSpinning = spinning;
        ShowGoToAccount = showGoToAccount;

        _powerCommand.RaiseCanExecuteChanged();
        _primaryActionCommand.RaiseCanExecuteChanged();
        _panelCommand.RaiseCanExecuteChanged();
        _goToAccountCommand.RaiseCanExecuteChanged();
    }

    private void ExecutePower()
    {
        switch (State)
        {
            case MiniConnectionState.Connected:
            case MiniConnectionState.IncompleteCleanup:
                Invoke(_disconnect);
                break;
            case MiniConnectionState.Connecting:
                Invoke(_cancelConnect);
                break;
            case MiniConnectionState.Disconnected:
            case MiniConnectionState.Error:
            case MiniConnectionState.Snoozed:
                Invoke(_connect);
                break;
        }
    }

    private void ExecutePrimary()
    {
        switch (State)
        {
            case MiniConnectionState.Disconnected:
            case MiniConnectionState.Error:
            case MiniConnectionState.Snoozed:
                Invoke(_connect);
                break;
            case MiniConnectionState.NotLoggedIn:
                _openLogin?.Invoke();
                break;
            case MiniConnectionState.Connecting:
                Invoke(_cancelConnect);
                break;
            case MiniConnectionState.IncompleteCleanup:
                Invoke(_disconnect);
                break;
        }
    }

    private static void Invoke(Func<Task>? action)
    {
        if (action is null) return;
        try
        {
            _ = action();
        }
        catch
        {
            // command errors are handled by the window/tray layer
        }
    }

    public static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        long hours = (long)Math.Floor(elapsed.TotalHours);
        return MainLogic.Ltr(
            hours.ToString("00", CultureInfo.InvariantCulture) + ":" +
            elapsed.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" +
            elapsed.Seconds.ToString("00", CultureInfo.InvariantCulture));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
