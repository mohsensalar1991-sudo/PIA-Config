using System.Threading;

namespace PiaConfig;

public enum SessionRenewalOutcome { Renewed, Skipped, NeedsGuidance, RateLimited, Failed, Busy }

public sealed record SessionRenewalResult(
    SessionRenewalOutcome Outcome,
    AccountPanelService.AccountRenewalPlan Plan,
    string GuidanceMessage = "",
    string ErrorCode = "",
    string ErrorMessage = "",
    Exception? Error = null);

/// <summary>Pure policy for silent background token renewal (18h threshold, hourly checks, 429 backoff).</summary>
public static class TokenRenewalPolicy
{
    public const int AutoRenewAgeHours = 18;
    public static readonly TimeSpan AutoRenewAge = TimeSpan.FromHours(AutoRenewAgeHours);
    public static readonly TimeSpan HourlyInterval = TimeSpan.FromHours(1);
    public static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan BusyRetryDelay = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RateLimitBaseDelay = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RateLimitMaxDelay = TimeSpan.FromMinutes(60);
    public const int MaxRateLimitBackoffStep = 5;

    public static bool NeedsAutoRenew(DateTimeOffset? obtainedAtUtc, DateTimeOffset nowUtc)
    {
        if (!obtainedAtUtc.HasValue) return true;
        TimeSpan age = nowUtc - obtainedAtUtc.Value;
        if (age < TimeSpan.Zero) return false;
        return age > AutoRenewAge;
    }

    public static TimeSpan NextInterval(bool rateLimited, int consecutiveRateLimitFailures)
    {
        if (!rateLimited) return HourlyInterval;
        int failures = Math.Max(1, consecutiveRateLimitFailures);
        int step = Math.Min(failures - 1, MaxRateLimitBackoffStep - 1);
        double minutes = RateLimitBaseDelay.TotalMinutes * Math.Pow(2, step);
        var delay = TimeSpan.FromMinutes(minutes);
        return delay > RateLimitMaxDelay ? RateLimitMaxDelay : delay;
    }
}

/// <summary>
/// Shared renewal logic for the manual account button and the silent hourly background task.
/// Passwords and tokens are only passed to the callbacks; they are never logged here.
/// </summary>
public static class SessionRenewalService
{
    public const int ManualMutexTimeoutMs = 30000;
    public const int AutoMutexTimeoutMs = 5000;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<SessionRenewalResult> RenewAsync(
        Credentials? credentials,
        Func<string, PiaClientSession.SessionInfo?> readClientSession,
        Func<string, string, bool> saveToken,
        Func<string, bool> saveSession,
        Func<string, string, Task<string>> fetchToken,
        CancellationToken ct = default)
    {
        if (credentials is null || string.IsNullOrWhiteSpace(credentials.Username))
        {
            return new SessionRenewalResult(
                SessionRenewalOutcome.Skipped,
                AccountPanelService.AccountRenewalPlan.NoPasswordNoClientSession);
        }
        PiaClientSession.SessionInfo? clientSession = string.IsNullOrEmpty(credentials.Password)
            ? readClientSession(credentials.Username)
            : null;
        var plan = AccountPanelService.PlanRenewal(credentials.Username, credentials.Password, clientSession);
        switch (plan)
        {
            case AccountPanelService.AccountRenewalPlan.NoPasswordNoClientSession:
                return new SessionRenewalResult(
                    SessionRenewalOutcome.NeedsGuidance,
                    plan,
                    GuidanceMessage: AccountPanelService.RenewNoPasswordMessage);
            case AccountPanelService.AccountRenewalPlan.ClientSessionMismatch:
                return new SessionRenewalResult(
                    SessionRenewalOutcome.NeedsGuidance,
                    plan,
                    GuidanceMessage: AccountPanelService.RenewClientMismatchMessage);
            case AccountPanelService.AccountRenewalPlan.ClientSession:
                bool applied = AccountPanelService.ApplyClientSessionRenewal(
                    credentials.Username,
                    clientSession,
                    (user, token) => { saveToken(user, token); },
                    user => { saveSession(user); });
                return applied
                    ? new SessionRenewalResult(SessionRenewalOutcome.Renewed, plan)
                    : new SessionRenewalResult(
                        SessionRenewalOutcome.NeedsGuidance,
                        plan,
                        GuidanceMessage: AccountPanelService.RenewNoPasswordMessage);
            default:
                try
                {
                    await fetchToken(credentials.Username, credentials.Password).ConfigureAwait(false);
                    return new SessionRenewalResult(SessionRenewalOutcome.Renewed, plan);
                }
                catch (PiaStepException ex)
                {
                    return new SessionRenewalResult(
                        ex.RateLimited ? SessionRenewalOutcome.RateLimited : SessionRenewalOutcome.Failed,
                        plan,
                        ErrorCode: ex.Code,
                        ErrorMessage: ex.Message,
                        Error: ex);
                }
                catch (OperationCanceledException)
                {
                    return new SessionRenewalResult(
                        SessionRenewalOutcome.Failed,
                        plan,
                        ErrorCode: "PC-2003",
                        ErrorMessage: "token request cancelled");
                }
                catch (Exception ex)
                {
                    return new SessionRenewalResult(
                        SessionRenewalOutcome.Failed,
                        plan,
                        ErrorCode: "PC-8100",
                        ErrorMessage: ex.GetType().Name);
                }
        }
    }

    /// <summary>
    /// Serializes renewal with connect/disconnect (in-process gate plus the shared operation mutex).
    /// Automatic renewal returns Busy instead of waiting when another renewal is already running.
    /// </summary>
    public static async Task<SessionRenewalResult> RenewCoordinatedAsync(
        Credentials? credentials,
        Func<string, PiaClientSession.SessionInfo?> readClientSession,
        Func<string, string, bool> saveToken,
        Func<string, bool> saveSession,
        Func<string, string, Task<string>> fetchToken,
        bool waitForGate,
        int operationMutexTimeoutMs,
        CancellationToken ct = default,
        Func<int, IDisposable?>? acquireOperationMutex = null)
    {
        if (credentials is null || string.IsNullOrWhiteSpace(credentials.Username))
        {
            return new SessionRenewalResult(
                SessionRenewalOutcome.Skipped,
                AccountPanelService.AccountRenewalPlan.NoPasswordNoClientSession);
        }
        bool entered;
        if (waitForGate)
        {
            await Gate.WaitAsync(ct).ConfigureAwait(false);
            entered = true;
        }
        else
        {
            entered = await Gate.WaitAsync(0, ct).ConfigureAwait(false);
        }
        if (!entered)
        {
            return new SessionRenewalResult(
                SessionRenewalOutcome.Busy,
                AccountPanelService.AccountRenewalPlan.Password);
        }
        try
        {
            Func<int, IDisposable?> acquire = acquireOperationMutex ?? (timeoutMs =>
                NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, timeoutMs));
            IDisposable? mutex = await Task.Run(() => acquire(operationMutexTimeoutMs), ct).ConfigureAwait(false);
            if (mutex is null)
            {
                return new SessionRenewalResult(
                    SessionRenewalOutcome.Busy,
                    AccountPanelService.AccountRenewalPlan.Password);
            }
            using (mutex)
            {
                return await RenewAsync(
                    credentials,
                    readClientSession,
                    saveToken,
                    saveSession,
                    fetchToken,
                    ct).ConfigureAwait(false);
            }
        }
        finally
        {
            Gate.Release();
        }
    }
}
