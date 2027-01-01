using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace PiaConfig;

public enum SettingsPageTab
{
    Appearance = 0,
    Connection = 1,
    Bypass = 2,
    General = 3,
    Usage = 4,
    Data = 5,
    About = 6,
}

public sealed class SettingsFeatureRow
{
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public string Badge { get; init; } = "به زودی";
    public string ToolTip { get; init; } = "";
    public string TrailingText { get; init; } = "";
    public bool HasTrailingText => !string.IsNullOrWhiteSpace(TrailingText);
    public string FlagKey { get; init; } = "";
}

public sealed class SettingsCardRow
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public bool IsVisible { get; init; }
    public bool CanMoveUp { get; init; }
    public bool CanMoveDown { get; init; }
}

/// <summary>Pure state and wording for the Settings page in the new panel.</summary>
public sealed class SettingsPanelViewModel : INotifyPropertyChanged
{
    private readonly Action<string>? _themeChanged;
    private readonly Action<long>? _speedSizeChanged;
    private readonly Action<bool>? _alwaysOnTopChanged;
    private readonly Action? _cardsChanged;
    private readonly string _usagePath;
    private readonly Func<string, string?>? _hotkeyChanged;
    private readonly Func<bool, string?>? _startWithWindowsChanged;
    private readonly Action<bool>? _taskbarProgressChanged;
    private readonly Action<bool>? _closeToTrayChanged;
    private readonly Action<bool>? _startInTrayChanged;
    private readonly Action<string>? _trayClickChanged;
    private readonly Action<bool>? _notificationsChanged;
    private readonly Action<bool>? _notificationSoundChanged;
    private readonly Action<bool>? _showSnoozeChanged;
    private readonly Action? _automationSettingsChanged;
    private readonly MiniRelayCommand _themeAutoCommand;
    private readonly MiniRelayCommand _themeLightCommand;
    private readonly MiniRelayCommand _themeDarkCommand;
    private readonly IReadOnlyList<SettingsFeatureRow> _allFeatureRows;
    private string _themeMode = "auto";
    private SettingsPageTab _activeTab = SettingsPageTab.Appearance;
    private long _speedDownloadBytes = SpeedTester.DefaultDownloadBytes;
    private bool _alwaysOnTop;
    private string _hotkey = HotkeyLogic.DefaultText;
    private bool _startWithWindows;
    private bool _taskbarProgress = true;
    private bool _closeToTray;
    private bool _startInTray;
    private string _trayClickAction = "window";
    private bool _notificationsEnabled = true;
    private bool _notificationSound;
    private bool _showSnooze = true;
    private bool _autoConnectOnLaunch;
    private bool _snoozeFeature;
    private bool _scheduledRefresh;
    private int _scheduledListRefreshHours = AutomationLogic.DefaultScheduledListRefreshHours;
    private int _scheduledHealthTestHours = AutomationLogic.DefaultScheduledHealthHours;
    private string _exitChoice = TrayLogic.ExitChoiceAsk;
    private List<string> _cardOrder = MiniCardLayout.NormalizeOrder(null);
    private List<string> _hiddenCards = new();
    private IReadOnlyList<SettingsCardRow> _cardRows = Array.Empty<SettingsCardRow>();
    private UsageReportRange _usageRange = UsageReportRange.Day;
    private UsageReport _usageReport = UsageStatsLogic.BuildReport(new UsageStatsFile(), DateTimeOffset.UtcNow, UsageReportRange.Day);
    private bool _checkingUpdate;
    private string _updateStatusText = "";
    private StatusTone _updateStatusTone = StatusTone.Muted;
    private string _updateReleaseUrl = "";
    private string _noteText = "";
    private StatusTone _noteTone = StatusTone.Muted;

    public const string UsageResetConfirmMessage = "آمار ذخیره شده مصرف پاک شود؟";
    public const string UsageResetDoneMessage = "آمار ذخیره شده مصرف پاک شد.";
    public const string UsageResetEmptyMessage = "آماری برای پاک کردن نیست.";
    public const string BackupSavedMessage = "فایل پشتیبان ذخیره شد.";
    public const string BackupFailedMessage = "ذخیره فایل پشتیبان ناموفق بود.";
    public const string RestoreConfirmMessage = "تنظیمات فعلی با فایل پشتیبان جایگزین شود؟";
    public const string RestoreDoneMessage = "تنظیمات از فایل پشتیبان بازیابی شد.";
    public const string RestoreFailedMessage = "بازیابی از فایل پشتیبان ناموفق بود.";
    public const string ResetConfirmMessage = "تنظیمات، علاقه مندی ها، نتایج تست و کش پاک شوند؟ حساب کاربری و رمز عبور حذف نمی شوند.";
    public const string ResetDoneMessage = "تنظیمات و داده ها بازنشانی شد.";
    public const string ResetFailedMessage = "بازنشانی تنظیمات و داده ها ناموفق بود.";
    public const string DiagnosticBusyMessage = "در حال تهیه گزارش تشخیصی…";
    public const string DiagnosticSavedMessage = "گزارش تشخیصی ذخیره شد.";
    public const string DiagnosticFailedMessage = "تهیه گزارش تشخیصی ناموفق بود.";
    public const string UpdateCheckingMessage = "در حال بررسی بروزرسانی…";

    public event PropertyChangedEventHandler? PropertyChanged;

