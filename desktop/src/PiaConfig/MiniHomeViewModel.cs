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
}

public sealed record MiniQuickTarget(
    bool Available,
    string DisplayName,
    string RegionId,
    string ServerIp,
    string Explanation,
    string Source);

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
    DateTimeOffset NowUtc);

/// <summary>
/// Picks the quick-connect target for Mini Home: the server with the lowest latency from existing
/// health results, otherwise the last connected server, otherwise none with an explanation.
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

        var current = settings ?? new UiSettings();
        var lastRegion = !string.IsNullOrWhiteSpace(current.LastServerRegion)
            ? current.LastServerRegion
            : current.LastRegion;
        var last = MainLogic.ResolveLastConnectedTarget(list, lastRegion, current.LastServerIp, current.LastServerCn);
        if (last is not null)
        {
            return new MiniQuickTarget(true, NameOf(last), last.RegionId, last.Server.Ip, "", "last");
        }

        return new MiniQuickTarget(false, "", "", "",
            "هنوز نتیجه تست سروری ثبت نشده و سرور قبلی هم موجود نیست؛ از پنل یک سرور انتخاب کنید.",
            "none");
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
/// View model for the experimental Mini Home window. It has no WPF or I/O dependencies so every
/// state, text, colour tone, button state, timer and command path can be unit tested.
/// </summary>
public sealed class MiniHomeViewModel : INotifyPropertyChanged
{
    private readonly Func<Task>? _connect;
    private readonly Func<Task>? _cancelConnect;
    private readonly Func<Task>? _disconnect;
    private readonly Action? _openPanel;
    private readonly Action? _openLogin;
    private readonly Action? _returnToClassic;
    private readonly MiniRelayCommand _powerCommand;
    private readonly MiniRelayCommand _primaryActionCommand;
    private readonly MiniRelayCommand _panelCommand;
    private readonly MiniRelayCommand _backCommand;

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

    public bool ShowSnooze
    {
        get => _showSnooze;
        private set => SetField(ref _showSnooze, value);
    }

    public bool SnoozeEnabled => false;
    public string SnoozeToolTip => "به زودی";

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
    public ICommand BackCommand => _backCommand;

    public MiniHomeViewModel(
        string version,
        Func<Task>? connect = null,
        Func<Task>? cancelConnect = null,
        Func<Task>? disconnect = null,
        Action? openPanel = null,
        Action? openLogin = null,
        Action? returnToClassic = null)
    {
        VersionText = "نسخه " + MainLogic.Ltr(version ?? "");
        _connect = connect;
        _cancelConnect = cancelConnect;
        _disconnect = disconnect;
        _openPanel = openPanel;
        _openLogin = openLogin ?? openPanel;
        _returnToClassic = returnToClassic;
        _powerCommand = new MiniRelayCommand(ExecutePower, () => PowerEnabled);
        _primaryActionCommand = new MiniRelayCommand(ExecutePrimary, () => ShowPrimaryAction && PrimaryActionEnabled);
        _panelCommand = new MiniRelayCommand(() => _openPanel?.Invoke());
        _backCommand = new MiniRelayCommand(() => _returnToClassic?.Invoke());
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
        bool spinning = state is MiniConnectionState.Connecting or MiniConnectionState.Reconnecting;

        if (connected && state == MiniConnectionState.Connected)
        {
            if (update.Status.StartedAtUtc.HasValue)
            {
                _connectedSinceUtc = update.Status.StartedAtUtc.Value;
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
                if (quick.Available)
                {
                    serverText = MainLogic.Ltr(quick.DisplayName);
                    primaryEnabled = true;
                    powerEnabled = true;
                    powerToolTip = "اتصال";
                    primaryToolTip = quick.Source == "fastest"
                        ? "اتصال به سریع ترین سرور بر اساس کمترین تاخیر ثبت شده"
                        : "اتصال به آخرین سرور";
                }
                else
                {
                    hintText = string.IsNullOrWhiteSpace(quick.Explanation)
                        ? "سروری برای اتصال موجود نیست."
                        : quick.Explanation;
                    primaryEnabled = false;
                    powerEnabled = false;
                    powerToolTip = hintText;
                    primaryToolTip = hintText;
                }
                primaryText = "اتصال سریع به سریع ترین";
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
        ShowSnooze = showSnooze;
        PowerEnabled = powerEnabled;
        PowerToolTip = powerToolTip;
        IsSpinning = spinning;

        _powerCommand.RaiseCanExecuteChanged();
        _primaryActionCommand.RaiseCanExecuteChanged();
        _panelCommand.RaiseCanExecuteChanged();
        _backCommand.RaiseCanExecuteChanged();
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
