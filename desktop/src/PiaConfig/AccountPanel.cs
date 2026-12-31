using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace PiaConfig;

public static class PanelFeatureText
{
    public const string NotImplemented = "این قابلیت هنوز در هسته پیاده سازی نشده";
}

/// <summary>Pure wording helpers for the Account page in the new panel.</summary>
public static class AccountPanelService
{
    public const string MissingCredentialsMessage = "نام کاربری و رمز عبور را وارد کنید.";
    public const string LoggingInMessage = "در حال بررسی نام کاربری و رمز عبور…";
    public const string LoginSuccessMessage = "ورود موفق بود و رمز به صورت رمزنگاری شده ذخیره شد.";
    public const string SessionSuccessMessage = "ورود با نشست PIA انجام شد.";
    public const string LogoutSuccessMessage = "از حساب خارج شدید.";
    public const string RenewBusyMessage = "در حال بروزرسانی اعتبار…";
    public const string RenewSuccessMessage = "اعتبار نشست بروزرسانی شد.";
    public const string RenewNoPasswordMessage = "رمز عبور در برنامه ذخیره نشده و نشست از کلاینت PIA وارد شده است؛ برای بروزرسانی اعتبار، کلاینت رسمی PIA باید روی همین سیستم وارد باشد، وگرنه یک بار با نام کاربری و رمز وارد شوید.";
    public const string RenewClientMismatchMessage = "نشست کلاینت PIA روی این سیستم مربوط به حساب دیگری است و رمز عبور در برنامه ذخیره نشده؛ برای بروزرسانی اعتبار یک بار با نام کاربری و رمز وارد شوید.";
    public const string RenewFailureMessage = "بروزرسانی اعتبار ناموفق بود.";
    public const string RenewBusyOtherOperationMessage = "عملیات دیگری در حال انجام است؛ چند لحظه بعد دوباره تلاش کنید.";
    public const string RenewButtonText = "بروزرسانی اعتبار";
    public const string RenewButtonToolTip = "بروزرسانی اعتبار نشست PIA";
    public const string SessionExpiredMessage = "اعتبار نشست منقضی شده است.";
    public const string LoginGenericFailureMessage = "خطا در ورود. جزییات در بخش رویدادها ثبت شد.";
    public const string DpapiNote = "رمز و توکن به صورت رمزنگاری شده با DPAPI ذخیره شده اند و فقط مدیران و SYSTEM به آن دسترسی دارند.";
    public const string LoggedOutNote = "پس از خروج، برای اتصال دوباره باید نام کاربری و رمز عبور را وارد کنید.";
    public const string SubscriptionNote = "مدیریت اشتراک و اطلاعات حساب در صفحه رسمی PIA انجام می شود؛ برای دیدن آن با حساب PIA وارد شوید.";
    public const string SubscriptionToolTip = "باز کردن صفحه رسمی حساب PIA در مرورگر";
    public const string SubscriptionBadge = "صفحه رسمی";
    public const string SubscriptionUrl = "https://www.privateinternetaccess.com/account/client-sign-in";
    public const string SubscriptionOpenedMessage = "صفحه رسمی حساب PIA در مرورگر باز شد.";
    public const string SubscriptionOpenFailureMessage = "باز کردن صفحه رسمی حساب PIA ممکن نشد.";

    public static bool IsOfficialSubscriptionUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        string host = uri.Host;
        return host.Equals("privateinternetaccess.com", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".privateinternetaccess.com", StringComparison.OrdinalIgnoreCase);
    }

    public enum AccountRenewalPlan
    {
        Password,
        ClientSession,
        NoPasswordNoClientSession,
        ClientSessionMismatch,
    }

    public static AccountRenewalPlan PlanRenewal(string? username, string? storedPassword, PiaClientSession.SessionInfo? clientSession)
    {
        if (!string.IsNullOrEmpty(storedPassword)) return AccountRenewalPlan.Password;
        if (clientSession is null || string.IsNullOrWhiteSpace(clientSession.Username) ||
            string.IsNullOrWhiteSpace(clientSession.Token))
        {
            return AccountRenewalPlan.NoPasswordNoClientSession;
        }
        if (!string.Equals((username ?? "").Trim(), clientSession.Username.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return AccountRenewalPlan.ClientSessionMismatch;
        }
        return AccountRenewalPlan.ClientSession;
    }

    public static bool ApplyClientSessionRenewal(
        string? username,
        PiaClientSession.SessionInfo? clientSession,
        Action<string, string> saveToken,
        Action<string> saveSession)
    {
        if (saveToken is null || saveSession is null) return false;
        if (PlanRenewal(username, "", clientSession) != AccountRenewalPlan.ClientSession) return false;
        string user = clientSession!.Username.Trim();
        saveToken(user, clientSession.Token);
        saveSession(user);
        return true;
    }

    public static bool IsSessionExpired(DateTimeOffset? obtainedAtUtc, DateTimeOffset nowUtc)
    {
        if (!obtainedAtUtc.HasValue) return false;
        return obtainedAtUtc.Value.Add(TokenStore.MaxTokenAge) <= nowUtc;
    }

    public static string BuildSessionExpiryText(DateTimeOffset? obtainedAtUtc, DateTimeOffset nowUtc)
    {
        if (!obtainedAtUtc.HasValue) return "نامشخص";
        var expires = obtainedAtUtc.Value.Add(TokenStore.MaxTokenAge);
        var remaining = expires - nowUtc;
        if (remaining <= TimeSpan.Zero) return "منقضی شده";
        string expiryText = MainLogic.Ltr(expires.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        if (remaining.TotalHours >= 1)
        {
            long hours = (long)Math.Floor(remaining.TotalHours);
            return "تا " + expiryText + " (" + MainLogic.Ltr(hours.ToString(CultureInfo.InvariantCulture)) + " ساعت دیگر)";
        }
        long minutes = Math.Max(1, (long)Math.Ceiling(remaining.TotalMinutes));
        return "تا " + expiryText + " (" + MainLogic.Ltr(minutes.ToString(CultureInfo.InvariantCulture)) + " دقیقه دیگر)";
    }

    public static bool HasCredentials(string? username, string? password)
    {
        return !string.IsNullOrWhiteSpace(username) && !string.IsNullOrEmpty(password);
    }
}

/// <summary>View model for the Account page of the new panel; the window performs the real login I/O.</summary>
public sealed class AccountPanelViewModel : INotifyPropertyChanged
{
    private bool _loggedIn;
    private bool _busy;
    private string _username = "";
    private string _usernameInput = "";
    private string _sessionExpiryText = "";
    private bool _sessionExpired;
    private DateTimeOffset? _tokenObtainedAtUtc;
    private string _messageText = "";
    private StatusTone _messageTone = StatusTone.Muted;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsLoggedIn => _loggedIn;
    public bool IsLoggedOut => !_loggedIn;
    public bool IsBusy => _busy;
    public string Username => _username;
    public string LoggedInText => _loggedIn && _username.Length > 0 ? "وارد شده اید: " + MainLogic.Ltr(_username) : "";
    public string SessionExpiryText => _sessionExpiryText;
    public string MessageText => _messageText;
    public bool HasMessage => !string.IsNullOrEmpty(_messageText);
    public StatusTone MessageTone => _messageTone;
    public bool CanLogin => !_busy;
    public bool CanSessionImport => !_busy;
    public bool CanLogout => !_busy && _loggedIn;
    public bool CanRenew => !_busy && _loggedIn;
    public bool IsSessionExpired => _sessionExpired;
    public string RenewButtonText => AccountPanelService.RenewButtonText;
    public string RenewButtonToolTip => AccountPanelService.RenewButtonToolTip;
    public string LoginButtonText => _busy ? "در حال بررسی…" : "ورود";
    public string SessionButtonText => "ورود با نشست PIA";
    public string UsernamePlaceholder => "نام کاربری PIA";
    public string PasswordPlaceholder => "رمز عبور";
    public string DpapiNote => AccountPanelService.DpapiNote;
    public string LoggedOutNote => AccountPanelService.LoggedOutNote;
    public string SubscriptionNote => AccountPanelService.SubscriptionNote;
    public string SubscriptionToolTip => AccountPanelService.SubscriptionToolTip;
    public string SubscriptionBadge => AccountPanelService.SubscriptionBadge;

    public string UsernameInput
    {
        get => _usernameInput;
        set => SetField(ref _usernameInput, value ?? "");
    }

    public void SyncLogin(string? username, DateTimeOffset? tokenObtainedAtUtc, DateTimeOffset nowUtc)
    {
        string normalized = (username ?? "").Trim();
        bool nextLoggedIn = normalized.Length > 0;
        bool changed = _loggedIn != nextLoggedIn ||
                       !string.Equals(_username, normalized, StringComparison.OrdinalIgnoreCase);
        _loggedIn = nextLoggedIn;
        _username = normalized;
        _tokenObtainedAtUtc = tokenObtainedAtUtc;
        if (nextLoggedIn)
        {
            _usernameInput = normalized;
            OnPropertyChanged(nameof(UsernameInput));
        }
        string expiry = nextLoggedIn
            ? AccountPanelService.BuildSessionExpiryText(tokenObtainedAtUtc, nowUtc)
            : "";
        if (!string.Equals(_sessionExpiryText, expiry, StringComparison.Ordinal))
        {
            _sessionExpiryText = expiry;
            OnPropertyChanged(nameof(SessionExpiryText));
        }
        bool expired = nextLoggedIn && AccountPanelService.IsSessionExpired(tokenObtainedAtUtc, nowUtc);
        if (_sessionExpired != expired)
        {
            _sessionExpired = expired;
            OnPropertyChanged(nameof(IsSessionExpired));
        }
        if (!changed) return;
        OnPropertyChanged(nameof(IsLoggedIn));
        OnPropertyChanged(nameof(IsLoggedOut));
        OnPropertyChanged(nameof(Username));
        OnPropertyChanged(nameof(LoggedInText));
        RaiseActionState();
    }

    public void RefreshExpiry(DateTimeOffset nowUtc)
    {
        string expiry = _loggedIn
            ? AccountPanelService.BuildSessionExpiryText(_tokenObtainedAtUtc, nowUtc)
            : "";
        if (!string.Equals(_sessionExpiryText, expiry, StringComparison.Ordinal))
        {
            _sessionExpiryText = expiry;
            OnPropertyChanged(nameof(SessionExpiryText));
        }
        bool expired = _loggedIn && AccountPanelService.IsSessionExpired(_tokenObtainedAtUtc, nowUtc);
        if (_sessionExpired != expired)
        {
            _sessionExpired = expired;
            OnPropertyChanged(nameof(IsSessionExpired));
        }
    }

    public void SetBusy(bool busy)
    {
        if (!SetField(ref _busy, busy)) return;
        OnPropertyChanged(nameof(IsBusy));
        RaiseActionState();
    }

    public void SetMessage(string? text, StatusTone tone = StatusTone.Muted)
    {
        string normalized = text ?? "";
        if (!string.Equals(_messageText, normalized, StringComparison.Ordinal))
        {
            _messageText = normalized;
            OnPropertyChanged(nameof(MessageText));
            OnPropertyChanged(nameof(HasMessage));
        }
        if (_messageTone != tone)
        {
            _messageTone = tone;
            OnPropertyChanged(nameof(MessageTone));
        }
    }

    public void ShowSubscriptionLinkFailed()
    {
        SetMessage(AccountPanelService.SubscriptionOpenFailureMessage, StatusTone.Error);
    }

    private void RaiseActionState()
    {
        OnPropertyChanged(nameof(CanLogin));
        OnPropertyChanged(nameof(CanSessionImport));
        OnPropertyChanged(nameof(CanLogout));
        OnPropertyChanged(nameof(CanRenew));
        OnPropertyChanged(nameof(LoginButtonText));
        OnPropertyChanged(nameof(SessionButtonText));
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