    public SettingsPanelViewModel(
        UiSettings? initialSettings = null,
        Action<string>? themeChanged = null,
        Action<long>? speedSizeChanged = null,
        Action<bool>? alwaysOnTopChanged = null,
        Action? cardsChanged = null,
        string? usagePath = null,
        Func<string, string?>? hotkeyChanged = null,
        Func<bool, string?>? startWithWindowsChanged = null,
        Action<bool>? taskbarProgressChanged = null,
        Action<bool>? closeToTrayChanged = null,
        Action<bool>? startInTrayChanged = null,
        Action<string>? trayClickChanged = null,
        Action<bool>? notificationsChanged = null,
        Action<bool>? notificationSoundChanged = null,
        Action<bool>? showSnoozeChanged = null,
        Action? automationSettingsChanged = null)
    {
        _themeChanged = themeChanged;
        _speedSizeChanged = speedSizeChanged;
        _alwaysOnTopChanged = alwaysOnTopChanged;
        _cardsChanged = cardsChanged;
        _usagePath = usagePath ?? UsageStatsStore.DefaultPath;
        _hotkeyChanged = hotkeyChanged;
        _startWithWindowsChanged = startWithWindowsChanged;
        _taskbarProgressChanged = taskbarProgressChanged;
        _closeToTrayChanged = closeToTrayChanged;
        _startInTrayChanged = startInTrayChanged;
        _trayClickChanged = trayClickChanged;
        _notificationsChanged = notificationsChanged;
        _notificationSoundChanged = notificationSoundChanged;
        _showSnoozeChanged = showSnoozeChanged;
        _automationSettingsChanged = automationSettingsChanged;
        var settings = initialSettings ?? new UiSettings();
        _themeMode = UiTheme.NormalizeThemeMode(settings.ThemeMode);
        _speedDownloadBytes = SpeedTester.NormalizePresetBytes(settings.SpeedTestSizeBytes);
        _alwaysOnTop = settings.AlwaysOnTop;
        _hotkey = NormalizeHotkeySetting(settings.Hotkey);
        _startWithWindows = settings.StartWithWindows;
        _taskbarProgress = settings.TaskbarProgress;
        _closeToTray = settings.CloseToTray;
        _startInTray = settings.StartInTray;
        _trayClickAction = SettingsStore.NormalizeTrayClickAction(settings.TrayClickAction);
        _notificationsEnabled = settings.NotificationsEnabled;
        _notificationSound = settings.NotificationSound;
        _showSnooze = settings.ShowSnooze;
        _autoConnectOnLaunch = settings.FeatureFlags?.AutoConnectOnLaunch ?? false;
        _snoozeFeature = settings.FeatureFlags?.Snooze ?? false;
        _scheduledRefresh = settings.FeatureFlags?.ScheduledRefresh ?? false;
        _scheduledListRefreshHours = AutomationLogic.NormalizeScheduledListRefreshHours(settings.ScheduledListRefreshHours);
        _scheduledHealthTestHours = AutomationLogic.NormalizeScheduledHealthHours(settings.ScheduledHealthTestHours);
        _exitChoice = TrayLogic.NormalizeExitChoice(settings.ExitChoice);
        _cardOrder = MiniCardLayout.NormalizeOrder(settings.CardOrder);
        _hiddenCards = MiniCardLayout.NormalizeHidden(settings.HiddenCards);
        RebuildCardRows();

        _themeAutoCommand = new MiniRelayCommand(() => SetThemeMode("auto"));
        _themeLightCommand = new MiniRelayCommand(() => SetThemeMode("light"));
        _themeDarkCommand = new MiniRelayCommand(() => SetThemeMode("dark"));

        ConnectionAutoRows = BuildConnectionAutoRows();
        ConnectionTestRows = BuildConnectionTestRows();
        ConnectionDnsRows = BuildConnectionDnsRows();
        ConnectionResearchRows = BuildConnectionResearchRows();
        BypassFeatureRows = BuildBypassRows();
        GeneralFeatureRows = BuildGeneralRows();
        DataFeatureRows = BuildDataRows();
        _allFeatureRows = ConnectionAutoRows
            .Concat(ConnectionTestRows)
            .Concat(ConnectionDnsRows)
            .Concat(ConnectionResearchRows)
            .Concat(BypassFeatureRows)
            .Concat(GeneralFeatureRows)
            .Concat(DataFeatureRows)
            .ToList();
    }

    public IReadOnlyList<SettingsFeatureRow> ConnectionAutoRows { get; }
    public IReadOnlyList<SettingsFeatureRow> ConnectionTestRows { get; }
    public IReadOnlyList<SettingsFeatureRow> ConnectionDnsRows { get; }
    public IReadOnlyList<SettingsFeatureRow> ConnectionResearchRows { get; }
    public IReadOnlyList<SettingsFeatureRow> BypassFeatureRows { get; }
    public IReadOnlyList<SettingsFeatureRow> GeneralFeatureRows { get; }
    public IReadOnlyList<SettingsFeatureRow> DataFeatureRows { get; }
    public IReadOnlyList<SettingsFeatureRow> AllFeatureRows => _allFeatureRows;

    public static readonly string[] AutomationFlagKeys = { "autoConnectOnLaunch", "snooze", "scheduledRefresh" };

    public SettingsPageTab ActiveTab => _activeTab;
    public bool IsAppearanceTab => _activeTab == SettingsPageTab.Appearance;
    public bool IsConnectionTab => _activeTab == SettingsPageTab.Connection;
    public bool IsBypassTab => _activeTab == SettingsPageTab.Bypass;
    public bool IsGeneralTab => _activeTab == SettingsPageTab.General;
    public bool IsUsageTab => _activeTab == SettingsPageTab.Usage;
    public bool IsDataTab => _activeTab == SettingsPageTab.Data;
    public bool IsAboutTab => _activeTab == SettingsPageTab.About;

    public string ThemeMode => _themeMode;
    public bool IsThemeAuto => _themeMode == "auto";
    public bool IsThemeLight => _themeMode == "light";
    public bool IsThemeDark => _themeMode == "dark";
    public string ThemeAutoLabel => "پیروی از ویندوز";
    public string ThemeLightLabel => "روشن";
    public string ThemeDarkLabel => "تیره";
    public string ThemeNote => "تم روشن و تیره روی همه صفحه های رابط تازه اعمال می شود.";
    public string ScaleLabel => "مقیاس رابط";
    public string ScaleValue => "خودکار";
    public string ScaleNote => "برنامه از مقیاس نمایش ویندوز پیروی می کند.";
    public string WindowSizeLabel => "اندازه پنجره";
    public string WindowSizeFixedLabel => "ثابت";
    public string WindowSizeNote => "اندازه پنجره ثابت است و در همه بخش ها یکسان می ماند؛ در صفحه کوچک تر محتوا اسکرول می شود.";
    public bool ShowSnooze => _showSnooze;
    public string ShowSnoozeLabel => "نمایش دکمه توقف موقت";
    public string ShowSnoozeNote => "دکمه «توقف موقت» در صفحه اصلی نمایش داده می شود یا پنهان می ماند.";
    public bool AutoConnectOnLaunch => _autoConnectOnLaunch;
    public string AutoConnectOnLaunchLabel => "اتصال خودکار هنگام اجرای برنامه";
    public string AutoConnectOnLaunchNote => "در شروع برنامه به آخرین سرور ذخیره شده وصل می شود؛ اگر اتصال قبلی فعال بوده باشد همان اتصال بازیابی می شود و در خطا تا " + MainLogic.Ltr("3") + " بار با فاصله بیشتر تلاش می شود.";
    public bool SnoozeFeature => _snoozeFeature;
    public string SnoozeFeatureLabel => "توقف موقت اتصال";
    public string SnoozeFeatureNote => "دکمه توقف موقت در صفحه اصلی فعال می شود؛ مدت " + MainLogic.Ltr("5") + "، " + MainLogic.Ltr("30") + " یا " + MainLogic.Ltr("120") + " دقیقه قابل انتخاب است و اتصال پس از آن خودکار وصل می شود.";
    public bool ScheduledRefresh => _scheduledRefresh;
    public string ScheduledRefreshLabel => "بروزرسانی و تست خودکار";
    public string ScheduledRefreshNote => "فهرست سرورها و تست سلامت علاقه مندی ها در پس زمینه و با فاصله انتخاب شده اجرا می شوند؛ تست ها با تست دستی تداخل نمی کنند.";
    public int ScheduledListRefreshHours => _scheduledListRefreshHours;
    public int ScheduledHealthTestHours => _scheduledHealthTestHours;
    public string ScheduledListRefreshLabel => "فاصله بروزرسانی فهرست سرورها";
    public string ScheduledHealthTestLabel => "فاصله تست سلامت علاقه مندی ها";
    public string ScheduledList6Label => "هر " + MainLogic.Ltr("6") + " ساعت";
    public string ScheduledList12Label => "هر " + MainLogic.Ltr("12") + " ساعت";
    public string ScheduledList24Label => "روزانه";
    public string ScheduledHealth1Label => "هر " + MainLogic.Ltr("1") + " ساعت";
    public string ScheduledHealth6Label => "هر " + MainLogic.Ltr("6") + " ساعت";
    public string ScheduledHealth24Label => "روزانه";
    public bool IsScheduledList6 => _scheduledListRefreshHours == 6;
    public bool IsScheduledList12 => _scheduledListRefreshHours == 12;
    public bool IsScheduledList24 => _scheduledListRefreshHours == 24;
    public bool IsScheduledHealth1 => _scheduledHealthTestHours == 1;
    public bool IsScheduledHealth6 => _scheduledHealthTestHours == 6;
    public bool IsScheduledHealth24 => _scheduledHealthTestHours == 24;
    public string ExitChoiceLabel => "یادآوری انتخاب خروج";
    public string ExitChoiceNote => TrayLogic.NormalizeExitChoice(_exitChoice) switch
    {
        TrayLogic.ExitChoiceDisconnect => "انتخاب ذخیره شده: هنگام خروج، اتصال امن هم قطع می شود.",
        TrayLogic.ExitChoiceKeep => "انتخاب ذخیره شده: هنگام خروج، اتصال امن قطع نمی شود و تونل باز می ماند.",
        _ => "هنگام خروج از برنامه پرسیده می شود که اتصال امن هم قطع شود یا نه.",
    };
    public string ResetExitChoiceLabel => "بازنشانی انتخاب خروج";
    public bool CanResetExitChoice => TrayLogic.NormalizeExitChoice(_exitChoice) != TrayLogic.ExitChoiceAsk;

    public void RefreshExitChoice()
    {
        string next = TrayLogic.NormalizeExitChoice(SettingsStore.Load().ExitChoice);
        if (string.Equals(_exitChoice, next, StringComparison.Ordinal)) return;
        _exitChoice = next;
        OnPropertyChanged(nameof(ExitChoiceNote));
        OnPropertyChanged(nameof(CanResetExitChoice));
    }

    public void ResetExitChoice()
    {
        _exitChoice = TrayLogic.ExitChoiceAsk;
        OnPropertyChanged(nameof(ExitChoiceNote));
        OnPropertyChanged(nameof(CanResetExitChoice));
    }
    public string CardsNote => "کارت ها را با دکمه های بالا و پایین مرتب کنید و نمایش هر کارت را روشن یا خاموش کنید. ارتفاع پنجره با کارت های نمایان تنظیم می شود.";
    public string ResetCardsLabel => "بازنشانی ترتیب پیش فرض";
    public IReadOnlyList<SettingsCardRow> CardRows => _cardRows;
    public bool AlwaysOnTop => _alwaysOnTop;
    public string AlwaysOnTopLabel => "پنجره همیشه جلو";
    public string AlwaysOnTopNote => "پنجره روی همه پنجره های دیگر نمایش داده می شود.";
    public string Hotkey => _hotkey;
    public string HotkeyLabel => "میانبر سراسری اتصال و قطع";
    public string HotkeyNote => "مثال: Ctrl+Alt+Q؛ برای خاموش کردن میانبر، کادر را خالی کنید و اعمال را بزنید.";
    public string HotkeyApplyLabel => "اعمال میانبر";
    public string HotkeyInvalidMessage => "میانبر معتبر نیست. نمونه درست: Ctrl+Alt+Q";
    public string HotkeySavedMessage => "میانبر سراسری ثبت شد.";
    public string HotkeyDisabledMessage => "میانبر سراسری خاموش شد.";
    public bool StartWithWindows => _startWithWindows;
    public string StartWithWindowsLabel => "اجرای برنامه هنگام شروع ویندوز";
    public string StartWithWindowsNote => "با Task Scheduler ثبت می شود چون برنامه Administrator است.";
    public bool StartInTray => _startInTray;
    public string StartInTrayLabel => "شروع فقط در tray";
    public string StartInTrayNote => "پنجره در شروع برنامه باز نمی شود و فقط آیکون tray نمایش داده می شود.";
    public bool CloseToTray => _closeToTray;
    public string CloseToTrayLabel => "بستن پنجره به tray";
    public string CloseToTrayNote => "با بستن پنجره، برنامه در tray مخفی می ماند و از منوی tray خارج می شود.";
    public bool TaskbarProgress => _taskbarProgress;
    public string TaskbarProgressLabel => "نمایش پیشرفت تست روی نوار وظیفه";
    public string TaskbarProgressNote => "درصد تست سلامت و سرعت روی آیکون نوار وظیفه نمایش داده می شود.";
    public string TrayClickLabel => "رفتار کلیک روی آیکون tray";
    public string TrayClickWindowLabel => "باز کردن پنجره";
    public string TrayClickToggleLabel => "اتصال و قطع";
    public string TrayClickNote => "کلیک چپ روی آیکون tray پنجره را باز می کند یا اتصال را قطع و وصل می کند.";
    public bool IsTrayClickWindow => _trayClickAction == "window";
    public bool IsTrayClickToggle => _trayClickAction == "toggle";
    public bool NotificationsEnabled => _notificationsEnabled;
    public string NotificationsLabel => "نمایش اعلان ها";
    public string NotificationsNote => "اعلان های Toast برای اتصال، قطع و خطاها نمایش داده می شوند.";
    public bool NotificationSound => _notificationSound;
    public string NotificationSoundLabel => "صدای اعلان";
    public string NotificationSoundNote => "هنگام نمایش اعلان، صدای کوتاه پخش می شود.";

    public ICommand ThemeAutoCommand => _themeAutoCommand;
    public ICommand ThemeLightCommand => _themeLightCommand;
    public ICommand ThemeDarkCommand => _themeDarkCommand;

    public long SpeedDownloadBytes => _speedDownloadBytes;
    public bool IsSpeedSize5 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[0];
    public bool IsSpeedSize10 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[1];
    public bool IsSpeedSize15 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[2];
    public bool IsSpeedSize25 => _speedDownloadBytes == ServerPanelService.SpeedSizePresetsBytes[3];
    public string SpeedSize5Label => MainLogic.Ltr("5");
    public string SpeedSize10Label => MainLogic.Ltr("10");
    public string SpeedSize15Label => MainLogic.Ltr("15");
    public string SpeedSize25Label => MainLogic.Ltr("25");
    public string SpeedUnitLabel => "مگابایت";
    public string SpeedUsageText => "مصرف تقریبی هر تست: " +
                                    MainLogic.Ltr(SpeedTester.FormatSizeMb(_speedDownloadBytes)) + " مگابایت";
    public string SpeedNote => "تست سرور غیرمتصل از طریق wireproxy انجام می شود و اتصال فعلی قطع نمی شود.";

    public string DataFolderPath => AppPaths.DataDir;
    public string LogFilePath => AppPaths.LogFile;
    public string DataFolderText => MainLogic.Ltr(DataFolderPath);
    public string LogFileText => MainLogic.Ltr(LogFilePath);
    public string AccessText => "فقط مدیران و SYSTEM";
    public string OpenDataFolderLabel => "باز کردن پوشه داده";
    public string DataNote => "پوشه داده و لاگ فقط برای مدیران و SYSTEM قابل دسترسی است.";
    public string BackupNote => "پشتیبان شامل تنظیمات، علاقه مندی ها، سرورهای اخیر، چیدمان کارت ها و ستون ها است؛ رمز و توکن در آن نیست.";
    public string BackupLabel => "پشتیبان گیری (JSON)";
    public string RestoreLabel => "بازیابی از فایل";
    public string ResetDataLabel => "بازنشانی تنظیمات و داده ها";
    public string DiagnosticLabel => "دریافت گزارش تشخیصی";
    public string DiagnosticToolTip => "تهیه گزارش تشخیصی بدون رمز و توکن";
    public string BackupRestoreSectionTitle => "پشتیبان گیری و بازنشانی";
    public string BackupToolTip => "ذخیره تنظیمات و داده ها در فایل JSON";
    public string RestoreToolTip => "جایگزینی تنظیمات از فایل پشتیبان JSON";
    public string ResetDataToolTip => "پاک کردن تنظیمات، علاقه مندی ها، نتایج تست و کش بدون حذف حساب";
    public string BackupDialogTitle => "ذخیره فایل پشتیبان";
    public string RestoreDialogTitle => "انتخاب فایل پشتیبان";
    public string DiagnosticDialogTitle => "ذخیره گزارش تشخیصی";

    public string UsageNoteText => "آمار از ترافیک تونل محاسبه و روزانه جمع می شود و در فایل usage.json ذخیره می شود.";
    public string UsageTimeRangeNote => "گزارش روزانه، هفتگی و ماهانه از ترافیک ثبت شده ساخته می شود.";
    public string UsageTodayLabel => "مصرف امروز";
    public string UsageWeekLabel => "این هفته";
    public string UsageMonthLabel => "این ماه";
    public string UsageFilePathText => MainLogic.Ltr(_usagePath);
    public string UsageTodayText => _usageReport.TodayText;
    public string UsageWeekText => _usageReport.WeekText;
    public string UsageMonthText => _usageReport.MonthText;
    public IReadOnlyList<UsageReportRow> UsageRows => _usageReport.Rows;
    public string UsageTotalText => _usageReport.TotalText;
    public string UsageAverageText => _usageReport.AverageText;
    public string UsagePeakText => _usageReport.PeakLabel == "—" ? "—" : _usageReport.PeakLabel + " (" + _usageReport.PeakText + ")";
    public string UsageTotalLabel => "مجموع بازه";
    public string UsageAverageLabel => "میانگین";
    public string UsagePeakLabelText => "بیشترین";
    public string UsageRangeLabel => "گزارش مصرف";
    public string UsageDayLabel => "روزانه";
    public string UsageWeekRangeLabel => "هفتگی";
    public string UsageMonthRangeLabel => "ماهانه";
    public string UsageResetLabel => "بازنشانی آمار";
    public string UsageResetToolTip => "پاک کردن آمار ذخیره شده مصرف";
    public bool IsUsageDay => _usageRange == UsageReportRange.Day;
    public bool IsUsageWeek => _usageRange == UsageReportRange.Week;
    public bool IsUsageMonth => _usageRange == UsageReportRange.Month;

    public string VersionText => MainLogic.Ltr("v" + AppPaths.Version);
    public string VersionLabel => "نسخه";
    public string CheckUpdateLabel => "بررسی بروزرسانی";
    public string UpdateOpenLabel => "باز کردن صفحه نسخه";
    public bool IsCheckingUpdate => _checkingUpdate;
    public bool CanCheckUpdate => !_checkingUpdate;
    public string UpdateStatusText => _updateStatusText;
    public bool HasUpdateStatus => _updateStatusText.Length > 0;
    public StatusTone UpdateStatusTone => _updateStatusTone;
    public bool HasUpdateReleaseUrl => _updateReleaseUrl.Length > 0;
    public string UpdateReleaseUrl => _updateReleaseUrl;
    public string GuideLabel => "راهنمای فارسی";
    public string IssuesLabel => "گزارش خطا در GitHub";
    public string IssuesToolTip => "به زودی: پیوند مخزن در نسخه بعد اضافه می شود.";
    public string AboutNote => "PiaConfig یک برنامه غیررسمی است و به Private Internet Access وابسته نیست. Kill-switch در این برنامه عمدا خاموش است و در نوار محافظت نمایش داده می شود.";
    public string ThirdPartyTitle => "مجوز اجزای شخص ثالث";
    public IReadOnlyList<string> ThirdPartyItems { get; } = new[]
    {
        MainLogic.Ltr("tunnel.dll") + " — " + MainLogic.Ltr("AmneziaWG Windows"),
        MainLogic.Ltr("wintun.dll") + " — " + MainLogic.Ltr("WireGuard") + " " + MainLogic.Ltr("(GPL-2.0)"),
        MainLogic.Ltr("wireproxy-awg.exe") + " — تست سلامت و سرعت",
        MainLogic.Ltr("Vazirmatn") + " — فونت فارسی " + MainLogic.Ltr("(SIL OFL)"),
        MainLogic.Ltr("country-flag-icons") + " — پرچم کشورها " + MainLogic.Ltr("(MIT)"),
    };

    public string BypassNoteText => "موتور Bypass هنوز انتخاب نشده است؛ این بخش بر اساس سند امکان سنجی طراحی شده است.";
    public string BypassBannerTitle => "تداخل با VPN دیگر";
    public string BypassBannerText => "اگر Hiddify یا VPN دیگری فعال باشد، هم زمان بودن دو مدیر مسیر و DNS می تواند مشکل بسازد.";

    public string NoteText => _noteText;
    public bool HasNote => !string.IsNullOrEmpty(_noteText);
    public StatusTone NoteTone => _noteTone;
    public const string LayoutHintText = "چیدمان کارت ها را از این بخش تغییر دهید.";

    public void SelectTab(SettingsPageTab tab)
    {
        if (_activeTab == tab) return;
        _activeTab = tab;
        OnPropertyChanged(nameof(ActiveTab));
        OnPropertyChanged(nameof(IsAppearanceTab));
        OnPropertyChanged(nameof(IsConnectionTab));
        OnPropertyChanged(nameof(IsBypassTab));
        OnPropertyChanged(nameof(IsGeneralTab));
        OnPropertyChanged(nameof(IsUsageTab));
        OnPropertyChanged(nameof(IsDataTab));
        OnPropertyChanged(nameof(IsAboutTab));
    }

    public void SetThemeMode(string? mode)
    {
        string normalized = UiTheme.NormalizeThemeMode(mode);
        if (_themeMode == normalized) return;
        _themeMode = normalized;
        OnPropertyChanged(nameof(ThemeMode));
        OnPropertyChanged(nameof(IsThemeAuto));
        OnPropertyChanged(nameof(IsThemeLight));
        OnPropertyChanged(nameof(IsThemeDark));
        _themeChanged?.Invoke(_themeMode);
    }

    public void SetSpeedSizeMb(long mb)
    {
        SyncSpeedDownloadBytes(mb * 1_000_000L);
        _speedSizeChanged?.Invoke(_speedDownloadBytes);
    }

    public void SetAlwaysOnTop(bool value)
    {
        if (_alwaysOnTop == value) return;
        _alwaysOnTop = value;
        OnPropertyChanged(nameof(AlwaysOnTop));
        _alwaysOnTopChanged?.Invoke(value);
    }

    public void SetTaskbarProgress(bool value)
    {
        if (_taskbarProgress == value) return;
        _taskbarProgress = value;
        OnPropertyChanged(nameof(TaskbarProgress));
        _taskbarProgressChanged?.Invoke(value);
    }

    public void SetCloseToTray(bool value)
    {
        if (_closeToTray == value) return;
        _closeToTray = value;
        OnPropertyChanged(nameof(CloseToTray));
        _closeToTrayChanged?.Invoke(value);
    }

    public void SetStartInTray(bool value)
    {
        if (_startInTray == value) return;
        _startInTray = value;
        OnPropertyChanged(nameof(StartInTray));
        _startInTrayChanged?.Invoke(value);
    }

    public void SetTrayClickAction(string? value)
    {
        string next = SettingsStore.NormalizeTrayClickAction(value);
        if (_trayClickAction == next) return;
        _trayClickAction = next;
        OnPropertyChanged(nameof(IsTrayClickWindow));
        OnPropertyChanged(nameof(IsTrayClickToggle));
        _trayClickChanged?.Invoke(next);
    }

    public void SetNotificationsEnabled(bool value)
    {
        if (_notificationsEnabled == value) return;
        _notificationsEnabled = value;
        OnPropertyChanged(nameof(NotificationsEnabled));
        _notificationsChanged?.Invoke(value);
    }

    public void SetNotificationSound(bool value)
    {
        if (_notificationSound == value) return;
        _notificationSound = value;
        OnPropertyChanged(nameof(NotificationSound));
        _notificationSoundChanged?.Invoke(value);
    }

    public void SetShowSnooze(bool value)
    {
        if (_showSnooze == value) return;
        _showSnooze = value;
        OnPropertyChanged(nameof(ShowSnooze));
        _showSnoozeChanged?.Invoke(value);
    }

    public void SetAutoConnectOnLaunch(bool value)
    {
        if (_autoConnectOnLaunch == value) return;
        _autoConnectOnLaunch = value;
        OnPropertyChanged(nameof(AutoConnectOnLaunch));
        _automationSettingsChanged?.Invoke();
    }

    public void SetSnoozeFeature(bool value)
    {
        if (_snoozeFeature == value) return;
        _snoozeFeature = value;
        OnPropertyChanged(nameof(SnoozeFeature));
        _automationSettingsChanged?.Invoke();
    }

    public void SetScheduledRefresh(bool value)
    {
        if (_scheduledRefresh == value) return;
        _scheduledRefresh = value;
        OnPropertyChanged(nameof(ScheduledRefresh));
        _automationSettingsChanged?.Invoke();
    }

    public void SetScheduledListRefreshHours(int hours)
    {
        int normalized = AutomationLogic.NormalizeScheduledListRefreshHours(hours);
        if (_scheduledListRefreshHours == normalized) return;
        _scheduledListRefreshHours = normalized;
        OnPropertyChanged(nameof(ScheduledListRefreshHours));
        OnPropertyChanged(nameof(IsScheduledList6));
        OnPropertyChanged(nameof(IsScheduledList12));
        OnPropertyChanged(nameof(IsScheduledList24));
        _automationSettingsChanged?.Invoke();
    }

    public void SetScheduledHealthTestHours(int hours)
    {
        int normalized = AutomationLogic.NormalizeScheduledHealthHours(hours);
        if (_scheduledHealthTestHours == normalized) return;
        _scheduledHealthTestHours = normalized;
        OnPropertyChanged(nameof(ScheduledHealthTestHours));
        OnPropertyChanged(nameof(IsScheduledHealth1));
        OnPropertyChanged(nameof(IsScheduledHealth6));
        OnPropertyChanged(nameof(IsScheduledHealth24));
        _automationSettingsChanged?.Invoke();
    }

    public void SetStartWithWindows(bool value)
    {
        if (_startWithWindows == value) return;
        bool previous = _startWithWindows;
        _startWithWindows = value;
        OnPropertyChanged(nameof(StartWithWindows));
        string? error = _startWithWindowsChanged?.Invoke(value);
        if (error is null) return;
        _startWithWindows = previous;
        OnPropertyChanged(nameof(StartWithWindows));
        SetNote(error, StatusTone.Error);
    }

    public bool ApplyHotkey(string? text)
    {
        string trimmed = (text ?? "").Trim();
        string normalized;
        if (trimmed.Length == 0)
        {
            normalized = "";
        }
        else if (HotkeyLogic.TryParse(trimmed, out var spec))
        {
            normalized = spec.NormalizedText;
        }
        else
        {
            SetNote(HotkeyInvalidMessage, StatusTone.Error);
            return false;
        }
        string previous = _hotkey;
        if (!string.Equals(_hotkey, normalized, StringComparison.Ordinal))
        {
            _hotkey = normalized;
            OnPropertyChanged(nameof(Hotkey));
        }
        string? error = _hotkeyChanged?.Invoke(normalized);
        if (error is not null)
        {
            _hotkey = previous;
            OnPropertyChanged(nameof(Hotkey));
            SetNote(error, StatusTone.Error);
            return false;
        }
        SetNote(normalized.Length == 0 ? HotkeyDisabledMessage : HotkeySavedMessage, StatusTone.Muted);
        return true;
    }

    public void BeginUpdateCheck()
    {
        _checkingUpdate = true;
        _updateStatusText = UpdateCheckingMessage;
        _updateStatusTone = StatusTone.Muted;
        _updateReleaseUrl = "";
        NotifyUpdateProperties();
    }

    public void ApplyUpdateResult(UpdateCheckResult result)
    {
        _checkingUpdate = false;
        _updateStatusText = result?.Message ?? "";
        _updateStatusTone = result?.Status switch
        {
            UpdateCheckStatus.UpdateAvailable => StatusTone.Accent,
            UpdateCheckStatus.UpToDate => StatusTone.Success,
            UpdateCheckStatus.Failed => StatusTone.Error,
            _ => StatusTone.Muted,
        };
        _updateReleaseUrl = result?.Status == UpdateCheckStatus.UpdateAvailable ? (result.HtmlUrl ?? "") : "";
        NotifyUpdateProperties();
    }

    private void NotifyUpdateProperties()
    {
        OnPropertyChanged(nameof(IsCheckingUpdate));
        OnPropertyChanged(nameof(CanCheckUpdate));
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(HasUpdateStatus));
        OnPropertyChanged(nameof(UpdateStatusTone));
        OnPropertyChanged(nameof(HasUpdateReleaseUrl));
        OnPropertyChanged(nameof(UpdateReleaseUrl));
    }

    public void SetUsageRange(UsageReportRange range, DateTimeOffset? nowUtc = null)
    {
        if (_usageRange == range)
        {
            RefreshUsage(nowUtc);
            return;
        }
        _usageRange = range;
        OnPropertyChanged(nameof(IsUsageDay));
        OnPropertyChanged(nameof(IsUsageWeek));
        OnPropertyChanged(nameof(IsUsageMonth));
        RefreshUsage(nowUtc);
    }

    public void RefreshUsage(DateTimeOffset? nowUtc = null)
    {
        var file = UsageStatsStore.Load(_usagePath);
        _usageReport = UsageStatsLogic.BuildReport(file, nowUtc ?? DateTimeOffset.UtcNow, _usageRange);
        OnPropertyChanged(nameof(UsageTodayText));
        OnPropertyChanged(nameof(UsageWeekText));
        OnPropertyChanged(nameof(UsageMonthText));
        OnPropertyChanged(nameof(UsageRows));
        OnPropertyChanged(nameof(UsageTotalText));
        OnPropertyChanged(nameof(UsageAverageText));
        OnPropertyChanged(nameof(UsagePeakText));
    }

    public bool ResetUsage()
    {
        bool deleted = UsageStatsStore.Reset(_usagePath);
        RefreshUsage();
        return deleted;
    }

    public void LoadFrom(UiSettings? settings)
    {
        if (settings is null) return;
        _themeMode = UiTheme.NormalizeThemeMode(settings.ThemeMode);
        OnPropertyChanged(nameof(ThemeMode));
        OnPropertyChanged(nameof(IsThemeAuto));
        OnPropertyChanged(nameof(IsThemeLight));
        OnPropertyChanged(nameof(IsThemeDark));
        SyncSpeedDownloadBytes(settings.SpeedTestSizeBytes);
        _alwaysOnTop = settings.AlwaysOnTop;
        OnPropertyChanged(nameof(AlwaysOnTop));
        _hotkey = NormalizeHotkeySetting(settings.Hotkey);
        OnPropertyChanged(nameof(Hotkey));
        _startWithWindows = settings.StartWithWindows;
        OnPropertyChanged(nameof(StartWithWindows));
        _taskbarProgress = settings.TaskbarProgress;
        OnPropertyChanged(nameof(TaskbarProgress));
        _closeToTray = settings.CloseToTray;
        OnPropertyChanged(nameof(CloseToTray));
        _startInTray = settings.StartInTray;
        OnPropertyChanged(nameof(StartInTray));
        _trayClickAction = SettingsStore.NormalizeTrayClickAction(settings.TrayClickAction);
        OnPropertyChanged(nameof(IsTrayClickWindow));
        OnPropertyChanged(nameof(IsTrayClickToggle));
        _notificationsEnabled = settings.NotificationsEnabled;
        OnPropertyChanged(nameof(NotificationsEnabled));
        _notificationSound = settings.NotificationSound;
        OnPropertyChanged(nameof(NotificationSound));
        _showSnooze = settings.ShowSnooze;
        OnPropertyChanged(nameof(ShowSnooze));
        _autoConnectOnLaunch = settings.FeatureFlags?.AutoConnectOnLaunch ?? false;
        OnPropertyChanged(nameof(AutoConnectOnLaunch));
        _snoozeFeature = settings.FeatureFlags?.Snooze ?? false;
        OnPropertyChanged(nameof(SnoozeFeature));
        _scheduledRefresh = settings.FeatureFlags?.ScheduledRefresh ?? false;
        OnPropertyChanged(nameof(ScheduledRefresh));
        _scheduledListRefreshHours = AutomationLogic.NormalizeScheduledListRefreshHours(settings.ScheduledListRefreshHours);
        OnPropertyChanged(nameof(ScheduledListRefreshHours));
        OnPropertyChanged(nameof(IsScheduledList6));
        OnPropertyChanged(nameof(IsScheduledList12));
        OnPropertyChanged(nameof(IsScheduledList24));
        _scheduledHealthTestHours = AutomationLogic.NormalizeScheduledHealthHours(settings.ScheduledHealthTestHours);
        OnPropertyChanged(nameof(ScheduledHealthTestHours));
        OnPropertyChanged(nameof(IsScheduledHealth1));
        OnPropertyChanged(nameof(IsScheduledHealth6));
        OnPropertyChanged(nameof(IsScheduledHealth24));
        _exitChoice = TrayLogic.NormalizeExitChoice(settings.ExitChoice);
        OnPropertyChanged(nameof(ExitChoiceNote));
        OnPropertyChanged(nameof(CanResetExitChoice));
        _cardOrder = MiniCardLayout.NormalizeOrder(settings.CardOrder);
        _hiddenCards = MiniCardLayout.NormalizeHidden(settings.HiddenCards);
        RebuildCardRows();
        _checkingUpdate = false;
        _updateStatusText = "";
        _updateStatusTone = StatusTone.Muted;
        _updateReleaseUrl = "";
        NotifyUpdateProperties();
        RefreshUsage();
    }

    public void MoveCard(string key, int delta)
    {
        var next = MiniCardLayout.Move(key, delta, _cardOrder);
        if (next.SequenceEqual(_cardOrder, StringComparer.OrdinalIgnoreCase)) return;
        _cardOrder = next;
        RebuildCardRows();
        _cardsChanged?.Invoke();
    }

    public void SetCardVisible(string key, bool visible)
    {
        if (!MiniCardLayout.IsKnown(key)) return;
        string canonical = MiniCardLayout.CanonicalKey(key);
        var hidden = new List<string>(_hiddenCards);
        if (visible)
        {
            hidden.RemoveAll(k => string.Equals(k, canonical, StringComparison.OrdinalIgnoreCase));
        }
        else if (!hidden.Contains(canonical, StringComparer.OrdinalIgnoreCase))
        {
            hidden.Add(canonical);
        }
        var next = MiniCardLayout.NormalizeHidden(hidden);
        if (next.SequenceEqual(_hiddenCards, StringComparer.OrdinalIgnoreCase)) return;
        _hiddenCards = next;
        RebuildCardRows();
        _cardsChanged?.Invoke();
    }

    public void ResetCards()
    {
        bool changed = !_cardOrder.SequenceEqual(MiniCardLayout.DefaultOrder, StringComparer.OrdinalIgnoreCase) ||
                       _hiddenCards.Count > 0;
        _cardOrder = MiniCardLayout.NormalizeOrder(null);
        _hiddenCards = new List<string>();
        RebuildCardRows();
        if (changed) _cardsChanged?.Invoke();
    }

    private void RebuildCardRows()
    {
        var hidden = new HashSet<string>(_hiddenCards, StringComparer.OrdinalIgnoreCase);
        var rows = new List<SettingsCardRow>(_cardOrder.Count);
        for (int i = 0; i < _cardOrder.Count; i++)
        {
            string key = _cardOrder[i];
            rows.Add(new SettingsCardRow
            {
                Key = key,
                Title = MiniCardLayout.TitleFor(key),
                IsVisible = !hidden.Contains(key),
                CanMoveUp = i > 0,
                CanMoveDown = i < _cardOrder.Count - 1,
            });
        }
        _cardRows = rows;
        OnPropertyChanged(nameof(CardRows));
    }

    public void SyncSpeedDownloadBytes(long bytes)
    {
        long normalized = SpeedTester.NormalizePresetBytes(bytes);
        if (_speedDownloadBytes == normalized) return;
        _speedDownloadBytes = normalized;
        OnPropertyChanged(nameof(SpeedDownloadBytes));
        OnPropertyChanged(nameof(IsSpeedSize5));
        OnPropertyChanged(nameof(IsSpeedSize10));
        OnPropertyChanged(nameof(IsSpeedSize15));
        OnPropertyChanged(nameof(IsSpeedSize25));
        OnPropertyChanged(nameof(SpeedUsageText));
    }

    public void ShowFeatureUnavailable(SettingsFeatureRow? row = null)
    {
        SetNote(PanelFeatureText.NotImplemented, StatusTone.Accent);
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

    public void ClearNote()
    {
        SetNote("", StatusTone.Muted);
    }

    public void SaveTo(UiSettings settings)
    {
        if (settings is null) return;
        settings.ThemeMode = _themeMode;
        settings.SpeedTestSizeBytes = _speedDownloadBytes;
        settings.AlwaysOnTop = _alwaysOnTop;
        settings.TaskbarProgress = _taskbarProgress;
        settings.StartWithWindows = _startWithWindows;
        settings.CloseToTray = _closeToTray;
        settings.StartInTray = _startInTray;
        settings.TrayClickAction = _trayClickAction;
        settings.NotificationsEnabled = _notificationsEnabled;
        settings.NotificationSound = _notificationSound;
        settings.ShowSnooze = _showSnooze;
        settings.FeatureFlags ??= new FeatureFlags();
        settings.FeatureFlags.AutoConnectOnLaunch = _autoConnectOnLaunch;
        settings.FeatureFlags.Snooze = _snoozeFeature;
        settings.FeatureFlags.ScheduledRefresh = _scheduledRefresh;
        settings.ScheduledListRefreshHours = _scheduledListRefreshHours;
        settings.ScheduledHealthTestHours = _scheduledHealthTestHours;
        settings.Hotkey = _hotkey;
        settings.CardOrder = _cardOrder.ToList();
        settings.HiddenCards = _hiddenCards.ToList();
    }

    private static string NormalizeHotkeySetting(string? value)
    {
        string trimmed = (value ?? "").Trim();
        if (trimmed.Length == 0) return "";
        return HotkeyLogic.TryParse(trimmed, out var spec) ? spec.NormalizedText : HotkeyLogic.DefaultText;
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildConnectionAutoRows()
    {
        return new[]
        {
            Row("شبکه های مورداعتماد",
                "قطع اتصال خودکار روی شبکه ناشناس",
                "نیازمند هسته",
                "نیازمند هسته: شناسایی شبکه و فهرست شبکه های مورداعتماد هنوز پیاده سازی نشده است.",
                "trustedNetworks"),
            Row("سیاست اتصال مجدد",
                "همان منطقه، منطقه بعدی یا توقف",
                "نیازمند هسته",
                "نیازمند هسته: انتخاب رفتار اتصال مجدد هنوز پیاده سازی نشده است.",
                "reconnectPolicy"),
        };
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildConnectionTestRows()
    {
        return new[]
        {
            Row("تست آپلود",
                "اندازه گیری سرعت آپلود در تست سرعت",
                "نیازمند هسته",
                "نیازمند هسته: تست آپلود هنوز در هسته پیاده سازی نشده است.",
                "uploadTest"),
            Row("تاخیر زنده",
                "نمایش تاخیر جاری اتصال",
                "نیازمند هسته",
                "نیازمند هسته: اندازه گیری تاخیر زنده هنوز پیاده سازی نشده است.",
                "liveLatency"),
            Row("جزئیات تاخیر",
                "نمایش جداگانه دست دادن و نوسان",
                "نیازمند هسته",
                "نیازمند هسته: دست دادن و نوسان جدا از تاخیر هنوز اندازه گیری نمی شود.",
                "latencyDetails"),
        };
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildConnectionDnsRows()
    {
        return new[]
        {
            Row("DNS دلخواه",
                "تنظیم DNS روی آداپتور تونل",
                "نیازمند هسته",
                "نیازمند هسته: تنظیم DNS دلخواه هنوز پیاده سازی نشده است.",
                "customDns"),
            Row(MainLogic.Ltr("Kill-switch"),
                "متوقف کردن ترافیک هنگام قطع تونل",
                "نیازمند هسته",
                "نیازمند هسته: Kill-switch هنوز در هسته پیاده سازی نشده است.",
                "killSwitch"),
        };
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildConnectionResearchRows()
    {
        return new[]
        {
            Row("فیلتر پورت فوروارد",
                "فیلتر سرورهای دارای پورت فوروارد",
                "نیازمند هسته",
                "نیازمند هسته: فیلد پورت فوروارد در فهرست سرورها خوانده نمی شود.",
                "portForwardFilter"),
            Row("انتخاب پروتکل",
                "AWG یا WireGuard ساده یا پروکسی",
                "نیازمند هسته",
                "نیازمند هسته: انتخاب پروتکل هنوز پیاده سازی نشده است.",
                "protocolSelect"),
            Row("اطلاعات پلن حساب",
                "نمایش وضعیت اشتراک حساب PIA",
                "در حال تحقیق",
                "در حال تحقیق: نیاز به بررسی API حساب PIA.",
                "planInfo"),
            Row("پورت فورواردینگ",
                "دریافت پورت عمومی برای بازی یا آپلود",
                "در حال تحقیق",
                "در حال تحقیق: پورت فورواردینگ نیاز به بررسی API و هسته دارد.",
                "portForwarding"),
            Row(MainLogic.Ltr("Dedicated IP"),
                "نمایش سرور IP اختصاصی حساب",
                "در حال تحقیق",
                "در حال تحقیق: Dedicated IP نیاز به بررسی API حساب دارد.",
                "dedicatedIp"),
            Row(MainLogic.Ltr("Multi-hop"),
                "اتصال از دو سرور پشت سر هم",
                "در حال تحقیق",
                "در حال تحقیق: اتصال Multi-hop نیاز به تغییر هسته دارد.",
                "multiHop"),
            Row(MainLogic.Ltr("MACE"),
                "فیلتر DNS تبلیغات و بدافزار PIA",
                "در حال تحقیق",
                "در حال تحقیق: MACE نیاز به بررسی DNS تونل دارد.",
                "mace"),
            Row("پروکسی PIA",
                "مسیر جایگزین Shadowsocks یا SOCKS5",
                "در حال تحقیق",
                "در حال تحقیق: پروکسی PIA نیاز به بررسی هسته دارد.",
                "piaProxy"),
        };
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildBypassRows()
    {
        return new[]
        {
            Row("برنامه های عبوری",
                "خارج کردن برنامه ها از تونل یا عبور فقط آن ها از تونل",
                "نیازمند هسته",
                "نیازمند هسته: موتور Bypass هنوز انتخاب نشده است. سند امکان سنجی موجود است.",
                "splitTunnelApps"),
            Row("قواعد مسیر و Split tunneling",
                "عبور مستقیم دامنه ها و آدرس های ایران یا سفارشی",
                "در حال تحقیق",
                "در حال تحقیق: قواعد مسیر نیاز به موتور Bypass دارند.",
                "bypassRoutes"),
        };
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildGeneralRows()
    {
        return new[]
        {
            Row("اعلان ویندوز با دکمه",
                "اعلان اتصال و قطع در مرکز اعلان ویندوز با دکمه های عملیات",
                "نیازمند هسته",
                "نیازمند هسته: اعلان ویندوز با دکمه به ثبت AppUserModelID و فعال سازی COM در ویندوز نیاز دارد و هنوز اضافه نشده است.",
                "windowsNotifications"),
        };
    }

    private static IReadOnlyList<SettingsFeatureRow> BuildDataRows()
    {
        return new[]
        {
            Row("خروجی کانفیگ AWG",
                "ساخت فایل conf برای AmneziaWG",
                "نیازمند هسته",
                "نیازمند هسته: خروجی امن کانفیگ با کلید خصوصی هنوز پیاده سازی نشده است.",
                "awgExport"),
        };
    }

    private static SettingsFeatureRow Row(string title, string description, string badge, string tooltip, string flagKey = "")
    {
        return new SettingsFeatureRow
        {
            Title = title,
            Description = description,
            Badge = badge,
            ToolTip = tooltip,
            FlagKey = flagKey,
        };
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
