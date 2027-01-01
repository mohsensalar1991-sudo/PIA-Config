using System.Buffers.Binary;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PiaConfig.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;
    private static readonly List<string> _failedChecks = new();

    private static void Check(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        else
        {
            _failed++;
            _failedChecks.Add(name);
            Console.WriteLine("FAIL " + name);
        }
    }

    [STAThread]
    private static int Main()
    {
        TestX25519();
        TestConfigBuilder();
        TestServerListParsing();
        TestLoginEndpointLogic();
        TestUiImprovements();
        TestDpapi();
        TestPsQuote();
        TestCertHostMatch();
        TestNativeServiceQuery();
        TestLeftoverWintunAdapter();
        TestConnectReadiness();
        TestHomeLogic();
        TestUpstreamTunnelDetection();
        TestSettingsStore();
        TestAutomationLogic();
        TestAutomationStateStore();
        TestWindowPlacement();
        TestTrayLogic();
        TestServerNaming();
        TestStableFavorites();
        TestTunnelMonitorLogic();
        TestBug0023MonitorDisconnectRace();
        TestTunnelStatsAndProbePolicy();
        TestDeadServerAndIdleTunnelHealth();
        TestMonitorProbeBaselineSequence();
        TestIdleTransientErrorAndDeadServerAfterAlive();
        TestDnsProbeBypassesResolverCache();
        TestProbeDiagnosticsAndDnsRetries();
        TestTrayExitLeaseMutex();
        TestBug001LeaseHeartbeatRecheck();
        TestA05DetachPersistence();
        TestOwnerBoundaryAndStartTolerance();
        TestLeaseValidationAndMutexGaps();
        TestRecoveryDecisionMatrixGaps();
        TestWatchdogCoverageGaps();
        TestWatchdogDetachedLiveness();
        TestRouteDnsAndEndpointLogicGaps();
        TestNativeNetworkOperations();
        TestNativeNetworkFailureReporting();
        TestAuditHardening();
        TestIpv6LeakProtection();
        TestCorruptedStateRecovery();
        TestLeaseValidationAndQuarantine();
        TestProcessIdentityAndLeaseUpdate();
        TestLeaseMutexContentionAndTimeout();
        TestHeartbeatConcurrency();
        TestWatchdogLogic();
        TestWatchdogTaskXml();
        TestNamedMutexGuard();
        TestTrayIconFactory();
        TestMainLogic();
        TestMainWindowService();
        TestUiThemeBase();
        TestRtlNonMirroring();
        TestGroup7Components();
        TestFlagIcons();
        TestMainWindowConstruction();
        TestMiniHomeViewModel();
        TestMiniHomeCards();
        TestServerCard();
        TestIpCardValues();
        TestServerPanel();
        TestServerComparison();
        TestPanelPages();
        TestSessionRenewal();
        TestAutoTokenRenewal();
        TestMiniHomeWindow();
        TestMiniHomeWindowBehaviors();
        RunServerListPerformanceBenchmark();
        TestHealthLogic();
        TestTemporaryRouteManager();
        TestOutsideTunnelTestRoutes();
        TestSpeedLogic();
        TestServerListRefreshLogic();
        TestReadOnlyTimingDiagnostics();
        if (Environment.GetEnvironmentVariable("PIACONFIG_RUN_HEALTH_INTEGRATION") == "1")
        {
            RunHealthIntegration();
        }
        if (Environment.GetEnvironmentVariable("PIACONFIG_RUN_SPEED_INTEGRATION") == "1")
        {
            RunSpeedIntegration();
        }
        if (Environment.GetEnvironmentVariable("PIACONFIG_RUN_NATIVE_NETWORK_INTEGRATION") == "1")
        {
            RunNativeNetworkIntegration();
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PIACONFIG_MINI_SCREENSHOT_DIR")))
        {
            RunMiniHomeScreenshots();
        }
        TestFixedWindowSize();
        TestPowerAndHeroStability();
        TestFlagSizingSpacing();
        TestFooterArrowState();
        TestAccentBars();

        foreach (string failedCheck in _failedChecks)
        {
            Console.WriteLine("FAILED CHECK: " + failedCheck);
        }
        Console.WriteLine($"Tests: {_passed} passed, {_failed} failed");
        if (_failed == 0) Console.WriteLine("ALL TESTS PASSED");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestX25519()
    {
        var alicePriv = Convert.FromHexString("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
        var alicePubExpected = "8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a";
        var bobPriv = Convert.FromHexString("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");
        var bobPubExpected = "de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f";
        var sharedExpected = "4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742";

        var alicePub = X25519.ScalarMult(alicePriv, X25519.BasePoint());
        var bobPub = X25519.ScalarMult(bobPriv, X25519.BasePoint());
        Check(Convert.ToHexString(alicePub).ToLowerInvariant() == alicePubExpected, "X25519 Alice public key (RFC 7748)");
        Check(Convert.ToHexString(bobPub).ToLowerInvariant() == bobPubExpected, "X25519 Bob public key (RFC 7748)");
        var s1 = X25519.ScalarMult(alicePriv, bobPub);
        var s2 = X25519.ScalarMult(bobPriv, alicePub);
        Check(Convert.ToHexString(s1).ToLowerInvariant() == sharedExpected, "X25519 shared secret (Alice)");
        Check(Convert.ToHexString(s2).ToLowerInvariant() == sharedExpected, "X25519 shared secret (Bob)");

        var pair = X25519.GenerateKeyPair();
        var pubFromPriv = X25519.PublicKeyFromPrivateBase64(pair.PrivateKeyBase64);
        Check(pubFromPriv == pair.PublicKeyBase64, "X25519 generated keypair public matches private");
        Check(Convert.FromBase64String(pair.PrivateKeyBase64).Length == 32, "X25519 private key is 32 bytes");
        Check(Convert.FromBase64String(pair.PublicKeyBase64).Length == 32, "X25519 public key is 32 bytes");
    }

    private static void TestConfigBuilder()
    {
        var resp = new AwgKeyResponse
        {
            PeerIp = "10.107.4.142",
            ServerKey = "c2VydmVyS2V5c2VydmVyS2V5c2VydmVyS2V5c2VydmVyS2V5MQ==",
            ServerIp = "147.90.21.29",
            ServerPort = 1338,
            DnsServers = new List<string> { "10.0.0.243", "10.0.0.242" },
            Obfuscation = new Dictionary<string, string>
            {
                ["jc"] = "5", ["jmin"] = "25", ["jmax"] = "100",
                ["s1"] = "5", ["s2"] = "3",
                ["h1"] = "1234567891", ["h2"] = "1234567892", ["h3"] = "1234567893", ["h4"] = "1234567894",
            },
        };
        var built = ConfigBuilder.Build(resp, "cHJpdmF0ZWtleXByaXZhdGVrZXlwcml2YXRla2V5cHJpdmF0ZTE=");
        var t = built.Text;
        Check(t.Contains("PrivateKey = cHJpdmF0ZWtleXByaXZhdGVrZXlwcml2YXRla2V5cHJpdmF0ZTE="), "Config contains private key");
        Check(t.Contains("Address = 10.107.4.142/32"), "Config Address from peer_ip");
        Check(t.Contains("DNS = 10.0.0.243, 10.0.0.242"), "Config DNS servers");
        Check(t.Contains("Jc = 5") && t.Contains("Jmin = 25") && t.Contains("Jmax = 100"), "Config junk packet parameters");
        Check(t.Contains("S1 = 5") && t.Contains("S2 = 3"), "Config S1/S2 parameters");
        Check(t.Contains("H1 = 1234567891") && t.Contains("H4 = 1234567894"), "Config H1..H4 parameters");
        Check(t.Contains("Table = off"), "Config uses Table = off (option B)");
        Check(t.Contains("AllowedIPs = 0.0.0.0/1, 128.0.0.0/1"), "Config uses split /1 routes (no kill-switch)");
        Check(t.Contains("Endpoint = 147.90.21.29:1338"), "Config Endpoint");
        Check(t.Contains("PersistentKeepalive = 25"), "Config PersistentKeepalive");
        Check(built.UnexpectedObfuscationKeys.Count == 0, "Config has no unexpected AWG keys for known response");

        var withExtra = new AwgKeyResponse
        {
            PeerIp = resp.PeerIp, ServerKey = resp.ServerKey, ServerIp = resp.ServerIp, ServerPort = resp.ServerPort,
            DnsServers = resp.DnsServers,
            Obfuscation = new Dictionary<string, string>(resp.Obfuscation) { ["future_param"] = "zzz" },
        };
        var built2 = ConfigBuilder.Build(withExtra, "cHJpdmF0ZWtleXByaXZhdGVrZXlwcml2YXRla2V5cHJpdmF0ZTE=");
        Check(built2.UnexpectedObfuscationKeys.Contains("future_param"), "Config reports unknown AWG parameter");
        Check(!built2.Text.Contains("zzz"), "Config does not write unknown AWG parameter into conf");
    }

    private static void TestServerListParsing()
    {
        var sample = "{\"regions\":[" +
                     "{\"id\":\"us_california\",\"name\":\"US California\",\"country\":\"US\",\"geo\":false,\"servers\":{\"wg\":[{\"ip\":\"1.1.1.1\",\"cn\":\"wg-cn\"}],\"awg\":[{\"ip\":\"147.90.21.29\",\"cn\":\"Server-11338-4a\",\"port\":1338},{\"ip\":\"147.90.21.30\",\"cn\":\"Server-11338-4b\"}]}}," +
                     "{\"id\":\"no_awg\",\"name\":\"No AWG\",\"country\":\"NL\",\"geo\":true,\"servers\":{\"wg\":[{\"ip\":\"2.2.2.2\",\"cn\":\"wg2\"}]}}" +
                     "]}\nSIGNATURELINE1\nSIGNATURELINE2";
        var regions = PiaApi.ParseServerList(sample);
        Check(regions.Count == 2, "Serverlist parses all regions");
        var ca = regions.FirstOrDefault(r => r.Id == "us_california");
        Check(ca != null && ca.AwgServers.Count == 2, "Serverlist parses AWG servers");
        Check(ca != null && ca.AwgServers[0].Ip == "147.90.21.29" && ca.AwgServers[0].Cn == "Server-11338-4a" && ca.AwgServers[0].Port == 1338, "Serverlist AWG entry fields");
        Check(ca != null && ca.AwgServers[1].Port == 1338, "Serverlist AWG entry default port");
        var noAwg = regions.FirstOrDefault(r => r.Id == "no_awg");
        Check(noAwg != null && noAwg.AwgServers.Count == 0 && noAwg.Geo, "Serverlist region without AWG");
    }

    private static void TestLoginEndpointLogic()
    {
        var sample = "{\"regions\":[" +
                     "{\"id\":\"lu\",\"name\":\"Luxembourg\",\"country\":\"LU\",\"geo\":true,\"servers\":{\"meta\":[{\"ip\":\"45.132.195.35\",\"cn\":\"Server-12692-0a\"},{\"ip\":\"45.132.195.244\",\"cn\":\"Server-12691-0a\"}],\"awg\":[{\"ip\":\"147.90.21.29\",\"cn\":\"Server-11338-4a\",\"port\":1338}]}}," +
                     "{\"id\":\"single\",\"name\":\"Single\",\"country\":\"XX\",\"servers\":{\"meta\":{\"ip\":\"1.2.3.4\",\"cn\":\"Server-1-0a\"}}}" +
                     "]}\nSIGNATURE";
        var regions = PiaApi.ParseServerList(sample);
        var lu = regions.FirstOrDefault(r => r.Id == "lu");
        Check(lu != null && lu.MetaServers.Count == 2, "Serverlist parses meta servers array");
        Check(lu != null && lu.MetaServers[0].Ip == "45.132.195.35" && lu.MetaServers[0].Cn == "Server-12692-0a", "Serverlist meta entry fields");
        Check(lu != null && lu.AwgServers.Count == 1, "Serverlist still parses AWG servers with meta present");
        var single = regions.FirstOrDefault(r => r.Id == "single");
        Check(single != null && single.MetaServers.Count == 1 && single.MetaServers[0].Ip == "1.2.3.4", "Serverlist parses single meta object");

        var picked = PiaApi.SelectMetaEndpoints(regions, 2);
        Check(picked.Count == 2 && picked[0].Ip == "45.132.195.35" && picked[1].Ip == "45.132.195.244", "SelectMetaEndpoints limits and keeps order");
        var deduped = PiaApi.SelectMetaEndpoints(new[]
        {
            new RegionInfo { Id = "a", MetaServers = new List<MetaServer> { new("1.1.1.1", "Server-1"), new("1.1.1.1", "Server-1") } },
            new RegionInfo { Id = "b", MetaServers = new List<MetaServer> { new("2.2.2.2", "Server-2"), new("", "Server-3") } },
        }, 5);
        Check(deduped.Count == 2 && deduped[1].Ip == "2.2.2.2", "SelectMetaEndpoints dedupes and skips empty entries");
        Check(PiaApi.SelectMetaEndpoints(regions, 0).Count == 0, "SelectMetaEndpoints max 0 returns empty");

        Check(PiaApi.TryExtractToken("{\"token\":\"abc123\"}") == "abc123", "TryExtractToken parses token");
        Check(PiaApi.TryExtractToken("{\"token\":\"\"}") == null, "TryExtractToken rejects empty token");
        Check(PiaApi.TryExtractToken("{\"other\":1}") == null, "TryExtractToken rejects missing token");
        Check(PiaApi.TryExtractToken("not json") == null, "TryExtractToken rejects invalid JSON");

        var validAccount = "{\"username\":\"p6658527\",\"token\":\"tok-128\",\"loggedIn\":true,\"password\":\"\"}";
        var parsed = PiaClientSession.ParseAccountJson(validAccount, out var err);
        Check(parsed != null && parsed.Username == "p6658527" && parsed.Token == "tok-128" && err == "", "PiaClientSession parses account.json");
        Check(PiaClientSession.ParseAccountJson("{\"username\":\"u\",\"token\":\"t\",\"loggedIn\":false}", out _) == null, "PiaClientSession rejects logged-out account");
        Check(PiaClientSession.ParseAccountJson("{\"username\":\"u\",\"token\":\"\"}", out _) == null, "PiaClientSession rejects missing token");
        Check(PiaClientSession.ParseAccountJson("bad json", out var badJsonErr) == null && badJsonErr.Length > 0, "PiaClientSession rejects invalid JSON");
        Check(PiaClientSession.TryRead(Path.Combine(Path.GetTempPath(), "no-such-pia-account-" + Guid.NewGuid().ToString("N") + ".json"), out var missingErr) == null && missingErr.Length > 0, "PiaClientSession TryRead reports missing file");
    }

    private static void TestUiImprovements()
    {
        // sorting modes, country filter, latency buckets
        var regionUs = new RegionInfo { Id = "us_california", Name = "US California", Country = "US", AwgServers = new List<ServerEntry> { new("1.1.1.1", "a", 1338), new("1.1.1.2", "a2", 1338) } };
        var regionTr = new RegionInfo { Id = "tr", Name = "Turkey", Country = "TR", AwgServers = new List<ServerEntry> { new("2.2.2.1", "b", 1338) } };
        var regionDe = new RegionInfo { Id = "de_berlin", Name = "DE Berlin", Country = "DE", AwgServers = new List<ServerEntry> { new("3.3.3.1", "c", 1338) } };
        var targets = new List<ServerTarget>
        {
            new() { Region = regionUs, Server = regionUs.AwgServers[0] },
            new() { Region = regionTr, Server = regionTr.AwgServers[0] },
            new() { Region = regionDe, Server = regionDe.AwgServers[0] },
        };
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targets[0].Key] = new ServerHealthRecord { ServerKey = targets[0].Key, Healthy = true, LatencyMs = 420, TestedAtUtc = now, DownloadMbps = 55 },
            [targets[1].Key] = new ServerHealthRecord { ServerKey = targets[1].Key, Healthy = true, LatencyMs = 120, TestedAtUtc = now, DownloadMbps = 20 },
            [targets[2].Key] = new ServerHealthRecord { ServerKey = targets[2].Key, Healthy = true, LatencyMs = 250, TestedAtUtc = now, DownloadMbps = 80 },
        };
        var byLatency = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Latency);
        Check(byLatency[0].Key == targets[1].Key && byLatency[1].Key == targets[2].Key && byLatency[2].Key == targets[0].Key, "Sort lateness ascending mode orders by latency");
        var bySpeed = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Speed, descending: true);
        Check(bySpeed[0].Key == targets[2].Key && bySpeed[1].Key == targets[0].Key && bySpeed[2].Key == targets[1].Key, "Sort speed mode orders by download speed");
        var bySpeedAsc = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Speed);
        Check(bySpeedAsc[0].Key == targets[1].Key && bySpeedAsc[2].Key == targets[2].Key, "Sort speed ascending orders slowest first");
        var byCountry = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Country);
        Check(byCountry[0].Country == "DE" && byCountry[1].Country == "TR" && byCountry[2].Country == "US", "Sort country mode groups by country");
        var byRegion = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Region);
        Check(byRegion[0].RegionId == "de_berlin" && byRegion[1].RegionId == "tr" && byRegion[2].RegionId == "us_california", "Sort region mode orders by region name");
        Check(ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown).Count == 3, "Sort default overload still works");

        var favRecords = new Dictionary<string, ServerHealthRecord>(records, StringComparer.OrdinalIgnoreCase);
        var favFirst = ServerHealthLogic.SortForDisplay(targets, favRecords, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Favorites, new[] { "tr" });
        Check(favFirst[0].RegionId == "tr", "Sort favorites mode puts favorite regions first");
        var favLast = ServerHealthLogic.SortForDisplay(targets, favRecords, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Favorites, new[] { "tr" }, descending: true);
        Check(favLast[^1].RegionId == "tr", "Sort favorites descending puts favorite regions last");
        var byServer = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Server);
        Check(byServer[0].Server.Ip == "1.1.1.1" && byServer[1].Server.Ip == "2.2.2.1" && byServer[2].Server.Ip == "3.3.3.1", "Sort server mode orders by IP address");
        var byServerDesc = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Server, descending: true);
        Check(byServerDesc[0].Server.Ip == "3.3.3.1" && byServerDesc[2].Server.Ip == "1.1.1.1", "Sort server descending reverses IP order");
        var byLastTestDesc = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.LastTest, descending: true);
        Check(byLastTestDesc.Count == 3, "Sort last test descending returns all targets");
        var byLatencyDesc = ServerHealthLogic.SortForDisplay(targets, records, now, ServerHealthLogic.FailureCooldown, ServerSortMode.Latency, descending: true);
        Check(byLatencyDesc[0].Key == targets[0].Key, "Sort latency descending orders slowest first");

        var countryFiltered = MainLogic.FilterServerTargets(targets, "", false, Array.Empty<string>(), "TR");
        Check(countryFiltered.Count == 1 && countryFiltered[0].RegionId == "tr", "Country filter keeps only selected country");
        var options = MainLogic.BuildCountryOptions(targets);
        Check(options.Count == 4 && options[0].Code == "" && options.Any(o => o.Code == "TR" && o.Label == "Turkey (ترکیه)"), "Country options list has all-countries entry and English + Persian names");
        Check(options.Any(o => o.Code == "TR" && o.EnglishName == "Turkey" && o.PersianName == "ترکیه"), "Country options expose English and Persian search names");
        var searchByPersian = MainLogic.FilterCountryOptions(options, "ترکیه");
        Check(searchByPersian.Count == 1 && searchByPersian[0].Code == "TR", "Country list search matches Persian name");
        var searchByEnglish = MainLogic.FilterCountryOptions(options, "germ");
        Check(searchByEnglish.Count == 1 && searchByEnglish[0].Code == "DE", "Country list search matches English name");
        var searchByCode = MainLogic.FilterCountryOptions(options, "us");
        Check(searchByCode.Any(o => o.Code == "US"), "Country list search matches country code");
        Check(MainLogic.FilterCountryOptions(options, "").Count == options.Count, "Country list search empty keeps all options");
        Check(MainLogic.FilterServerTargets(targets, "ترکیه", false, Array.Empty<string>()).Single().RegionId == "tr", "Server search matches Persian country name");
        Check(MainLogic.FilterServerTargets(targets, "germany", false, Array.Empty<string>()).Single().RegionId == "de_berlin", "Server search matches English country name");
        Check(MainLogic.LatencyBucket(100) == 0 && MainLogic.LatencyBucket(220) == 1 && MainLogic.LatencyBucket(450) == 2 && MainLogic.LatencyBucket(700) == 3 && MainLogic.LatencyBucket(1200) == 4, "Latency color buckets use thresholds");
        Check(MainLogic.LatencyBucket(0) == -1, "Latency bucket ignores zero latency");
        Check(MainLogic.RegionDisplayName(targets[1]) == "Turkey", "Region display name prefers region name");
        Check(MainLogic.RegionDisplayName(new ServerTarget { Region = new RegionInfo { Id = "nl_amsterdam", Name = "" } }) == "NL Amsterdam", "Region display name cleans region id fallback");
        Check(MainLogic.RegionDisplayName(new ServerTarget { Region = new RegionInfo { Id = "us_west", Name = "us_west" } }) == "US West", "Region display name title-cases lowercase ids");
        Check(MainLogic.CleanRegionName("de_berlin") == "DE Berlin", "Region display name replaces underscores");
        Check(MainLogic.CleanRegionName("US California") == "US California", "Region display name keeps existing capitalization");
        var lightThemeCheck = UiTheme.LoadThemeResources(UiThemeMode.Light);
        var darkThemeCheck = UiTheme.LoadThemeResources(UiThemeMode.Dark);
        Check(lightThemeCheck.Contains("UiFontFamily") && lightThemeCheck.MergedDictionaries.Count == 2 &&
              darkThemeCheck.Contains("UiFontFamily") && darkThemeCheck.MergedDictionaries.Count == 2,
            "Unified UI theme resources load");
        Check(UiTheme.NormalizeThemeMode("LIGHT") == "light" && UiTheme.NormalizeThemeMode("bogus") == "auto" &&
              UiTheme.ResolveThemeMode("dark") == UiThemeMode.Dark &&
              UiTheme.ResolveThemeMode("light") == UiThemeMode.Light &&
              UiTheme.ResolveThemeMode("auto") == UiTheme.DetectSystemTheme(),
            "UiTheme resolves explicit and automatic theme modes");
        Check(AppToast.ShouldShowToast(null) && AppToast.ShouldShowToast(new UiSettings()) &&
              !AppToast.ShouldShowToast(new UiSettings { NotificationsEnabled = false }),
            "AppToast respects the notification setting");

        // important events filter and Persian descriptions
        var lines = new[]
        {
            "2026-12-25T08:16:33.995Z [WARN] [PC-8112] tunnel health probe failed (1/2) public_ip=null",
            "2026-12-25T08:00:52.587Z [INFO] [PC-3100] connected exit_ip=163.5.90.73",
            "2026-12-25T08:20:13.203Z [ERR] [PC-3006] tunnel verification timed out (no handshake/traffic within 25s)",
            "2026-12-25T08:46:01.949Z [INFO] [PC-1010] connect requested region=us_washington_dc",
            "2026-12-25T08:57:00.000Z [INFO] [PC-8130] tunnel monitor check requested: network address change",
            "2026-12-25T07:57:22.094Z [INFO] [PC-2003] token request succeeded via www.piaproxy.net",
        };
        var events = ImportantEvents.SelectImportant(lines, 50);
        Check(events.Count == 4, "ImportantEvents keeps only significant lines");
        Check(events.Any(e => e.Code == "PC-3006" && e.Level == "ERR" && e.Text.Contains("تایید اتصال")), "ImportantEvents maps tunnel timeout to Persian");
        Check(events.Any(e => e.Code == "PC-3100" && e.Text.Contains("163.5.90.73")), "ImportantEvents keeps exit IP in connected event");
        Check(events.Any(e => e.Code == "PC-1010" && e.Text.Contains("United States") && e.Text.Contains("Washington") &&
                              !e.Text.Contains("us_washington_dc") && !e.Text.Contains('_')),
            "ImportantEvents describes connect request with readable server name");
        Check(events.Any(e => e.Code == "PC-2003" && e.Text.Contains("www.piaproxy.net")), "ImportantEvents describes login endpoint");
        Check(!events.Any(e => e.Code == "PC-8112"), "ImportantEvents skips noisy probe warnings");
        Check(!events.Any(e => e.Code == "PC-8130"), "ImportantEvents skips monitor check spam");
        Check(events[0].TimeUtc > events[events.Count - 1].TimeUtc, "ImportantEvents returns newest first");
        var reconnectEvents = ImportantEvents.SelectImportant(new[]
        {
            "2026-12-25T08:15:00.000Z [WARN] [PC-8120] tunnel monitor: reconnecting reason=dead-server region=us_washington_dc previous_server=1.1.1.1",
            "2026-12-25T08:16:33.995Z [WARN] [PC-8115] tunnel drop diagnostic source=monitor reason=dead-server region=us_washington_dc server_ip=1.1.1.1",
        }, 10);
        Check(reconnectEvents.Count == 2 &&
              reconnectEvents.Any(e => e.Code == "PC-8120" && e.Text.Contains("United States") && e.Text.Contains("Washington") && !e.Text.Contains("us_washington_dc")) &&
              reconnectEvents.Any(e => e.Code == "PC-8115" && e.Text.Contains("United States") && !e.Text.Contains("us_washington_dc") && e.Text.Contains("dead-server")),
            "ImportantEvents shows server names instead of raw region ids in reconnect and drop events");
        var dropLogs = ImportantEvents.SelectImportant(new[]
        {
            "2026-12-25T08:16:33.995Z [WARN] [PC-8115] tunnel drop diagnostic source=monitor reason=dead-server verdict=DeadServer",
            "2026-12-25T08:16:33.995Z [WARN] [PC-8242] watchdog cleanup diagnostic source=watchdog reason=detached-dead-server;third-consecutive-failed-tick",
        }, 10);
        Check(dropLogs.Count == 2 && dropLogs.Any(e => e.Code == "PC-8115" && e.Text.Contains("dead-server")) &&
              dropLogs.Any(e => e.Code == "PC-8242" && e.Text.Contains("detached-dead-server")),
            "ImportantEvents shows drop diagnostic reasons");
        var streamEvents = ImportantEvents.SelectImportant(new[]
        {
            "2026-12-25T08:46:01.949Z [INFO] [PC-1010] connect requested region=us_so",
        }, 10);
        Check(streamEvents.Count == 1 &&
              streamEvents[0].Text.Contains("United States") &&
              streamEvents[0].Text.Contains(ImportantEvents.Ltr("Stream+")) &&
              !streamEvents[0].Text.Contains("us_so") &&
              ImportantEvents.FormatServerLabel("Turkey - Istanbul 1 - Stream+") ==
              ImportantEvents.Ltr("Turkey - Istanbul 1") + " - " + ImportantEvents.Ltr("Stream+"),
            "ImportantEvents isolates Stream+ in server names with proper LTR direction");

        var upstreamEvents = ImportantEvents.SelectImportant(new[]
        {
            "2027-01-01T10:00:00.000Z [INFO] [PC-1021] via upstream VPN adapter=Hiddify TUN 2 ifIndex=27",
        }, 10);
        Check(upstreamEvents.Count == 1 && upstreamEvents[0].Code == "PC-1021" &&
              upstreamEvents[0].Text.Contains("VPN دیگر") && upstreamEvents[0].Text.Contains("Hiddify TUN 2") &&
              !upstreamEvents[0].Text.Contains("ifIndex"),
            "ImportantEvents describes the upstream VPN adapter event");

        // user messages
        Check(UserMessages.PersianError("ERROR PC-3006: tunnel verification timed out").Contains("تایید اتصال"), "UserMessages maps PC-3006");
        Check(UserMessages.PersianError("ERROR PC-3006: tunnel verification timed out") ==
              "تایید اتصال تونل ناموفق بود و پاسخی از تونل دریافت نشد. اگر VPN دیگری روشن است، مطمئن شوید در حالت TUN وصل است و دوباره تلاش کنید.",
            "UserMessages PC-3006 suggests enabling an upstream TUN VPN");
        Check(UserMessages.PersianError("ERROR PC-4001: previous leftovers").Contains("پاکسازی"), "UserMessages maps PC-4001");
        Check(UserMessages.PersianError("WARNING PC-4020: not fully disconnected").Contains("قطع اتصال"), "UserMessages maps PC-4020");
        Check(UserMessages.LoginFailure(new PiaStepException("PC-2003", "invalid username or password")).Contains("نام کاربری"), "LoginFailure maps invalid credentials");
        Check(UserMessages.LoginFailure(new PiaStepException("PC-2003", "token request failed on all endpoints")).Contains("اتصال به سرورهای ورود"), "LoginFailure maps network failure");
        Check(UserMessages.SessionImportError("PIA client account.json was not found at C").Contains("پیدا نشد"), "SessionImportError maps missing file");
    }

    private static void TestDpapi()
    {
        try
        {
            var secret = Encoding.UTF8.GetBytes("test-secret-123-!@#");
            var enc = Dpapi.Protect(secret);
            var dec = Dpapi.Unprotect(enc);
            Check(dec.SequenceEqual(secret), "DPAPI round trip");
            Check(!enc.SequenceEqual(secret), "DPAPI output differs from plaintext");
        }
        catch (Exception ex)
        {
            Check(false, "DPAPI round trip threw " + ex.GetType().Name);
        }
    }

    private static void TestPsQuote()
    {
        Check(Ps.Quote("abc") == "'abc'", "Ps.Quote plain");
        Check(Ps.Quote("a'b") == "'a''b'", "Ps.Quote escapes single quote");
    }

    private static void TestCertHostMatch()
    {
        try
        {
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest("CN=ignored", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName("Server-123-abc");
            san.AddDnsName("*.wild.example");
            req.CertificateExtensions.Add(san.Build());
            using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            Check(PiaApi.CertMatchesHost(cert, "Server-123-abc"), "CertMatchesHost exact SAN match");
            Check(!PiaApi.CertMatchesHost(cert, "server-999-xyz"), "CertMatchesHost mismatch");
            Check(PiaApi.CertMatchesHost(cert, "a.wild.example"), "CertMatchesHost wildcard");
            Check(!PiaApi.CertMatchesHost(cert, "a.b.wild.example"), "CertMatchesHost wildcard single label");
        }
        catch (Exception ex)
        {
            Check(false, "CertMatchesHost test threw " + ex.GetType().Name);
        }
    }

    private static void TestNativeServiceQuery()
    {
        var eventLog = ServiceManager.NativeQuery("EventLog");
        Check(eventLog.Exists, "NativeQuery finds the EventLog service");
        Check(eventLog.Running, "NativeQuery reports EventLog running");
        var missing = ServiceManager.NativeQuery("PiaConfigNoSuchServiceXyz");
        Check(!missing.Exists && !missing.Running, "NativeQuery reports missing service");
    }

    private static void TestLeftoverWintunAdapter()
    {
        var ghost = new AdapterInfo
        {
            Name = ServiceManager.TunnelName,
            Description = "WireGuard Tunnel",
            Status = "Disconnected",
            IfIndex = 0,
        };
        var liveUp = new AdapterInfo
        {
            Name = ServiceManager.TunnelName,
            Description = "WireGuard Tunnel",
            Status = "Up",
            IfIndex = 12,
        };
        var liveDown = new AdapterInfo
        {
            Name = ServiceManager.TunnelName,
            Description = "WireGuard Tunnel",
            Status = "Disconnected",
            IfIndex = 18,
        };
        var liveDisabled = new AdapterInfo
        {
            Name = ServiceManager.TunnelName,
            Description = "WireGuard Tunnel",
            Status = "Disabled",
            IfIndex = 0,
        };
        Check(TunnelAdapterClassifier.IsGhostTunnelPnpDevice(ghost), "Ghost Wintun PnP device is detected");
        Check(!TunnelAdapterClassifier.IsLiveTunnelAdapter(ghost), "Ghost Wintun PnP device is not a live tunnel adapter");
        Check(!TunnelAdapterClassifier.IsGhostTunnelPnpDevice(liveUp) && TunnelAdapterClassifier.IsLiveTunnelAdapter(liveUp),
            "Live Up tunnel adapter is present");
        Check(!TunnelAdapterClassifier.IsGhostTunnelPnpDevice(liveDown) && TunnelAdapterClassifier.IsLiveTunnelAdapter(liveDown),
            "Live Down tunnel adapter is not counted as gone");
        Check(!TunnelAdapterClassifier.IsGhostTunnelPnpDevice(liveDisabled) && TunnelAdapterClassifier.IsLiveTunnelAdapter(liveDisabled),
            "Live Disabled tunnel adapter is not counted as gone");
        var otherName = new AdapterInfo { Name = ServiceManager.TunnelName + "2", Description = "WireGuard Tunnel", Status = "Disconnected", IfIndex = 0 };
        var otherDescription = new AdapterInfo { Name = ServiceManager.TunnelName, Description = "Intel(R) Ethernet", Status = "Disconnected", IfIndex = 0 };
        Check(!TunnelAdapterClassifier.IsGhostTunnelPnpDevice(otherName) && !TunnelAdapterClassifier.IsLiveTunnelAdapter(otherName),
            "Ghost filtering requires the exact PIAConfigTunnel name");
        Check(!TunnelAdapterClassifier.IsGhostTunnelPnpDevice(otherDescription) && TunnelAdapterClassifier.IsLiveTunnelAdapter(otherDescription),
            "Ghost filtering requires the Wintun/WireGuard description");
        Check(TunnelAdapterClassifier.LiveAdapters(new[] { ghost, liveDown, liveDisabled }).Count == 2,
            "LiveAdapters filters only the ghost device");

        var ghostOnly = new SystemState { Adapters = new List<AdapterInfo> { ghost } };
        Check(NetworkOps.CurrentTunnelIfIndex(ghostOnly) == 0, "Ghost adapter has no live tunnel ifIndex");
        Check(!NetworkOps.HasLiveTunnelAdapter(ghostOnly), "Ghost-only state reports no live tunnel adapter");
        var disabledState = new SystemState { Adapters = new List<AdapterInfo> { liveDisabled } };
        Check(NetworkOps.HasLiveTunnelAdapter(disabledState), "Disabled adapter still counts as an existing tunnel adapter");
        var downState = new SystemState { Adapters = new List<AdapterInfo> { liveDown } };
        Check(NetworkOps.CurrentTunnelIfIndex(downState) == 18 && NetworkOps.HasLiveTunnelAdapter(downState),
            "Down adapter keeps its ifIndex and counts as existing");
        var mixed = new SystemState { Adapters = new List<AdapterInfo> { ghost, liveUp } };
        Check(NetworkOps.CurrentTunnelIfIndex(mixed) == 12 && NetworkOps.HasLiveTunnelAdapter(mixed),
            "Live adapter is preferred over a ghost while enumerating");

        // PowerShell Get-NetAdapter does not show the leftover Wintun PnP ghost, while it does show
        // a live adapter in Up, Disconnected or Disabled state; native classification must agree.
        Check(!TunnelAdapterClassifier.IsLiveTunnelAdapter(ghost),
            "Native ghost shape matches PowerShell absent tunnel adapter");
        Check(TunnelAdapterClassifier.IsLiveTunnelAdapter(liveUp) &&
              TunnelAdapterClassifier.IsLiveTunnelAdapter(liveDown) &&
              TunnelAdapterClassifier.IsLiveTunnelAdapter(liveDisabled),
            "Native Up/Down/Disabled shapes match PowerShell present tunnel adapter");

        var records = new[]
        {
            new WintunDeviceRecord(@"SWD\Wintun\{111}", "PIAConfigTunnel"),
            new WintunDeviceRecord(@"SWD\Wintun\{222}", "PIAConfigTunnel2"),
            new WintunDeviceRecord(@"SWD\Wintun\{333}", "OtherTunnel"),
            new WintunDeviceRecord(@"USB\VID_1234&PID_5678\1", "PIAConfigTunnel"),
            new WintunDeviceRecord(@"SWD\Wintun\{444}", "piaconfigtunnel"),
        };
        var selected = WintunPnpDevice.SelectExactTunnelDevices(records);
        Check(selected.Count == 2 && selected.Any(d => d.InstanceId == @"SWD\Wintun\{111}") &&
              selected.Any(d => d.InstanceId == @"SWD\Wintun\{444}"),
            "Wintun cleanup selects only exact SWD\\Wintun devices named PIAConfigTunnel");
        Check(!WintunPnpDevice.IsExactTunnelDevice(new WintunDeviceRecord(@"SWD\Wintun\{555}", "PIAConfigTunnel2")),
            "Wintun cleanup rejects suffix names");
        Check(WintunPnpDevice.ShouldRemoveLeftover(false, 1) && !WintunPnpDevice.ShouldRemoveLeftover(true, 1) &&
              !WintunPnpDevice.ShouldRemoveLeftover(false, 0),
            "Wintun cleanup runs only when the service is absent and a device exists");
        string wintunDiagnostic = WintunPnpDevice.BuildDiagnosticLine(new[]
        {
            new WintunDeviceRecord(@"SWD\Wintun\{111}", "PIAConfigTunnel"),
            new WintunDeviceRecord(@"SWD\Wintun\{333}", "tun0"),
            new WintunDeviceRecord(@"SWD\Wintun\{666}", ""),
            new WintunDeviceRecord(@"USB\VID_1234&PID_5678\1", "PIAConfigTunnel"),
        }, serviceExists: false, reason: "startup-inspect");
        Check(wintunDiagnostic.Contains("reason=startup-inspect") &&
              wintunDiagnostic.Contains("service_exists=false") &&
              wintunDiagnostic.Contains("count=4") &&
              wintunDiagnostic.Contains("name=\"PIAConfigTunnel\"") &&
              wintunDiagnostic.Contains("instance=SWD\\Wintun\\{111}") &&
              wintunDiagnostic.Contains("belongs_to_pia_config=true") &&
              wintunDiagnostic.Contains("name=\"tun0\"") &&
              wintunDiagnostic.Contains("instance=SWD\\Wintun\\{333}") &&
              wintunDiagnostic.Contains("belongs_to_pia_config=false") &&
              wintunDiagnostic.Contains("name=\"<none>\"") &&
              wintunDiagnostic.Contains("instance=USB\\VID_1234&PID_5678\\1 belongs_to_pia_config=false") &&
              WintunPnpDevice.BuildDiagnosticLine(Array.Empty<WintunDeviceRecord>(), serviceExists: true, reason: "x") ==
              "wintun diagnostic reason=x service_exists=true count=0",
            "Wintun diagnostic lists every device name and InstanceId with PiaConfig ownership without changing removal conditions");

        var ghostPlan = RecoveryLogic.DecideStartupRecovery(new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            ServiceExists = false,
            TunnelAdapterExists = false,
            TunnelPnpLeftoverExists = true,
            CaptureOk = true,
        });
        Check(ghostPlan.RunDisconnectCleanup && !ghostPlan.PreserveTunnel,
            "Startup recovery cleans a ghost-only Wintun leftover");
        var cleanPlan = RecoveryLogic.DecideStartupRecovery(new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            ServiceExists = false,
            TunnelAdapterExists = false,
            TunnelPnpLeftoverExists = false,
            CaptureOk = true,
        });
        Check(!cleanPlan.RunDisconnectCleanup && !cleanPlan.PreserveTunnel,
            "Startup recovery stays idle when no live resources or ghost exist");

        try
        {
            var nativeState = NetworkOps.CaptureState();
            bool nativePresent = NetworkOps.TunnelAdapter(nativeState) is not null;
            bool nativeTry = NetworkOps.TryGetAdapter(ServiceManager.TunnelName, out _);
            var json = Ps.RunPowerShellJson(
                "$adapters = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -ieq 'PIAConfigTunnel' } | ForEach-Object { @{ name = [string]$_.Name; status = [string]$_.Status; ifIndex = [int]$_.ifIndex } }); @{ adapters = $adapters }",
                20000);
            var parsed = JsonNode.Parse(json);
            var adaptersNode = parsed?["adapters"];
            var psAdapters = adaptersNode as JsonArray;
            JsonNode? firstAdapter = psAdapters is not null
                ? (psAdapters.Count > 0 ? psAdapters[0] : null)
                : adaptersNode;
            bool psPresent = firstAdapter is not null;
            Check(nativePresent == psPresent,
                "Native tunnel adapter reading matches PowerShell Get-NetAdapter presence");
            Check(nativeTry == psPresent,
                "Native TryGetAdapter matches PowerShell Get-NetAdapter presence");
            if (nativePresent && psPresent)
            {
                int psIndex = 0;
                try { psIndex = firstAdapter!["ifIndex"]?.GetValue<int>() ?? 0; } catch { }
                var nativeAdapter = NetworkOps.TunnelAdapter(nativeState);
                Check(nativeAdapter is not null && nativeAdapter.IfIndex == psIndex,
                    "Native tunnel adapter ifIndex matches PowerShell Get-NetAdapter");
            }
        }
        catch (Exception ex)
        {
            Check(false, "Native vs PowerShell adapter comparison threw " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static void TestConnectReadiness()
    {
        var readyState = new SystemState
        {
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, Description = "WireGuard Tunnel", Status = "Up", IfIndex = 12 } },
            Routes = new List<string>
            {
                "0.0.0.0/1|0.0.0.0|12|0",
                "128.0.0.0/1|0.0.0.0|12|0",
                "147.90.21.29/32|10.1.0.1|5|1",
            },
            Dns = new List<string> { "12|10.0.0.243,10.0.0.242" },
        };
        var readyWait = new AdapterWaitResult { Found = true, Up = true, HasIp = true, IfIndex = 12, Name = ServiceManager.TunnelName };
        var ready = NetworkOps.EvaluateTunnelReadiness(readyState, readyWait, "147.90.21.29");
        Check(ready.AdapterUp && ready.HasAddress && ready.SplitRoutes && ready.Dns && ready.EndpointRoute && ready.Ready,
            "Connect readiness accepts a fully configured tunnel");
        var noRoutes = new SystemState
        {
            Adapters = readyState.Adapters,
            Routes = new List<string> { "0.0.0.0/0|10.1.0.1|5|0", "147.90.21.29/32|10.1.0.1|5|1" },
            Dns = readyState.Dns,
        };
        Check(!NetworkOps.EvaluateTunnelReadiness(noRoutes, readyWait, "147.90.21.29").Ready,
            "Connect readiness waits for split routes");
        var oneRoute = new SystemState
        {
            Adapters = readyState.Adapters,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "147.90.21.29/32|10.1.0.1|5|1" },
            Dns = readyState.Dns,
        };
        Check(!NetworkOps.EvaluateTunnelReadiness(oneRoute, readyWait, "147.90.21.29").Ready,
            "Connect readiness waits for both split routes");
        var noDns = new SystemState { Adapters = readyState.Adapters, Routes = readyState.Routes, Dns = new List<string> { "12|" } };
        Check(!NetworkOps.EvaluateTunnelReadiness(noDns, readyWait, "147.90.21.29").Ready,
            "Connect readiness waits for tunnel DNS");
        var noAddress = new AdapterWaitResult { Found = true, Up = true, HasIp = false, IfIndex = 12 };
        Check(!NetworkOps.EvaluateTunnelReadiness(readyState, noAddress, "147.90.21.29").Ready,
            "Connect readiness waits for tunnel adapter address");
        var downWait = new AdapterWaitResult { Found = true, Up = false, HasIp = true, IfIndex = 12 };
        Check(!NetworkOps.EvaluateTunnelReadiness(readyState, downWait, "147.90.21.29").Ready,
            "Connect readiness waits for tunnel adapter up");
        Check(!NetworkOps.EvaluateTunnelReadiness(readyState, null, "147.90.21.29").Ready,
            "Connect readiness requires the live adapter wait result");
        var noEndpoint = new SystemState
        {
            Adapters = readyState.Adapters,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|12|0" },
            Dns = readyState.Dns,
        };
        Check(!NetworkOps.EvaluateTunnelReadiness(noEndpoint, readyWait, "147.90.21.29").Ready,
            "Connect readiness waits for the endpoint route");
        var ghostOnly = new SystemState
        {
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, Description = "WireGuard Tunnel", Status = "Disconnected", IfIndex = 0 } },
            Routes = readyState.Routes,
            Dns = readyState.Dns,
        };
        Check(!NetworkOps.EvaluateTunnelReadiness(ghostOnly, null, "147.90.21.29").Ready,
            "Connect readiness ignores a ghost adapter");
    }

    private static void TestHomeLogic()
    {
        Check(MainLogic.HomeDefaultWindowWidth == 560 && MainLogic.HomeDefaultWindowHeight == 620 &&
              MainLogic.HomeMinWindowWidth == 460 && MainLogic.HomeMinWindowHeight == 480,
            "Home window size constants are configured");
        var tr = new RegionInfo
        {
            Id = "tr", Name = "Turkey", Country = "TR",
            AwgServers = new List<ServerEntry> { new("1.1.1.1", "Server-A", 1338), new("2.2.2.2", "Server-B", 1338) },
        };
        var de = new RegionInfo
        {
            Id = "de_berlin", Name = "DE Berlin", Country = "DE",
            AwgServers = new List<ServerEntry> { new("3.3.3.1", "Server-C", 1338) },
        };
        var us = new RegionInfo
        {
            Id = "us_california", Name = "US California", Country = "US",
            AwgServers = new List<ServerEntry> { new("4.4.4.1", "Server-D", 1338), new("4.4.4.2", "Server-E", 1338) },
        };
        var targets = ServerHealthLogic.Flatten(new[] { tr, de, us });
        var targetA = targets.Single(t => t.Server.Cn == "Server-A");
        var targetB = targets.Single(t => t.Server.Cn == "Server-B");
        var targetC = targets.Single(t => t.Server.Cn == "Server-C");
        var targetD = targets.Single(t => t.Server.Cn == "Server-D");
        var favorites = MainLogic.ResolveHomeFavoriteTargets(targets, new[]
        {
            "tr|Server-B",
            "tr|Server-B",
            "missing|Server-X",
            "de_berlin|Server-C",
            "us_california",
            "tr|Server-A",
        }, 4);
        Check(favorites.Count == 4 && favorites[0].Key == targetB.Key && favorites[1].Key == targetC.Key &&
              favorites[2].Key == targetD.Key && favorites[3].Key == targetA.Key,
            "Home favorites resolve in order, dedupe and cap at four");
        var limited = MainLogic.ResolveHomeFavoriteTargets(targets, new[] { "tr|Server-B", "tr|Server-A", "de_berlin|Server-C" }, 2);
        Check(limited.Count == 2 && limited[0].Key == targetB.Key && limited[1].Key == targetA.Key,
            "Home favorites honor the four-item cap limit");
        Check(MainLogic.ResolveHomeFavoriteTargets(targets, Array.Empty<string>(), 4).Count == 0,
            "Home favorites empty state has no targets");
        Check(MainLogic.ResolveLastConnectedTarget(targets, "tr", "9.9.9.9", "Server-B")?.Key == targetB.Key,
            "Last connected server matches by exact server CN even if IP changed");
        Check(MainLogic.ResolveLastConnectedTarget(targets, "tr", "1.1.1.1", "")?.Key == targetA.Key,
            "Last connected server falls back to exact server IP");
        Check(MainLogic.ResolveLastConnectedTarget(targets, "tr", "", "")?.Key == targetA.Key,
            "Last connected server falls back to first server of saved region");
        Check(MainLogic.ResolveLastConnectedTarget(targets, "missing", "1.1.1.1", "Server-A") is null,
            "Last connected server null when saved region no longer exists");
        Check(MainLogic.ResolveLastConnectedTarget(targets, "", "1.1.1.1", "Server-A") is null,
            "Last connected server null when no region saved");
        var reloadNow = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        Check(MainLogic.Ltr("386 ms") == "\u200E386 ms\u200E" && !MainLogic.Ltr("386 ms").Contains('\u2066') &&
              MainLogic.Ltr("Stream+") == "\u200EStream+\u200E",
            "MainLogic.Ltr uses LRM marks supported by WPF and keeps Latin runs intact");
        Check(MainLogic.ShouldReloadLocalFiles(fast: true, hasCache: true, reloadNow, reloadNow.AddSeconds(2), TimeSpan.FromSeconds(5)) == false &&
              MainLogic.ShouldReloadLocalFiles(fast: true, hasCache: true, reloadNow, reloadNow.AddSeconds(6), TimeSpan.FromSeconds(5)) &&
              MainLogic.ShouldReloadLocalFiles(fast: true, hasCache: false, reloadNow, reloadNow, TimeSpan.FromSeconds(5)) &&
              MainLogic.ShouldReloadLocalFiles(fast: false, hasCache: true, reloadNow, reloadNow.AddSeconds(1), TimeSpan.FromSeconds(5)),
            "Fast UI refreshes reuse cached local files for five seconds");
    }

    private static void TestSettingsStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var defaults = SettingsStore.Load(path);
            Check(defaults.LastRegion == "" && defaults.Favorites.Count == 0 && defaults.RecentServers.Count == 0 &&
                  !defaults.NewUiCardsExpanded && defaults.ThemeMode == "auto" &&
                  defaults.CardOrder.SequenceEqual(MiniCardLayout.DefaultOrder) &&
                  defaults.HiddenCards.Count == 0 && !defaults.AlwaysOnTop &&
                  defaults.Hotkey == HotkeyLogic.DefaultText && defaults.TaskbarProgress &&
                  !defaults.StartWithWindows &&
                  !defaults.CloseToTray && !defaults.StartInTray && defaults.TrayClickAction == "window" &&
                  defaults.NotificationsEnabled && !defaults.NotificationSound &&
                  defaults.WindowSize == "standard" && defaults.ShowSnooze &&
                  defaults.ScheduledListRefreshHours == AutomationLogic.DefaultScheduledListRefreshHours &&
                  defaults.ScheduledHealthTestHours == AutomationLogic.DefaultScheduledHealthHours,
                "SettingsStore defaults for missing file");
            Check(defaults.ColumnWidths.Count == 7 && defaults.ColumnOrder.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6 }) &&
                  defaults.SortMode == "Default" && defaults.SpeedTestSizeBytes == SpeedTester.DefaultDownloadBytes &&
                  !defaults.WindowMaximized && defaults.WindowWidth is null && defaults.HomeWindowWidth is null &&
                  defaults.HomeWindowHeight is null,
                "SettingsStore defaults for persisted UI state");
            var saved = new UiSettings { LastRegion = "us_california", Favorites = new List<string> { "us_california", "greenland" } };
            SettingsStore.Save(saved, path);
            var loaded = SettingsStore.Load(path);
            Check(loaded.LastRegion == "us_california", "SettingsStore saves LastRegion");
            Check(loaded.Favorites.Count == 2 && loaded.Favorites[1] == "greenland", "SettingsStore saves Favorites");

            File.WriteAllText(path,
                "{\"favorites\":[\"tr|Server-B\",\"de_berlin|Server-C\",\"us_california\"],\"recentServers\":[]}",
                new UTF8Encoding(false));
            var upgraded = SettingsStore.Load(path);
            Check(upgraded.Favorites.SequenceEqual(new[] { "tr|Server-B", "de_berlin|Server-C", "us_california" }) &&
                  upgraded.HomeFavoriteSlots is not null &&
                  upgraded.HomeFavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
                  upgraded.HomeFavoriteSlots.Take(3).SequenceEqual(new[] { "tr|Server-B", "de_berlin|Server-C", "us_california" }) &&
                  upgraded.HomeFavoriteSlots.Skip(3).All(s => s.Length == 0),
                "SettingsStore seeds ordered home favorite slots from existing favorites on upgrade");
            var slotRoundTrip = new UiSettings
            {
                Favorites = new List<string> { "tr|Old-CN", "de_berlin|Server-C" },
                HomeFavoriteSlots = new List<string> { "de_berlin|Server-C", "tr|Old-CN", "missing|Server-X" },
            };
            SettingsStore.Save(slotRoundTrip, path);
            var slotLoaded = SettingsStore.Load(path);
            Check(slotLoaded.Favorites.SequenceEqual(new[] { "tr|Old-CN", "de_berlin|Server-C" }) &&
                  slotLoaded.HomeFavoriteSlots is not null &&
                  slotLoaded.HomeFavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
                  slotLoaded.HomeFavoriteSlots.Take(3).SequenceEqual(new[] { "de_berlin|Server-C", "tr|Old-CN", "missing|Server-X" }) &&
                  slotLoaded.HomeFavoriteSlots.Skip(3).All(s => s.Length == 0),
                "SettingsStore keeps home favorite slots separate and preserves unavailable keys across reopen");
            slotLoaded.Favorites.Add("nl_amsterdam|Server-New");
            slotLoaded.Favorites.Remove("tr|Old-CN");
            slotLoaded = SettingsStore.Sanitize(slotLoaded);
            Check(slotLoaded.HomeFavoriteSlots!.Take(3).SequenceEqual(new[] { "de_berlin|Server-C", "tr|Old-CN", "missing|Server-X" }),
                "Sanitizing a reopened settings file never drops or reorders home favorite slots");

            string[] expectedFlags =
            {
                "killSwitch", "autoConnectOnLaunch", "reconnectPolicy", "liveLatency",
                "snooze", "customDns", "latencyDetails", "trustedNetworks", "windowsNotifications",
                "splitTunnelApps", "bypassRoutes", "uploadTest", "portForwardFilter", "awgExport", "scheduledRefresh",
                "protocolSelect", "mace", "portForwarding", "dedicatedIp", "multiHop", "piaProxy", "planInfo",
            };
            var flagProps = typeof(FeatureFlags).GetProperties().Where(p => p.PropertyType == typeof(bool)).ToList();
            var options = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
            var flagNames = flagProps.Select(p => options.PropertyNamingPolicy!.ConvertName(p.Name)).OrderBy(n => n, StringComparer.Ordinal).ToList();
            Check(flagNames.SequenceEqual(expectedFlags.OrderBy(n => n, StringComparer.Ordinal)),
                "FeatureFlags exposes the section 7 flags");
            Check(flagProps.All(p => Equals(p.GetValue(defaults.FeatureFlags), false)),
                "FeatureFlags defaults all false");
            SettingsStore.Save(new UiSettings(), path);
            using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)))
            {
                var featureNode = doc.RootElement.GetProperty("featureFlags");
                var writtenNames = featureNode.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
                Check(featureNode.ValueKind == System.Text.Json.JsonValueKind.Object &&
                      writtenNames.SequenceEqual(expectedFlags.OrderBy(n => n, StringComparer.Ordinal)) &&
                      featureNode.EnumerateObject().All(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.False),
                    "settings.json writes all FeatureFlags false under featureFlags");
            }
            var enabled = new UiSettings { FeatureFlags = new FeatureFlags { KillSwitch = true, ScheduledRefresh = true } };
            SettingsStore.Save(enabled, path);
            var loadedEnabled = SettingsStore.Load(path);
            Check(loadedEnabled.FeatureFlags.KillSwitch && !loadedEnabled.FeatureFlags.CustomDns &&
                  !loadedEnabled.FeatureFlags.PlanInfo && loadedEnabled.FeatureFlags.ScheduledRefresh,
                "SettingsStore round trips FeatureFlags");
            File.WriteAllText(path, "{\"lastRegion\":\"tr\"}", new UTF8Encoding(false));
            var oldSettings = SettingsStore.Load(path);
            Check(oldSettings.LastRegion == "tr" && oldSettings.FeatureFlags is not null &&
                  oldSettings.RecentServers.Count == 0 && !oldSettings.NewUiCardsExpanded &&
                  oldSettings.NotificationsEnabled && oldSettings.TrayClickAction == "window" &&
                  flagProps.All(p => Equals(p.GetValue(oldSettings.FeatureFlags), false)),
                "SettingsStore old settings without FeatureFlags default all false");

            var custom = new UiSettings
            {
                LastRegion = "tr",
                Favorites = new List<string> { "tr|Server-A" },
                RecentServers = new List<string> { "tr|Server-A", "nl|Server-B" },
                WindowLeft = 123.5,
                WindowTop = 45.5,
                WindowWidth = 1400,
                WindowHeight = 900,
                HomeWindowWidth = 560,
                HomeWindowHeight = 620,
                MiniWindowLeft = 321.5,
                MiniWindowTop = 654.5,
                NewUiCardsExpanded = true,
                WindowMaximized = true,
                LastServerRegion = "tr",
                LastServerIp = "1.1.1.1",
                LastServerCn = "Server-A",
                ColumnWidths = new List<double> { 200, 150, 130, 90, 100, 110, 180 },
                ColumnOrder = new List<int> { 6, 0, 1, 2, 3, 4, 5 },
                SortMode = "Latency",
                SortDescending = true,
                SearchText = "istanbul",
                FavoritesOnly = true,
                SelectedCountryCode = "tr",
                ShowLogTab = true,
                SpeedTestSizeBytes = 50_000_000,
                ThemeMode = "dark",
                Hotkey = "ctrl+shift+f5",
                TaskbarProgress = false,
                StartWithWindows = true,
                CloseToTray = true,
                StartInTray = true,
                TrayClickAction = "toggle",
                NotificationsEnabled = false,
                NotificationSound = true,
                WindowSize = "large",
                ShowSnooze = false,
                ScheduledListRefreshHours = 12,
                ScheduledHealthTestHours = 1,
            };
            SettingsStore.Save(custom, path);
            var restored = SettingsStore.Load(path);
            Check(restored.WindowLeft == 123.5 && restored.WindowTop == 45.5 && restored.WindowWidth == 1400 &&
                  restored.WindowHeight == 900 && restored.WindowMaximized &&
                  restored.HomeWindowWidth == 560 && restored.HomeWindowHeight == 620 &&
                  restored.MiniWindowLeft == 321.5 && restored.MiniWindowTop == 654.5,
                "SettingsStore round trips window state, Home size and Mini Home position");
            Check(restored.LastServerRegion == "tr" && restored.LastServerIp == "1.1.1.1" && restored.LastServerCn == "Server-A",
                "SettingsStore round trips last connected server identity");
            Check(restored.RecentServers.SequenceEqual(custom.RecentServers) && restored.NewUiCardsExpanded &&
                  restored.ThemeMode == "dark", "SettingsStore round trips recent servers, new UI display state and theme");
            Check(restored.Hotkey == "Ctrl+Shift+F5" && !restored.TaskbarProgress && restored.StartWithWindows,
                "SettingsStore round trips hotkey, taskbar progress and start with Windows");
            Check(restored.CloseToTray && restored.StartInTray && restored.TrayClickAction == "toggle" &&
                  !restored.NotificationsEnabled && restored.NotificationSound && restored.WindowSize == "large" &&
                  !restored.ShowSnooze && restored.ScheduledListRefreshHours == 12 &&
                  restored.ScheduledHealthTestHours == 1,
                "SettingsStore round trips tray behavior, notification and scheduled refresh settings");
            var badScheduleHours = new UiSettings { ScheduledListRefreshHours = 7, ScheduledHealthTestHours = 9 };
            SettingsStore.Sanitize(badScheduleHours);
            Check(badScheduleHours.ScheduledListRefreshHours == 6 && badScheduleHours.ScheduledHealthTestHours == 6,
                "SettingsStore sanitizes invalid scheduled refresh intervals to defaults");
            Check(restored.ColumnWidths.SequenceEqual(custom.ColumnWidths) &&
                  restored.ColumnOrder.SequenceEqual(custom.ColumnOrder), "SettingsStore round trips columns");
            Check(restored.SortMode == "Latency" && restored.SortDescending && restored.SearchText == "istanbul" &&
                  restored.FavoritesOnly && restored.SelectedCountryCode == "TR" && restored.ShowLogTab &&
                  restored.SpeedTestSizeBytes == 25_000_000, "SettingsStore round trips filters sort tab and speed size");

            File.WriteAllText(path, "{not-valid-json", new UTF8Encoding(false));
            var corrupt = SettingsStore.Load(path);
            Check(corrupt.LastRegion == "" && corrupt.Favorites.Count == 0 && corrupt.ColumnWidths.Count == 7 &&
                  corrupt.ColumnOrder.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6 }) &&
                  corrupt.SpeedTestSizeBytes == SpeedTester.DefaultDownloadBytes,
                "SettingsStore corrupt file falls back to defaults");

            File.WriteAllText(path,
                "{\"columnWidths\":[1,2],\"columnOrder\":[0,0,1,2,3,4,5],\"sortMode\":\"Nope\",\"speedTestSizeBytes\":-5,\"windowWidth\":-3,\"windowHeight\":0,\"homeWindowWidth\":-7,\"homeWindowHeight\":0,\"recentServers\":[\" a \",\"A\",\"\",\"b\",\"c\",\"d\",\"e\",\"f\"],\"favoritesOnly\":true}",
                new UTF8Encoding(false));
            var sanitized = SettingsStore.Load(path);
            Check(sanitized.ColumnWidths.SequenceEqual(MainLogic.DefaultColumnWidths), "SettingsStore sanitizes bad column widths");
            Check(sanitized.ColumnOrder.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6 }), "SettingsStore sanitizes bad column order");
            Check(sanitized.SortMode == "Default" && !sanitized.SortDescending, "SettingsStore sanitizes bad sort mode");
            Check(sanitized.SpeedTestSizeBytes == SpeedTester.DefaultDownloadBytes, "SettingsStore sanitizes speed size");
            var legacySpeedSettings = new[]
            {
                new UiSettings { SpeedTestSizeBytes = 20_000_000 },
                new UiSettings { SpeedTestSizeBytes = 50_000_000 },
                new UiSettings { SpeedTestSizeBytes = 100_000_000 },
                new UiSettings { SpeedTestSizeBytes = 5_000_000 },
                new UiSettings { SpeedTestSizeBytes = 10_000_000 },
            };
            foreach (var item in legacySpeedSettings) SettingsStore.Sanitize(item);
            Check(legacySpeedSettings[0].SpeedTestSizeBytes == 15_000_000 &&
                  legacySpeedSettings[1].SpeedTestSizeBytes == 25_000_000 &&
                  legacySpeedSettings[2].SpeedTestSizeBytes == 25_000_000 &&
                  legacySpeedSettings[3].SpeedTestSizeBytes == 5_000_000 &&
                  legacySpeedSettings[4].SpeedTestSizeBytes == 10_000_000 &&
                  SettingsStore.Sanitize(new UiSettings { SpeedTestSizeBytes = 15_000_000 }).SpeedTestSizeBytes == 15_000_000,
                "SettingsStore maps old 20/50/100 MB speed sizes to nearest 5/10/15/25 preset");
            Check(sanitized.WindowWidth is null && sanitized.WindowHeight is null &&
                  sanitized.HomeWindowWidth is null && sanitized.HomeWindowHeight is null,
                "SettingsStore sanitizes bad window and Home sizes");
            Check(sanitized.RecentServers.SequenceEqual(new[] { "a", "b", "c", "d", "e", "f" }),
                "SettingsStore sanitizes recent servers to trimmed distinct six entries");
            var badCoords = new UiSettings { MiniWindowLeft = double.NaN, MiniWindowTop = double.PositiveInfinity };
            SettingsStore.Sanitize(badCoords);
            Check(badCoords.MiniWindowLeft is null && badCoords.MiniWindowTop is null,
                "SettingsStore sanitizes bad Mini Home coordinates");
            Check(sanitized.FavoritesOnly, "SettingsStore keeps valid filter state after sanitize");
            Check(sanitized.ThemeMode == "auto", "SettingsStore sanitizes invalid theme mode to auto");
            var layoutSettings = new UiSettings
            {
                CardOrder = new List<string> { "usage", "unknown", "usage", "ip" },
                HiddenCards = new List<string> { "bogus", "favorites", "favorites" },
                AlwaysOnTop = true,
            };
            SettingsStore.Sanitize(layoutSettings);
            Check(layoutSettings.CardOrder.Take(2).SequenceEqual(new[] { "usage", "server" }) &&
                  layoutSettings.CardOrder.Count == 5 &&
                  layoutSettings.CardOrder.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 5 &&
                  layoutSettings.HiddenCards.SequenceEqual(new[] { "favorites" }) &&
                  layoutSettings.AlwaysOnTop,
                "SettingsStore sanitizes card order, hidden cards and always-on-top");
            var hotkeySettings = new UiSettings { Hotkey = "alt+control+q" };
            SettingsStore.Sanitize(hotkeySettings);
            var badHotkey = new UiSettings { Hotkey = "Ctrl+Alt+" };
            SettingsStore.Sanitize(badHotkey);
            var emptyHotkey = new UiSettings { Hotkey = "   " };
            SettingsStore.Sanitize(emptyHotkey);
            var badTrayClick = new UiSettings { TrayClickAction = "nonsense" };
            SettingsStore.Sanitize(badTrayClick);
            var toggleTrayClick = new UiSettings { TrayClickAction = " TOGGLE " };
            SettingsStore.Sanitize(toggleTrayClick);
            Check(badTrayClick.TrayClickAction == "window" && toggleTrayClick.TrayClickAction == "toggle",
                "SettingsStore normalizes the tray click action");
            var badWindowSize = new UiSettings { WindowSize = "huge" };
            SettingsStore.Sanitize(badWindowSize);
            Check(badWindowSize.WindowSize == "standard" &&
                  SettingsStore.NormalizeWindowSize("SMALL") == "small" &&
                  SettingsStore.NormalizeWindowSize(null) == "standard",
                "SettingsStore normalizes the window size preset");
            Check(hotkeySettings.Hotkey == "Ctrl+Alt+Q" &&
                  badHotkey.Hotkey == HotkeyLogic.DefaultText &&
                  emptyHotkey.Hotkey == "",
                "SettingsStore normalizes, defaults and disables invalid hotkeys");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestAutomationLogic()
    {
        Check(AutomationLogic.SnoozeMinutesOptions.SequenceEqual(new[] { 5, 30, 120 }) &&
              AutomationLogic.NormalizeSnoozeMinutes(5) == 5 &&
              AutomationLogic.NormalizeSnoozeMinutes(30) == 30 &&
              AutomationLogic.NormalizeSnoozeMinutes(120) == 120 &&
              AutomationLogic.NormalizeSnoozeMinutes(7) == 5 &&
              AutomationLogic.NormalizeSnoozeMinutes(-1) == 5,
            "AutomationLogic snooze durations accept only 5, 30 and 120 minutes");
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        Check(!AutomationLogic.IsSnoozeActive(null, now) &&
              !AutomationLogic.IsSnoozeActive(now, now) &&
              AutomationLogic.IsSnoozeActive(now.AddMinutes(5), now) &&
              !AutomationLogic.IsSnoozeActive(now.AddMinutes(-1), now),
            "AutomationLogic snooze active only before the deadline");
        Check(AutomationLogic.FormatCountdown(TimeSpan.FromMinutes(5)) == "05:00" &&
              AutomationLogic.FormatCountdown(TimeSpan.FromMinutes(30).Add(TimeSpan.FromSeconds(9))) == "30:09" &&
              AutomationLogic.FormatCountdown(TimeSpan.FromMinutes(120)) == "02:00:00" &&
              AutomationLogic.FormatCountdown(TimeSpan.FromSeconds(-5)) == "00:00",
            "AutomationLogic formats snooze countdowns without leaking negative time");

        var disabled = AutomationLogic.DecideLaunchAutoConnect(false, false, true, "tr", "1.1.1.1", "S", "de", "2.2.2.2", "P", true);
        var already = AutomationLogic.DecideLaunchAutoConnect(true, true, true, "tr", "1.1.1.1", "S", "de", "2.2.2.2", "P", true);
        var noCreds = AutomationLogic.DecideLaunchAutoConnect(true, false, false, "tr", "1.1.1.1", "S", "", "", "", false);
        var noTarget = AutomationLogic.DecideLaunchAutoConnect(true, false, true, "", "", "", "", "", "", false);
        Check(disabled.Decision == AutoConnectDecision.Disabled &&
              already.Decision == AutoConnectDecision.AlreadyConnected &&
              noCreds.Decision == AutoConnectDecision.NoCredentials && noCreds.RegionId == "tr" &&
              noTarget.Decision == AutoConnectDecision.NoTarget,
            "AutomationLogic launch auto-connect decisions cover disabled, already connected, no credentials and no target");
        var previous = AutomationLogic.DecideLaunchAutoConnect(true, false, true, "tr", "1.1.1.1", "Last", "de_berlin", "2.2.2.2", "Prev", true);
        Check(previous.Decision == AutoConnectDecision.Connect && previous.Source == "previous" &&
              previous.RegionId == "de_berlin" && previous.ServerIp == "2.2.2.2" && previous.ServerCn == "Prev",
            "AutomationLogic launch auto-connect restores the previous active connection before the last saved server");
        var last = AutomationLogic.DecideLaunchAutoConnect(true, false, true, "tr", "1.1.1.1", "Last", "de_berlin", "2.2.2.2", "Prev", false);
        Check(last.Decision == AutoConnectDecision.Connect && last.Source == "last" &&
              last.RegionId == "tr" && last.ServerIp == "1.1.1.1" && last.ServerCn == "Last",
            "AutomationLogic launch auto-connect uses the last saved server when no previous connection was active");
        Check(AutomationLogic.AutoConnectMaxAttempts == 3 &&
              AutomationLogic.AutoConnectRetryDelayMs(1) == 5000 &&
              AutomationLogic.AutoConnectRetryDelayMs(2) == 10000 &&
              AutomationLogic.AutoConnectRetryDelayMs(3) == 20000 &&
              AutomationLogic.AutoConnectRetryDelayMs(4) == 30000 &&
              AutomationLogic.AutoConnectRetryDelayMs(9) == 30000 &&
              AutomationLogic.AutoConnectRetryDelayMs(0) == 5000,
            "AutomationLogic auto-connect retries use capped exponential delays");

        Check(AutomationLogic.ScheduledListRefreshHourOptions.SequenceEqual(new[] { 6, 12, 24 }) &&
              AutomationLogic.ScheduledHealthHourOptions.SequenceEqual(new[] { 1, 6, 24 }) &&
              AutomationLogic.NormalizeScheduledListRefreshHours(6) == 6 &&
              AutomationLogic.NormalizeScheduledListRefreshHours(12) == 12 &&
              AutomationLogic.NormalizeScheduledListRefreshHours(24) == 24 &&
              AutomationLogic.NormalizeScheduledListRefreshHours(7) == 6 &&
              AutomationLogic.NormalizeScheduledHealthHours(1) == 1 &&
              AutomationLogic.NormalizeScheduledHealthHours(6) == 6 &&
              AutomationLogic.NormalizeScheduledHealthHours(24) == 24 &&
              AutomationLogic.NormalizeScheduledHealthHours(12) == 6,
            "AutomationLogic scheduled refresh intervals accept only the UI presets");
        Check(AutomationLogic.NextScheduledRun(now, 12) == now.AddHours(12) &&
              AutomationLogic.NextScheduledRun(now, 0) == now.AddHours(1) &&
              AutomationLogic.NextScheduledRetry(now, 15) == now.AddMinutes(15) &&
              AutomationLogic.IsScheduledTaskDue(now, now) &&
              AutomationLogic.IsScheduledTaskDue(now.AddMinutes(-1), now) &&
              !AutomationLogic.IsScheduledTaskDue(now.AddMinutes(1), now) &&
              !AutomationLogic.IsScheduledTaskDue(null, now),
            "AutomationLogic scheduled tasks compute next run, retry and due checks");

        string snoozeTooltip = TrayLogic.SnoozeTooltip(now.AddMinutes(5), now);
        string snoozeMenuLabel = TrayLogic.SnoozeMenuLabel(now.AddMinutes(5), now);
        var snoozeMenu = TrayMenuBuilder.Build(new QuickStatus(), busy: false, canCancelConnect: false,
            new UiSettings(), snoozeUntilUtc: now.AddMinutes(5), nowUtc: now);
        var busySnoozeMenu = TrayMenuBuilder.Build(new QuickStatus(), busy: true, canCancelConnect: false,
            new UiSettings(), snoozeUntilUtc: now.AddMinutes(5), nowUtc: now);
        bool noIsolates = !snoozeMenu.Any(e => e.Text.Any(c => c == '\u2066' || c == '\u2067' || c == '\u2068' || c == '\u2069'));
        Check(snoozeTooltip.Contains("توقف موقت") && snoozeTooltip.Contains("05:00") &&
              snoozeTooltip.Length <= TrayLogic.TrayTextMaxLength &&
              snoozeMenuLabel.Contains("توقف موقت") && snoozeMenuLabel.Contains("05:00") &&
              snoozeMenu.Count >= 2 &&
              snoozeMenu[0].Kind == TrayMenuEntryKind.Label && !snoozeMenu[0].Enabled &&
              snoozeMenu[0].Text.Contains("05:00") &&
              snoozeMenu[1].Action == TrayMenuAction.ResumeSnooze &&
              snoozeMenu[1].Text == TrayMenuBuilder.ResumeSnoozeText && snoozeMenu[1].Enabled &&
              busySnoozeMenu.First(e => e.Action == TrayMenuAction.ResumeSnooze).Enabled == false &&
              noIsolates,
            "TrayLogic and TrayMenuBuilder show snooze countdown and a resume action in tray status and menu");

        var important = ImportantEvents.SelectImportant(new[]
        {
            "2026-01-02T03:04:05Z [INFO] [PC-4100] snooze started",
            "2026-01-02T03:04:06Z [INFO] [PC-4101] snooze resumed",
            "2026-01-02T03:04:07Z [INFO] [PC-4131] auto connect succeeded",
            "2026-01-02T03:04:08Z [WARN] [PC-4134] auto connect failed",
            "2026-01-02T03:04:09Z [INFO] [PC-4144] scheduled health test done",
        }, 10);
        Check(important.Count == 5 &&
              important.Any(e => e.Code == "PC-4100" && e.Text.Contains("توقف")) &&
              important.Any(e => e.Code == "PC-4131" && e.Text.Contains("اتصال خودکار")) &&
              important.Any(e => e.Code == "PC-4144" && e.Text.Contains("تست خودکار")) &&
              important.All(e => !e.Text.Contains('\u200c') && !e.Text.Contains('\u064a') && !e.Text.Contains('\u0643')),
            "ImportantEvents describes snooze, auto-connect and scheduled refresh outcomes in Persian");
    }

    private static void TestAutomationStateStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigAutomation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "automation-state.json");
        try
        {
            var missing = AutomationStateStore.Load(path);
            Check(missing.Version == 1 && !missing.HasSnooze && missing.SnoozeUntilUtc is null &&
                  missing.NextScheduledListRefreshUtc is null && missing.ScheduledListRefreshHours == 0,
                "AutomationStateStore missing file returns clean defaults");
            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var state = new AutomationState
            {
                SnoozeUntilUtc = now.AddMinutes(30),
                SnoozeStartedAtUtc = now,
                SnoozeRegion = "tr",
                SnoozeServerIp = "1.1.1.1",
                SnoozeServerCn = "Server-A",
                NextScheduledListRefreshUtc = now.AddHours(12),
                NextScheduledHealthTestUtc = now.AddHours(6),
                ScheduledListRefreshHours = 12,
                ScheduledHealthTestHours = 6,
            };
            AutomationStateStore.Save(state, path);
            var loaded = AutomationStateStore.Load(path);
            Check(loaded.HasSnooze && loaded.SnoozeUntilUtc == now.AddMinutes(30) &&
                  loaded.SnoozeStartedAtUtc == now && loaded.SnoozeRegion == "tr" &&
                  loaded.SnoozeServerIp == "1.1.1.1" && loaded.SnoozeServerCn == "Server-A" &&
                  loaded.NextScheduledListRefreshUtc == now.AddHours(12) &&
                  loaded.NextScheduledHealthTestUtc == now.AddHours(6) &&
                  loaded.ScheduledListRefreshHours == 12 && loaded.ScheduledHealthTestHours == 6,
                "AutomationStateStore round trips snooze and schedule fields");
            var cleaned = AutomationStateStore.Sanitize(new AutomationState
            {
                SnoozeUntilUtc = now.AddMinutes(5),
                SnoozeRegion = "  ",
                SnoozeServerIp = " 1.1.1.1 ",
                ScheduledListRefreshHours = 7,
                ScheduledHealthTestHours = 9,
            });
            Check(!cleaned.HasSnooze && cleaned.SnoozeUntilUtc is null && cleaned.SnoozeStartedAtUtc is null &&
                  cleaned.SnoozeRegion == "" && cleaned.SnoozeServerIp == "" &&
                  cleaned.ScheduledListRefreshHours == 6 && cleaned.ScheduledHealthTestHours == 6,
                "AutomationStateStore sanitizes incomplete snooze state and invalid schedule hours");
            var validHours = AutomationStateStore.Sanitize(new AutomationState
            {
                ScheduledListRefreshHours = 24,
                ScheduledHealthTestHours = 1,
            });
            Check(validHours.ScheduledListRefreshHours == 24 && validHours.ScheduledHealthTestHours == 1,
                "AutomationStateStore keeps valid schedule interval presets");
            File.WriteAllText(path, "{broken", new UTF8Encoding(false));
            var corrupt = AutomationStateStore.Load(path);
            Check(corrupt.Version == 1 && !corrupt.HasSnooze && corrupt.NextScheduledListRefreshUtc is null,
                "AutomationStateStore corrupt file falls back to defaults");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestWindowPlacement()
    {
        var centered = MainLogic.ClampWindowBounds(null, null, null, null, 0, 0, 1920, 1080, 1180, 600, 1320, 820);
        Check(centered.Width == 1320 && centered.Height == 820 && centered.Left == 300 && centered.Top == 130,
            "Window placement centers default size");
        var offScreen = MainLogic.ClampWindowBounds(5000, 5000, 1320, 820, 0, 0, 1920, 1080, 1180, 600, 1320, 820);
        Check(offScreen.Left == 300 && offScreen.Top == 130, "Window placement brings off-screen position back on screen");
        var oversized = MainLogic.ClampWindowBounds(100, 100, 3000, 2000, 0, 0, 1920, 1080, 1180, 600, 1320, 820);
        Check(oversized.Width == 1920 && oversized.Height == 1080 && oversized.Left == 0 && oversized.Top == 0,
            "Window placement clamps oversized window to screen");
        var partial = MainLogic.ClampWindowBounds(1700, 900, 1320, 820, 0, 0, 1920, 1080, 1180, 600, 1320, 820);
        Check(partial.Left + partial.Width <= 1920 && partial.Top + partial.Height <= 1080 &&
              partial.Left >= 0 && partial.Top >= 0, "Window placement keeps partially off-screen window visible");
        var inside = MainLogic.ClampWindowBounds(100, 100, 1320, 820, 0, 0, 1920, 1080, 1180, 600, 1320, 820);
        Check(inside.Left == 100 && inside.Top == 100 && inside.Width == 1320 && inside.Height == 820,
            "Window placement preserves valid saved position");
        var multi = MainLogic.ClampWindowBounds(-1800, 100, 1320, 820, -1920, 0, 3840, 1080, 1180, 600, 1320, 820);
        Check(multi.Left == -1800 && multi.Top == 100, "Window placement preserves position on secondary monitor");
    }

    private static void TestServerNaming()
    {
        ServerNaming.ResetNumberCache();
        var tr = new RegionInfo
        {
            Id = "tr", Name = "Turkey", Country = "TR",
            AwgServers = new List<ServerEntry> { new("2.2.2.2", "Server-B", 1338), new("1.1.1.1", "Server-A", 1338) },
        };
        var trTargets = ServerHealthLogic.Flatten(new[] { tr });
        var trA = trTargets.Single(t => t.Server.Cn == "Server-A");
        var trB = trTargets.Single(t => t.Server.Cn == "Server-B");
        var trNames = ServerNaming.BuildNames(trTargets);
        Check(trNames[trA.Key] == "Turkey - Istanbul 1", "ServerNaming Turkey Istanbul numbered 1");
        Check(trNames[trB.Key] == "Turkey - Istanbul 2", "ServerNaming Turkey Istanbul numbered 2");
        var reversed = ServerNaming.BuildNames(trTargets.AsEnumerable().Reverse());
        Check(reversed[trA.Key] == "Turkey - Istanbul 1" && reversed[trB.Key] == "Turkey - Istanbul 2",
            "ServerNaming numbering is stable regardless of list order");
        var trIpChanged = new List<ServerTarget>
        {
            new() { Region = tr, Server = new ServerEntry("9.9.9.9", "Server-A", 1338) },
            new() { Region = tr, Server = new ServerEntry("8.8.8.8", "Server-B", 1338) },
        };
        var changedNames = ServerNaming.BuildNames(trIpChanged);
        Check(changedNames[trIpChanged[0].Key] == "Turkey - Istanbul 1" && changedNames[trIpChanged[1].Key] == "Turkey - Istanbul 2",
            "ServerNaming numbering is stable when server IP changes");
        Check(trNames[trA.Key].Contains("Istanbul") && !trNames[trA.Key].Contains("Streaming Optimized"),
            "ServerNaming uses documented city mapping");

        var trStream = new RegionInfo
        {
            Id = "tr", Name = "Turkey Streaming Optimized", Country = "TR",
            AwgServers = new List<ServerEntry> { new("2.2.2.2", "Server-B", 1338), new("1.1.1.1", "Server-A", 1338) },
        };
        var trStreamTargets = ServerHealthLogic.Flatten(new[] { trStream });
        var trStreamNames = ServerNaming.BuildNames(trStreamTargets);
        Check(trStreamNames.Values.All(n => n.EndsWith(" - Stream+", StringComparison.Ordinal)),
            "ServerNaming converts Streaming Optimized to Stream+");
        Check(trStreamNames.Values.Any(n => n == "Turkey - Istanbul 1 - Stream+"),
            "ServerNaming formats country city number and Stream+");

        var usStream = new RegionInfo
        {
            Id = "us-streaming", Name = "US East Streaming Optimized", Country = "US",
            AwgServers = new List<ServerEntry> { new("3.3.3.1", "S1", 1338), new("3.3.3.2", "S2", 1338) },
        };
        var usStreamNames = ServerNaming.BuildNames(ServerHealthLogic.Flatten(new[] { usStream }));
        Check(usStreamNames.Values.Count == 2 && usStreamNames.Values.All(n => n.StartsWith("United States ", StringComparison.Ordinal)) &&
              usStreamNames.Values.All(n => n.EndsWith(" - Stream+", StringComparison.Ordinal)) &&
              usStreamNames.Values.All(n => !n.Contains("East") && !n.Contains("Streaming Optimized")),
            "ServerNaming streaming without documented city uses country and number");

        var al = new RegionInfo
        {
            Id = "al", Name = "Albania", Country = "AL",
            AwgServers = new List<ServerEntry> { new("4.4.4.2", "B", 1338), new("4.4.4.1", "A", 1338) },
        };
        var alTargets = ServerHealthLogic.Flatten(new[] { al });
        var alNames = ServerNaming.BuildNames(alTargets);
        var alA = alTargets.Single(t => t.Server.Cn == "A");
        var alB = alTargets.Single(t => t.Server.Cn == "B");
        Check(alNames[alA.Key] == "Albania 1" && alNames[alB.Key] == "Albania 2",
            "ServerNaming unknown city uses country and number");
        var single = ServerHealthLogic.Flatten(new[]
        {
            new RegionInfo { Id = "al", Name = "Albania", Country = "AL", AwgServers = new List<ServerEntry> { new("4.4.4.1", "A", 1338) } },
        });
        Check(ServerNaming.BuildNames(single).Values.Single() == "Albania", "ServerNaming single unknown-city server has no number");
        Check(ServerNaming.CityName(al) == "", "ServerNaming reports unknown city as empty");

        var deBerlin = new RegionInfo
        {
            Id = "de_berlin", Name = "DE Berlin", Country = "DE",
            AwgServers = new List<ServerEntry> { new("5.5.5.1", "A", 1338) },
        };
        Check(ServerNaming.CityName(deBerlin) == "Berlin", "ServerNaming parses city from PIA region name");
        Check(ServerNaming.BuildNames(ServerHealthLogic.Flatten(new[] { deBerlin })).Values.Single() == "Germany - Berlin",
            "ServerNaming single known-city server omits number");

        var ca = new RegionInfo
        {
            Id = "us_california", Name = "US California", Country = "US",
            AwgServers = new List<ServerEntry> { new("6.6.6.1", "A", 1338), new("6.6.6.2", "B", 1338) },
        };
        var caNames = ServerNaming.BuildNames(ServerHealthLogic.Flatten(new[] { ca }));
        Check(caNames.Values.Contains("United States - Los Angeles 1") && caNames.Values.Contains("United States - Los Angeles 2"),
            "ServerNaming documented US California city mapping");
        var gl = new RegionInfo
        {
            Id = "greenland", Name = "Greenland", Country = "GL",
            AwgServers = new List<ServerEntry> { new("7.7.7.1", "A", 1338) },
        };
        Check(ServerNaming.BuildNames(ServerHealthLogic.Flatten(new[] { gl })).Values.Single() == "Greenland - Tasiilaq",
            "ServerNaming documented Greenland city mapping");
        var tx = new RegionInfo
        {
            Id = "us_south_west", Name = "US Texas", Country = "US",
            AwgServers = new List<ServerEntry> { new("8.8.8.1", "A", 1338) },
        };
        Check(ServerNaming.BuildNames(ServerHealthLogic.Flatten(new[] { tx })).Values.Single() == "United States - Dallas",
            "ServerNaming documented US Texas city mapping");
        var alState = new RegionInfo
        {
            Id = "us_alabama-pf", Name = "US Alabama", Country = "US",
            AwgServers = new List<ServerEntry> { new("9.9.9.1", "A", 1338) },
        };
        Check(ServerNaming.CityName(alState) == "", "ServerNaming does not treat US state as a city");
        var nl = new RegionInfo
        {
            Id = "nl_amsterdam", Name = "Netherlands", Country = "NL",
            AwgServers = new List<ServerEntry> { new("10.0.0.1", "A", 1338) },
        };
        Check(ServerNaming.BuildNames(ServerHealthLogic.Flatten(new[] { nl })).Values.Single() == "Netherlands - Amsterdam",
            "ServerNaming city-named PIA region id is used");

        var settings = new UiSettings { Favorites = new List<string> { MainLogic.FavoriteKey(trA) } };
        var beforeKeys = settings.Favorites.ToList();
        ServerNaming.BuildNames(trTargets);
        Check(MainLogic.IsFavorite(settings, trA) && settings.Favorites.SequenceEqual(beforeKeys),
            "ServerNaming preserves favorites and favorite keys");
        Check(ServerNaming.ResolveRegionName("us_washington_dc").Contains("United States") &&
              ServerNaming.ResolveRegionName("us_washington_dc").Contains("Washington") &&
              !ServerNaming.ResolveRegionName("us_washington_dc").Contains('_') &&
              ServerNaming.ResolveRegionName("tr").Contains("Turkey") &&
              ServerNaming.ResolveRegionName("greenland").Contains("Greenland") &&
              ServerNaming.ResolveRegionName("nl_amsterdam").Contains("Netherlands"),
            "ServerNaming resolves readable server names from region ids without raw identifiers");
        Check(MainLogic.FilterServerTargets(trTargets, "Istanbul", false, Array.Empty<string>()).Count == 2,
            "ServerNaming city is searchable");
        Check(MainLogic.FilterServerTargets(trTargets, "Turkey", false, Array.Empty<string>()).Count == 2,
            "ServerNaming country name is searchable");
        Check(MainLogic.FormatBytes(0) == "0 B" && MainLogic.FormatBytes(1024) == "1.0 KB" &&
              MainLogic.FormatBytes(1024 * 1024) == "1.0 MB" && MainLogic.FormatBytes(-1) == "—",
            "Tunnel stats byte formatting");
    }

    private static void TestStableFavorites()
    {
        ServerNaming.ResetNumberCache();
        try
        {
            bool allCodes = true;
            bool allNames = true;
            foreach (var code in MainLogic.KnownCountryCodes())
            {
                if (MainLogic.CountryCodeForRegionId(code) != code)
                {
                    allCodes = false;
                    Console.WriteLine("COUNTRY CODE FAIL " + code + " -> " + MainLogic.CountryCodeForRegionId(code));
                }
                string english = MainLogic.CountryEnglishName(code);
                string nameId = Regex.Replace(english.ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
                string resolved = MainLogic.CountryCodeForRegionId(nameId);
                if (resolved != code)
                {
                    allNames = false;
                    Console.WriteLine("COUNTRY NAME FAIL " + code + " " + nameId + " -> " + resolved);
                }
            }
            Check(allCodes, "CountryCodeForRegionId resolves every known country code");
            Check(allNames, "CountryCodeForRegionId resolves every full English country name");
            Check(MainLogic.CountryCodeForRegionId("austria") == "AT" &&
                  MainLogic.CountryCodeForRegionId("armenia") == "AM" &&
                  MainLogic.CountryCodeForRegionId("israel") == "IL" &&
                  MainLogic.CountryCodeForRegionId("greenland") == "GL" &&
                  MainLogic.CountryCodeForRegionId("uk") == "GB" &&
                  MainLogic.CountryCodeForRegionId("ukraine") == "UA" &&
                  MainLogic.CountryCodeForRegionId("us_california") == "US",
                "CountryCodeForRegionId fixes Austria, Armenia, Israel, Greenland, UK and Ukraine flags");

            var austriaRegion = new RegionInfo { Id = "austria", Name = "Austria", Country = "AT" };
            var emptyCountryRegion = new RegionInfo { Id = "austria", Name = "Austria", Country = "" };
            Check(ServerNaming.CountryCode(austriaRegion) == "AT" &&
                  ServerNaming.CountryName(austriaRegion) == "Austria" &&
                  ServerNaming.CountryCode(emptyCountryRegion) == "AT",
                "server-list country field supplies the flag and falls back to the fixed region mapping");

            IReadOnlyList<TrayMenuEntry> BuildTray(UiSettings traySettings, IReadOnlyList<ServerTarget> list)
            {
                var described = ServerNaming.Describe(list);
                var map = new Dictionary<string, ServerNaming.ResolvedServerFavorite>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in list)
                {
                    if (!described.TryGetValue(item.Key, out var info)) continue;
                    string stable = MainLogic.FavoriteKey(item);
                    var resolved = new ServerNaming.ResolvedServerFavorite(
                        stable, item.RegionId, item.Server.Ip, item.Server.Cn, info.DisplayName, ServerNaming.CountryCode(item.Region));
                    map[stable] = resolved;
                    map[MainLogic.FavoriteKey(item.RegionId, item.Server.Cn)] = resolved;
                }
                return TrayMenuBuilder.Build(new QuickStatus(), busy: false, canCancelConnect: false, traySettings,
                    key => map.TryGetValue(key, out var found)
                        ? found
                        : new ServerNaming.ResolvedServerFavorite(key, "", "", "", "", ""));
            }

            var austriaTargets = ServerHealthLogic.Flatten(new[]
            {
                new RegionInfo
                {
                    Id = "austria", Name = "Austria", Country = "AT",
                    AwgServers = new List<ServerEntry> { new("198.51.100.50", "AT-1", 1338) },
                },
            });
            var austriaKey = MainLogic.FavoriteKey(austriaTargets[0]);
            var austriaSettings = new UiSettings
            {
                Favorites = new List<string> { austriaKey },
                HomeFavoriteSlots = new List<string> { austriaKey },
            };
            var austriaMenu = BuildTray(austriaSettings, austriaTargets);
            Check(austriaKey == "austria||1" &&
                  austriaMenu.First(e => e.Kind == TrayMenuEntryKind.Favorite).CountryCode == "AT" &&
                  austriaMenu.First(e => e.Kind == TrayMenuEntryKind.Favorite).Text == "Austria",
                "stable key supports a country without a city and the tray flag uses the server-list country");

            var oldRegion = new RegionInfo
            {
                Id = "nl_amsterdam", Name = "NL Amsterdam", Country = "NL",
                AwgServers = new List<ServerEntry>
                {
                    new("198.51.100.2", "CN-old-2", 1338),
                    new("198.51.100.1", "CN-old-1", 1338),
                },
            };
            var oldTargets = ServerHealthLogic.Flatten(new[] { oldRegion });
            var oldInfos = ServerNaming.Describe(oldTargets);
            var oldOne = oldTargets.Single(t => t.Server.Ip == "198.51.100.1");
            var oldTwo = oldTargets.Single(t => t.Server.Ip == "198.51.100.2");
            string keyOne = MainLogic.FavoriteKey(oldOne);
            string keyTwo = MainLogic.FavoriteKey(oldTwo);
            Check(keyOne == "nl_amsterdam|Amsterdam|1" && keyTwo == "nl_amsterdam|Amsterdam|2" &&
                  oldInfos[oldOne.Key].DisplayName == "Netherlands - Amsterdam 1" &&
                  MainLogic.TryParseStableFavoriteKey(keyOne, out var parsedRegion, out var parsedCity, out var parsedNumber) &&
                  parsedRegion == "nl_amsterdam" && parsedCity == "Amsterdam" && parsedNumber == 1 &&
                  !MainLogic.TryParseFavoriteKey(keyOne, out _, out _) &&
                  !MainLogic.TryParseStableFavoriteKey("nl_amsterdam|CN-old-1", out _, out _, out _),
                "stable favorite key uses the visible city and number and parses distinctly from legacy keys");

            var stableSettings = new UiSettings
            {
                Favorites = new List<string> { keyOne, keyTwo },
                HomeFavoriteSlots = new List<string> { keyOne, keyTwo, "", "", "", "", "", "", "", "", "", "" },
            };
            var newRegion = new RegionInfo
            {
                Id = "nl_amsterdam", Name = "NL Amsterdam", Country = "NL",
                AwgServers = new List<ServerEntry>
                {
                    new("198.51.100.2", "CN-new-2", 1338),
                    new("198.51.100.1", "CN-new-1", 1338),
                },
            };
            var newTargets = ServerHealthLogic.Flatten(new[] { newRegion });
            var newInfos = ServerNaming.Describe(newTargets);
            var newOne = newTargets.Single(t => t.Server.Ip == "198.51.100.1");
            var newTwo = newTargets.Single(t => t.Server.Ip == "198.51.100.2");
            Check(MainLogic.FavoriteKey(newOne) == keyOne && MainLogic.FavoriteKey(newTwo) == keyTwo &&
                  newInfos[newOne.Key].DisplayName == "Netherlands - Amsterdam 1" &&
                  newInfos[newTwo.Key].DisplayName == "Netherlands - Amsterdam 2" &&
                  MainLogic.IsFavorite(stableSettings, newOne) && MainLogic.IsFavorite(stableSettings, newTwo),
                "numbering and stable keys stay unchanged after PIA changes server CNs");
            var stableSnapshot = stableSettings.Favorites.ToList();
            var stableSlotsSnapshot = stableSettings.HomeFavoriteSlots!.ToList();
            Check(!MainLogic.MigrateFavorites(stableSettings, newTargets) &&
                  stableSettings.Favorites.SequenceEqual(stableSnapshot) &&
                  stableSettings.HomeFavoriteSlots!.SequenceEqual(stableSlotsSnapshot),
                "favorite migration changes nothing after a CN change and re-run");
            ServerNaming.ResetNumberCache();
            var restartInfos = ServerNaming.Describe(newTargets);
            Check(restartInfos[newOne.Key].DisplayName == newInfos[newOne.Key].DisplayName &&
                  restartInfos[newTwo.Key].DisplayName == newInfos[newTwo.Key].DisplayName &&
                  MainLogic.FavoriteKey(newOne) == keyOne && MainLogic.FavoriteKey(newTwo) == keyTwo,
                "numbering stays unchanged after clearing the cache and re-running the naming pass");

            var legacySettings = new UiSettings
            {
                Favorites = new List<string>
                {
                    "nl_amsterdam|CN-old-1", "nl_amsterdam|CN-old-2", "nl_amsterdam|CN-old-1", "missing|CN-x",
                },
                HomeFavoriteSlots = new List<string>
                {
                    "nl_amsterdam|CN-old-1", "nl_amsterdam|CN-old-2", "nl_amsterdam|CN-old-1", "missing|CN-x",
                },
            };
            Check(MainLogic.MigrateFavorites(legacySettings, newTargets) &&
                  legacySettings.Favorites.SequenceEqual(new[] { keyOne, keyTwo, "missing|CN-x" }) &&
                  legacySettings.HomeFavoriteSlots!.Take(4).SequenceEqual(new[] { keyOne, keyTwo, "", "missing|CN-x" }) &&
                  legacySettings.HomeFavoriteSlots.Skip(4).All(s => s.Length == 0),
                "legacy CN favorites and duplicates merge once to stable keys without dropping valid or unavailable favorites");
            var mixedSettings = new UiSettings
            {
                Favorites = new List<string> { keyTwo, "nl_amsterdam|CN-old-1", "nl_amsterdam|CN-old-1" },
            };
            Check(MainLogic.MigrateFavorites(mixedSettings, newTargets) &&
                  mixedSettings.Favorites.SequenceEqual(new[] { keyTwo, keyOne }),
                "favorite migration keeps a valid favorite and merges a stale duplicate into the remaining server");

            var dir = Path.Combine(Path.GetTempPath(), "PiaConfigFavTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string settingsPath = Path.Combine(dir, "settings.json");
                string cachePath = Path.Combine(dir, "serverlist-v7.json");
                File.WriteAllText(settingsPath,
                    "{\"favorites\":[\"nl_amsterdam|CN-old-1\",\"nl_amsterdam|CN-old-2\",\"nl_amsterdam|CN-old-1\"]," +
                    "\"homeFavoriteSlots\":[\"nl_amsterdam|CN-old-1\",\"nl_amsterdam|CN-old-2\",\"nl_amsterdam|CN-old-1\",\"\",\"\",\"\",\"\",\"\",\"\",\"\"]}",
                    new UTF8Encoding(false));
                string rawList =
                    "{\"regions\":[{\"id\":\"nl_amsterdam\",\"name\":\"NL Amsterdam\",\"country\":\"NL\",\"servers\":{\"awg\":[" +
                    "{\"ip\":\"198.51.100.1\",\"cn\":\"CN-new-1\"},{\"ip\":\"198.51.100.2\",\"cn\":\"CN-new-2\"}]}}]}";
                ServerListCache.Write(rawList, DateTimeOffset.UtcNow, cachePath);
                bool firstMigration = SettingsStore.MigrateFavoritesFromCache(settingsPath, cachePath);
                var saved = SettingsStore.Load(settingsPath);
                Check(firstMigration &&
                      saved.Favorites.SequenceEqual(new[] { keyOne, keyTwo }) &&
                      saved.HomeFavoriteSlots!.Take(3).SequenceEqual(new[] { keyOne, keyTwo, "" }) &&
                      File.Exists(settingsPath + ".bak") &&
                      File.ReadAllText(settingsPath + ".bak").Contains("CN-old-1", StringComparison.Ordinal),
                    "settings favorite migration backs up settings.json once and saves stable keys");
                Check(!SettingsStore.MigrateFavoritesFromCache(settingsPath, cachePath) &&
                      SettingsStore.Load(settingsPath).Favorites.SequenceEqual(new[] { keyOne, keyTwo }),
                    "settings favorite migration is idempotent on later starts");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            var twelveServers = new List<ServerEntry>();
            var twelveNewServers = new List<ServerEntry>();
            for (int i = 1; i <= 12; i++)
            {
                twelveServers.Add(new ServerEntry("203.0.113." + i.ToString(CultureInfo.InvariantCulture), "T-old-" + i, 1338));
                twelveNewServers.Add(new ServerEntry("203.0.113." + i.ToString(CultureInfo.InvariantCulture), "T-new-" + i, 1338));
            }
            var twelveTargets = ServerHealthLogic.Flatten(new[]
            {
                new RegionInfo { Id = "tr", Name = "Turkey", Country = "TR", AwgServers = twelveServers },
            });
            ServerNaming.Describe(twelveTargets);
            var twelveKeys = twelveTargets
                .Select(t => MainLogic.FavoriteKey(t))
                .OrderBy(k => int.Parse(k.Split('|')[2], CultureInfo.InvariantCulture))
                .ToList();
            var twelveSettings = new UiSettings
            {
                Favorites = twelveKeys.ToList(),
                HomeFavoriteSlots = twelveKeys.ToList(),
            };
            var twelveMenu = BuildTray(twelveSettings, twelveTargets);
            var twelveFavorites = twelveMenu.Where(e => e.Kind == TrayMenuEntryKind.Favorite).ToList();
            Check(twelveKeys.Count == 12 && twelveKeys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 12 &&
                  twelveFavorites.Count == 12 &&
                  twelveFavorites.Select(e => e.FavoriteKey).SequenceEqual(twelveKeys.Take(12)) &&
                  twelveFavorites.Select(e => e.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 12 &&
                  twelveFavorites.All(e => e.CountryCode == "TR"),
                "tray menu shows all twelve home slots in order with no duplicates");
            var duplicateSlotSettings = new UiSettings
            {
                Favorites = twelveKeys.ToList(),
                HomeFavoriteSlots = new List<string> { twelveKeys[0], twelveKeys[0], twelveKeys[1] },
            };
            var duplicateSlotMenu = BuildTray(duplicateSlotSettings, twelveTargets);
            Check(duplicateSlotMenu.Where(e => e.Kind == TrayMenuEntryKind.Favorite)
                      .Select(e => e.FavoriteKey).SequenceEqual(new[] { twelveKeys[0], twelveKeys[1] }),
                "tray menu skips duplicate and empty home slots");

            var twelveNewTargets = ServerHealthLogic.Flatten(new[]
            {
                new RegionInfo { Id = "tr", Name = "Turkey", Country = "TR", AwgServers = twelveNewServers },
            });
            var twelveNewMenu = BuildTray(twelveSettings, twelveNewTargets);
            var twelveNewFavorites = twelveNewMenu.Where(e => e.Kind == TrayMenuEntryKind.Favorite).ToList();
            Check(twelveNewFavorites.Count == 12 &&
                  twelveNewFavorites.Select(e => e.FavoriteKey).SequenceEqual(twelveFavorites.Select(e => e.FavoriteKey)) &&
                  twelveNewFavorites.Select(e => e.Text).SequenceEqual(twelveFavorites.Select(e => e.Text)) &&
                  !MainLogic.MigrateFavorites(twelveSettings, twelveNewTargets) &&
                  twelveSettings.Favorites.SequenceEqual(twelveKeys) &&
                  twelveSettings.HomeFavoriteSlots!.SequenceEqual(twelveKeys),
                "tray menu and home slots stay unchanged after PIA changes every server CN");
        }
        finally
        {
            ServerNaming.ResetNumberCache();
        }
    }

    private static void TestTrayLogic()
    {
        var disconnected = new QuickStatus();
        var connected = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "147.90.21.29", ServerCn = "Server-11338-4a", ExitIp = "147.90.21.111", ServiceExists = true, ServiceRunning = true, StateExists = true };
        var connectedNoCn = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "147.90.21.29", ExitIp = "147.90.21.111", ServiceExists = true, ServiceRunning = true, StateExists = true };
        var leftover = new QuickStatus { StateExists = true, ServiceRunning = true, Connected = false };

        Check(TrayLogic.StatusText(disconnected, false) == "قطع", "TrayLogic disconnected text");
        Check(TrayLogic.StatusText(connected, false) == "متصل - \u2066Server-11338-4a\u2069",
            "TrayLogic connected text uses server name");
        Check(TrayLogic.StatusText(connected, false, "Turkey - Istanbul 1") == "متصل - \u2066Turkey - Istanbul 1\u2069",
            "TrayLogic connected text uses display name");
        Check(TrayLogic.ConnectedLabel(connected, "Turkey - Istanbul 1") == "متصل - \u2066Turkey - Istanbul 1\u2069",
            "TrayLogic connected label shows display name next to connected");
        Check(!TrayLogic.StatusText(connected, false, "Turkey - Istanbul 1").Contains("147.90.21.111"),
            "TrayLogic connected text omits exit IP");
        var trayNow = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);
        var trayConnected = new QuickStatus
        {
            Connected = true,
            Region = "nl_amsterdam",
            ServerIp = "147.90.21.29",
            ServerCn = "Server-11338-4a",
            StartedAtUtc = trayNow.AddHours(-1).AddMinutes(-2).AddSeconds(-3),
        };
        string tooltip = TrayLogic.TrayTooltip(trayConnected, "Netherlands - Amsterdam 1", trayNow);
        Check((tooltip.Contains("PiaConfig") || tooltip.StartsWith("متصل")) && tooltip.Contains("متصل") &&
              tooltip.Contains("Netherlands - Amsterdam 1") && tooltip.Contains("147.90.21.29") &&
              tooltip.Contains("01:02:03") && tooltip.Length <= TrayLogic.TrayTextMaxLength,
            "TrayLogic connected tooltip shows server, IP and connection duration");
        string tooltipNoStart = TrayLogic.TrayTooltip(new QuickStatus
        {
            Connected = true,
            ServerIp = "147.90.21.29",
            ServerCn = "Server-1",
        }, null, trayNow);
        Check(tooltipNoStart.Contains("Server-1") && tooltipNoStart.Contains("147.90.21.29") &&
              !tooltipNoStart.Contains("00:00:00"),
            "TrayLogic connected tooltip omits duration when the start time is unknown");
        string longTooltip = TrayLogic.TrayTooltip(new QuickStatus
        {
            Connected = true,
            ServerIp = "147.90.21.29",
            ServerCn = "Server-1",
            StartedAtUtc = trayNow.AddHours(-25),
        }, "United States - Los Angeles - Streaming Optimized - Long Server Name", trayNow);
        Check(longTooltip.Length <= TrayLogic.TrayTextMaxLength &&
              longTooltip.Contains("147.90.21.29") && longTooltip.Contains("25:00:00"),
            "TrayLogic tooltip stays within the 63-character tray limit and keeps IP and duration");
        Check(TrayLogic.TrayTooltip(new QuickStatus(), "Server", trayNow) == "PiaConfig" &&
              TrayLogic.FormatTooltipDuration(TimeSpan.FromSeconds(-5)) == "00:00:00" &&
              TrayLogic.FormatTooltipDuration(TimeSpan.FromHours(100).Add(TimeSpan.FromMinutes(5))) == "100:05:00",
            "TrayLogic tray tooltip handles disconnected and long durations");
        Check(TrayLogic.StatusText(disconnected, true).Contains("در حال"), "TrayLogic busy text");
        Check(!TrayLogic.NeedsDisconnectPrompt(disconnected), "TrayLogic no exit prompt when clean");
        Check(TrayLogic.NeedsDisconnectPrompt(connected), "TrayLogic exit prompt when connected");
        Check(TrayLogic.NeedsDisconnectPrompt(leftover), "TrayLogic exit prompt on leftovers");
        Check(TrayLogic.VisualState(connected, false) == TrayVisualState.Connected, "TrayLogic connected visual");
        Check(TrayLogic.VisualState(disconnected, false) == TrayVisualState.Ready, "TrayLogic initial visual is ready");
        Check(TrayLogic.VisualState(disconnected, false, userDisconnected: true) == TrayVisualState.Disconnected,
            "TrayLogic user-disconnected visual is gray state");
        Check(TrayLogic.VisualState(disconnected, true, connecting: true) == TrayVisualState.Connecting,
            "TrayLogic connecting visual is distinct");
        Check(TrayLogic.VisualState(disconnected, true) == TrayVisualState.Busy, "TrayLogic busy visual");
        Check(TrayLogic.StatusText(connectedNoCn, false) == "متصل - \u2066147.90.21.29\u2069", "TrayLogic connected text falls back to server IP");
        Check(TrayLogic.ConnectMenuLabel(new UiSettings()) == "اتصال", "TrayLogic connect label without last region");
        Check(TrayLogic.IsToggleClickAction("toggle") && TrayLogic.IsToggleClickAction(" TOGGLE ") &&
              !TrayLogic.IsToggleClickAction("window") && !TrayLogic.IsToggleClickAction(null),
            "TrayLogic resolves the tray click action");
        string connectLabelPlain = TrayLogic.ConnectMenuLabel(new UiSettings { LastRegion = "greenland" });
        string connectLabelLatin = TrayLogic.ConnectMenuLabel(
            new UiSettings { LastRegion = "us_california" }, "United States - us_washington_dc");
        Check(connectLabelPlain.Contains("greenland") &&
              connectLabelLatin == "اتصال به United States - us_washington_dc" &&
              !connectLabelLatin.Any(c => c == '\u2066' || c == '\u2067' || c == '\u2068' || c == '\u2069' ||
                                           (c >= '\u202A' && c <= '\u202E')),
            "TrayLogic connect label uses plain text without isolate characters");
        Check(TrayLogic.PreferredServerIp(new UiSettings { LastServerRegion = "tr", LastServerIp = "5.6.7.8" }, "tr") == "5.6.7.8" &&
              TrayLogic.PreferredServerIp(new UiSettings { LastServerRegion = "", LastServerIp = "5.6.7.8" }, "tr") == "5.6.7.8" &&
              TrayLogic.PreferredServerIp(new UiSettings { LastServerRegion = "nl", LastServerIp = "5.6.7.8" }, "tr") is null &&
              TrayLogic.PreferredServerIp(new UiSettings { LastServerRegion = "tr", LastServerIp = "" }, "tr") is null,
            "TrayLogic preferred IP only applies when the last server region matches");
        Check(TrayLogic.LastErrorOrDefault(new[] { "first", "last error" }, "fallback") == "last error", "TrayLogic last error picks last line");
        Check(TrayLogic.LastErrorOrDefault(Array.Empty<string>(), "fallback") == "fallback", "TrayLogic last error fallback");
        var genericOnly = new List<string> { "ERROR PC-3010: connection failed on all 3 candidate servers and the tunnel was removed." };
        var specificOutput = new List<string> { "  ERROR PC-3006: tunnel verification timed out (no handshake/traffic within 25s)" };
        Check(TrayLogic.BestError(specificOutput, genericOnly, "fallback").Contains("PC-3006"), "TrayLogic BestError surfaces specific error over generic PC-3010");
        Check(TrayLogic.BestError(new List<string>(), new List<string> { "ERROR PC-2005: TLS verification failed" }, "fallback").Contains("PC-2005"), "TrayLogic BestError uses error list");
        Check(TrayLogic.BestError(new List<string>(), genericOnly, "fallback").Contains("PC-3010"), "TrayLogic BestError falls back to generic PC-3010");
        Check(TrayLogic.BestError(new List<string>(), new List<string>(), "fallback") == "fallback", "TrayLogic BestError fallback");
        Check(TrayLogic.CleanupRetryDelayMs(1) == 5000 && TrayLogic.CleanupRetryDelayMs(2) == 10000 &&
              TrayLogic.CleanupRetryDelayMs(3) == 20000,
            "TrayLogic cleanup retry backoff grows from 5 to 20 seconds");
        Check(TrayLogic.CleanupRetryDelayMs(4) == TrayLogic.CleanupRetryMaxDelayMs &&
              TrayLogic.CleanupRetryDelayMs(10) == TrayLogic.CleanupRetryMaxDelayMs &&
              TrayLogic.CleanupRetryDelayMs(0) == TrayLogic.CleanupRetryBaseDelayMs,
            "TrayLogic cleanup retry backoff is capped at 30 seconds");
        Check(ImportantEvents.ParseLine("2026-01-02T03:04:05Z [WARN] [PC-8126] incomplete cleanup") != null &&
              ImportantEvents.ParseLine("2026-01-02T03:04:06Z [WARN] [PC-8127] retry failed") != null &&
              ImportantEvents.ParseLine("2026-01-02T03:04:07Z [INFO] [PC-8128] retry succeeded") != null,
            "ImportantEvents surfaces cleanup retry scheduled, failed and succeeded events");

        Check(TrayLogic.NormalizeExitChoice(null) == TrayLogic.ExitChoiceAsk &&
              TrayLogic.NormalizeExitChoice("disconnect") == TrayLogic.ExitChoiceDisconnect &&
              TrayLogic.NormalizeExitChoice(" KEEP ") == TrayLogic.ExitChoiceKeep &&
              TrayLogic.NormalizeExitChoice("bogus") == TrayLogic.ExitChoiceAsk &&
              TrayLogic.RememberedExitDisconnect(TrayLogic.ExitChoiceDisconnect) == true &&
              TrayLogic.RememberedExitDisconnect(TrayLogic.ExitChoiceKeep) == false &&
              TrayLogic.RememberedExitDisconnect(TrayLogic.ExitChoiceAsk) is null &&
              TrayLogic.ExitChoiceSetting(true, remember: true) == TrayLogic.ExitChoiceDisconnect &&
              TrayLogic.ExitChoiceSetting(false, remember: true) == TrayLogic.ExitChoiceKeep &&
              TrayLogic.ExitChoiceSetting(true, remember: false) == TrayLogic.ExitChoiceAsk &&
              TrayLogic.RememberExitText.Contains("همیشه"),
            "TrayLogic normalizes and applies the remembered exit choice");
        string exitSettingsPath = Path.Combine(Path.GetTempPath(), "PiaConfigExitChoice-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var exitSettings = new UiSettings { ExitChoice = TrayLogic.ExitChoiceKeep };
            SettingsStore.Save(exitSettings, exitSettingsPath);
            Check(SettingsStore.Load(exitSettingsPath).ExitChoice == TrayLogic.ExitChoiceKeep,
                "SettingsStore round trips the remembered exit choice");
            File.WriteAllText(exitSettingsPath, "{\"exitChoice\":\"invalid\"}", new UTF8Encoding(false));
            Check(SettingsStore.Load(exitSettingsPath).ExitChoice == TrayLogic.ExitChoiceAsk,
                "SettingsStore sanitizes an invalid exit choice back to ask");
        }
        finally
        {
            try { File.Delete(exitSettingsPath); } catch { }
        }
    }

    private static void TestTunnelMonitorLogic()
    {
        Check(TunnelLogic.IsTunnelHealthy("147.90.21.111", "13.83.42.96", "147.90.21.111"), "Tunnel monitor healthy when exit IP matches");
        Check(!TunnelLogic.IsTunnelHealthy("13.83.42.96", "13.83.42.96", "147.90.21.111"), "Tunnel monitor unhealthy when public IP is baseline (leak)");
        Check(!TunnelLogic.IsTunnelHealthy(null, "13.83.42.96", "147.90.21.111"), "Tunnel monitor unhealthy when probe fails");
        Check(!TunnelLogic.IsTunnelHealthy("5.6.7.8", "13.83.42.96", "147.90.21.111"), "Tunnel monitor unhealthy when exit IP changed unexpectedly");
        Check(TunnelLogic.IsTunnelHealthy("5.6.7.8", "13.83.42.96", ""), "Tunnel monitor accepts any non-baseline IP when exit IP unknown");
        Check(TunnelLogic.IsTunnelHealthy("5.6.7.8", "", ""), "Tunnel monitor accepts any IP when baselines unknown");

        var servers = new List<ServerEntry>
        {
            new("1.1.1.1", "a", 1338),
            new("2.2.2.2", "b", 1338),
            new("3.3.3.3", "c", 1338),
            new("4.4.4.4", "d", 1338),
        };
        var excluded = TunnelLogic.SelectConnectCandidates(servers, new[] { "1.1.1.1" }, 3);
        Check(excluded.Count == 3 && excluded.All(s => s.Ip != "1.1.1.1") && excluded[0].Ip == "2.2.2.2", "Tunnel monitor excludes previous server and picks other candidates");
        var onlyOne = new List<ServerEntry> { new("1.1.1.1", "a", 1338) };
        var fallback = TunnelLogic.SelectConnectCandidates(onlyOne, new[] { "1.1.1.1" }, 3);
        Check(fallback.Count == 1 && fallback[0].Ip == "1.1.1.1", "Tunnel monitor falls back to same server in single-server region");
        var twoServers = new List<ServerEntry> { new("1.1.1.1", "a", 1338), new("2.2.2.2", "b", 1338) };
        var otherFirst = TunnelLogic.SelectConnectCandidates(twoServers, new[] { "1.1.1.1" }, 3);
        Check(otherFirst.Count == 2 && otherFirst[0].Ip == "2.2.2.2" && otherFirst[1].Ip == "1.1.1.1", "Tunnel monitor tries other server first and previous only as last resort");
        var noExclude = TunnelLogic.SelectConnectCandidates(servers, null, 3);
        Check(noExclude.Count == 3 && noExclude[0].Ip == "1.1.1.1", "Tunnel monitor default candidates unchanged without exclusions");
        var preferred = TunnelLogic.SelectConnectCandidates(servers, null, 3, "3.3.3.3");
        Check(preferred.Count == 3 && preferred[0].Ip == "3.3.3.3", "Tunnel monitor puts preferred selected server first");
        var preferredExcluded = TunnelLogic.SelectConnectCandidates(servers, new[] { "3.3.3.3" }, 3, "3.3.3.3");
        Check(preferredExcluded.Count == 3 && preferredExcluded[0].Ip == "1.1.1.1" && preferredExcluded.All(s => s.Ip != "3.3.3.3"), "Tunnel monitor drops preferred server when excluded");
        Check(TunnelLogic.PickReconnectRegion("us_california", "greenland") == "us_california", "Tunnel monitor prefers status region");
        Check(TunnelLogic.PickReconnectRegion("", "greenland") == "greenland", "Tunnel monitor falls back to remembered region");
        Check(TunnelLogic.PickReconnectRegion(" ", "") == "", "Tunnel monitor returns empty when no region known");
        Check(TunnelLogic.ShouldReconnectAfterLoss(new QuickStatus { StateExists = true, StateStatus = "connected" }), "Tunnel monitor reconnects when connected state remains but tunnel is down");
        Check(!TunnelLogic.ShouldReconnectAfterLoss(new QuickStatus { StateExists = false, StateStatus = "" }), "Tunnel monitor stops after clean external disconnect");
        Check(!TunnelLogic.ShouldReconnectAfterLoss(new QuickStatus { StateExists = true, StateStatus = "connecting" }), "Tunnel monitor ignores non-connected leftover state");
    }

    private static void TestBug0023MonitorDisconnectRace()
    {
        var transient = new QuickStatus
        {
            ServiceExists = true,
            ServiceRunning = false,
            StateExists = true,
            LeaseExists = true,
            StateStatus = "connected",
            Connected = false,
            Region = "tr",
            ServerIp = "203.0.113.10",
        };
        Check(TunnelLogic.ShouldReconnectAfterLoss(transient),
            "BUG-0023 reproduction: a mid-disconnect snapshot (service stopped, state still connected) satisfies the old reconnect predicate");
        var cleanDisconnected = new QuickStatus
        {
            ServiceExists = false,
            ServiceRunning = false,
            StateExists = false,
            StateStatus = "",
            Connected = false,
        };
        var lost = new QuickStatus
        {
            ServiceExists = true,
            ServiceRunning = false,
            StateExists = true,
            StateStatus = "connected",
            Connected = false,
            Region = "tr",
            ServerIp = "203.0.113.10",
        };
        var stillConnected = new QuickStatus
        {
            ServiceExists = true,
            ServiceRunning = true,
            StateExists = true,
            StateStatus = "connected",
            Connected = true,
            Region = "tr",
            ServerIp = "203.0.113.10",
        };
        Check(TunnelLogic.DecideMonitorLossAfterRecheck(operationBusy: true, verifiedStatus: null) == MonitorLossDecision.WaitForOperation &&
              TunnelLogic.DecideMonitorLossAfterRecheck(operationBusy: false, verifiedStatus: null) == MonitorLossDecision.WaitForOperation &&
              TunnelLogic.DecideMonitorLossAfterRecheck(operationBusy: false, verifiedStatus: cleanDisconnected) == MonitorLossDecision.ExternalDisconnect &&
              TunnelLogic.DecideMonitorLossAfterRecheck(operationBusy: false, verifiedStatus: lost) == MonitorLossDecision.Reconnect &&
              TunnelLogic.DecideMonitorLossAfterRecheck(operationBusy: false, verifiedStatus: stillConnected) == MonitorLossDecision.StillConnected,
            "BUG-0023 monitor defers while an operation is busy and trusts the rechecked status before reconnecting");
        using var held = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 2500, out _, out var heldError);
        Check(held is not null, "BUG-0023 test holds the operation mutex like a CLI disconnect" + (heldError is not null ? " (" + heldError + ")" : ""));
        if (held is not null)
        {
            using var probe = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 150, out bool timedOut, out var probeError);
            Check(probe is null && timedOut && probeError is null &&
                  TunnelLogic.DecideMonitorLossAfterRecheck(operationBusy: probe is null, verifiedStatus: null) == MonitorLossDecision.WaitForOperation,
                "BUG-0023 monitor tick defers reconnect while an external CLI disconnect holds the operation mutex");
        }
    }

    private static void TestTunnelStatsAndProbePolicy()
    {
        const string sample = "private_key=secret\nlisten_port=51820\npublic_key=peer\n" +
                              "last_handshake_time_sec=1700000000\nlast_handshake_time_nsec=500000000\n" +
                              "tx_bytes=5678\nrx_bytes=1234\npersistent_keepalive_interval=25\nerrno=0\n\n";
        var parsed = TunnelStatsReader.Parse(sample);
        Check(parsed.Available && parsed.RxBytes == 1234 && parsed.TxBytes == 5678, "TunnelStats parses rx/tx bytes");
        Check(parsed.LastHandshakeUtc == DateTimeOffset.FromUnixTimeSeconds(1700000000).AddTicks(5_000_000),
            "TunnelStats parses latest handshake timestamp");
        var noHandshake = TunnelStatsReader.Parse("last_handshake_time_sec=0\nlast_handshake_time_nsec=0\nrx_bytes=10\ntx_bytes=20\nerrno=0\n\n");
        Check(noHandshake.Available && noHandshake.LastHandshakeUtc is null && noHandshake.RxBytes == 10,
            "TunnelStats handles zero handshake timestamp");
        var errStats = TunnelStatsReader.Parse("rx_bytes=0\ntx_bytes=0\nerrno=1\n\n");
        Check(!errStats.Available && errStats.Error.Contains("errno"), "TunnelStats reports UAPI errno");
        Check(!TunnelStatsReader.Parse("").Available, "TunnelStats rejects empty response");

        var started = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var fresh = new TunnelStats
        {
            Available = true,
            LastHandshakeUtc = started.AddSeconds(5),
            RxBytes = 100,
            TxBytes = 200,
        };
        Check(TunnelLogic.HasRecentHandshake(fresh, started.AddSeconds(30), TimeSpan.FromSeconds(60)), "TunnelLogic recognizes recent handshake");
        Check(!TunnelLogic.HasRecentHandshake(fresh, started.AddSeconds(200), TimeSpan.FromSeconds(60)), "TunnelLogic rejects stale handshake");
        Check(TunnelLogic.HasDataProgress(fresh, 50), "TunnelLogic recognizes received data progress");
        Check(!TunnelLogic.HasDataProgress(fresh, 100), "TunnelLogic detects no received data progress");
        Check(TunnelLogic.ShouldAcceptConnectAsUnverified(fresh, started, dataPathOk: false),
            "Connect accepts verified handshake+rx when public IP probe failed");
        var noRx = new TunnelStats { Available = true, LastHandshakeUtc = started.AddSeconds(5), RxBytes = 0, TxBytes = 50 };
        Check(!TunnelLogic.ShouldAcceptConnectAsUnverified(noRx, started, dataPathOk: false),
            "Connect requires received data or working data path when public IP probe failed");
        Check(TunnelLogic.ShouldAcceptConnectAsUnverified(noRx, started, dataPathOk: true),
            "Connect accepts working tunnel data path when public IP probe failed");
        Check(TunnelLogic.ShouldAcceptConnectAsUnverified(null, started, dataPathOk: true),
            "Connect can fall back to data path when UAPI stats are unavailable");
        var stale = new TunnelStats { Available = true, LastHandshakeUtc = started.AddSeconds(-10), RxBytes = 100, TxBytes = 100 };
        Check(!TunnelLogic.ShouldAcceptConnectAsUnverified(stale, started, dataPathOk: false),
            "Connect rejects handshake from before this connection attempt");

        var failureStart = started;
        Check(TunnelLogic.EvaluateMonitorHealth(true, false, null, started, failureStart, 0, 0) == TunnelMonitorVerdict.Healthy,
            "Monitor public IP success is healthy");
        Check(TunnelLogic.EvaluateMonitorHealth(false, true, null, started.AddSeconds(20), failureStart, 0, 1) == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Monitor keeps tunnel when public IP probe fails but data path is alive");
        var progressed = new TunnelStats { Available = true, LastHandshakeUtc = started, RxBytes = 500, TxBytes = 500 };
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, progressed, started.AddSeconds(20), failureStart, 100, 2) == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Monitor keeps tunnel when AWG rx data progresses");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, new TunnelStats { Available = true, LastHandshakeUtc = failedHandshakeTime(), RxBytes = 100, TxBytes = 100 },
                started.AddSeconds(20), failureStart, 100, 2) == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Monitor keeps tunnel when a new handshake arrives after probe failure");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, progressed, started.AddSeconds(20), failureStart, 500, TunnelLogic.DeadServerFailureThreshold) == TunnelMonitorVerdict.DeadServer,
            "Monitor declares dead server when probe/data/stat evidence is absent after observation window");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, progressed, started.AddSeconds(20), failureStart, 500, TunnelLogic.DeadServerFailureThreshold - 1) == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Monitor waits for enough consecutive failed probes before dead verdict");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, progressed, started.AddSeconds(5), failureStart, 500, TunnelLogic.DeadServerFailureThreshold) == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Monitor waits for observation window before dead verdict");

        DateTimeOffset failedHandshakeTime() => failureStart.AddSeconds(5);
    }

    private static void TestDeadServerAndIdleTunnelHealth()
    {
        var started = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var failureStart = started.AddSeconds(10);

        // Dead server: the peer never replies, so rx stays flat while the local stack keeps
        // transmitting keepalives/retransmits and tx_bytes keeps growing.
        var deadServerStats = new TunnelStats
        {
            Available = true,
            LastHandshakeUtc = failureStart.AddSeconds(-30),
            RxBytes = 1200,
            TxBytes = 9900,
        };
        Check(!TunnelLogic.HasDataProgress(deadServerStats, 1200),
            "HasDataProgress ignores tx-only growth (dead server keeps transmitting)");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, deadServerStats, failureStart.AddSeconds(20), failureStart, 1200, TunnelLogic.DeadServerFailureThreshold) == TunnelMonitorVerdict.DeadServer,
            "Monitor detects dead server even when tx_bytes keeps growing");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, deadServerStats, failureStart.AddSeconds(20), failureStart, 1200, 1) == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Monitor does not declare dead server on the first failed probe");
        Check(TunnelLogic.EvaluateMonitorHealth(false, false, deadServerStats, failureStart.AddSeconds(20), failureStart, 1200, TunnelLogic.DeadServerFailureThreshold - 1) == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Monitor does not declare dead server on a second consecutive failed probe");

        // Healthy idle tunnel: no application traffic and no new handshake, but the tunnel's
        // data path (HTTP through tunnel / direct UDP DNS to the tunnel DNS server) still works.
        var idleStats = new TunnelStats
        {
            Available = true,
            LastHandshakeUtc = failureStart.AddSeconds(-60),
            RxBytes = 1200,
            TxBytes = 1200,
        };
        Check(TunnelLogic.EvaluateMonitorHealth(false, true, idleStats, failureStart.AddSeconds(120), failureStart, 1200, 5) == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Monitor keeps a healthy idle tunnel when only the public IP probe fails");
        Check(TunnelLogic.EvaluateMonitorHealth(false, true, null, failureStart.AddSeconds(120), failureStart, 0, 5) == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Monitor keeps a healthy idle tunnel when UAPI stats are unavailable but data path works");
        Check(TunnelLogic.EvaluateMonitorHealth(true, false, idleStats, failureStart.AddSeconds(120), failureStart, 1200, 5) == TunnelMonitorVerdict.Healthy,
            "Monitor reports Healthy when the public IP probe itself succeeds");
    }

    private static void TestMonitorProbeBaselineSequence()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var tracker = new MonitorProbeTracker();
        var firstStats = new TunnelStats { Available = true, LastHandshakeUtc = start.AddSeconds(-120), RxBytes = 1000, TxBytes = 5000 };
        var firstVerdict = tracker.OnProbeFailed(false, firstStats, start);
        Check(firstVerdict == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Probe sequence: first failed probe waits when no previous rx baseline exists");
        Check(tracker.PreviousRxBytes == 1000,
            "Probe sequence: previous check rx baseline is recorded");

        var aliveStats = new TunnelStats { Available = true, LastHandshakeUtc = start.AddSeconds(-120), RxBytes = 2000, TxBytes = 9000 };
        var aliveVerdict = tracker.OnProbeFailed(false, aliveStats, start.AddSeconds(12));
        Check(aliveVerdict == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Probe sequence: tunnel stays alive while rx grows between failed probes");
        Check(tracker.PreviousRxBytes == 2000,
            "Probe sequence: rx baseline advances to the latest failed-probe check");
        Check(tracker.ConsecutiveFailures == 0 && tracker.FailureSinceUtc is null,
            "Probe sequence: alive verdict clears the failure counter and failure start time");

        var deadStats = new TunnelStats { Available = true, LastHandshakeUtc = start.AddSeconds(-180), RxBytes = 2000, TxBytes = 15000 };
        var firstDeadCheck = tracker.OnProbeFailed(false, deadStats, start.AddSeconds(24));
        Check(firstDeadCheck == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Probe sequence: first failed probe after an alive verdict cannot be DeadServer");
        Check(tracker.ConsecutiveFailures == 1 && tracker.FailureSinceUtc == start.AddSeconds(24),
            "Probe sequence: failure streak restarts after an alive verdict");
        var secondDeadCheck = tracker.OnProbeFailed(false, deadStats, start.AddSeconds(36));
        Check(secondDeadCheck == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Probe sequence: second consecutive failed probe is still not DeadServer");
        var deadVerdict = tracker.OnProbeFailed(false, deadStats, start.AddSeconds(48));
        Check(deadVerdict == TunnelMonitorVerdict.DeadServer,
            "Probe sequence: dead server is detected after rx growth stops (baseline is the previous check, not the first failure)");

        var unavailableTracker = new MonitorProbeTracker();
        var unavailableStats = new TunnelStats { Available = false, LastHandshakeUtc = null, RxBytes = 0, TxBytes = 400 };
        Check(TunnelLogic.NextRxBaseline(null) is null && TunnelLogic.NextRxBaseline(unavailableStats) is null,
            "Probe baseline: unavailable stats leave the baseline unknown instead of zero");
        var unavailableVerdict = unavailableTracker.OnProbeFailed(false, unavailableStats, start);
        Check(unavailableVerdict == TunnelMonitorVerdict.ProbeFailedUnknown && unavailableTracker.PreviousRxBytes is null,
            "Probe baseline: first failed probe with unavailable stats keeps baseline unknown");
        var cumulativeStats = new TunnelStats { Available = true, LastHandshakeUtc = start.AddSeconds(-120), RxBytes = 5000, TxBytes = 9000 };
        Check(!TunnelLogic.HasDataProgress(cumulativeStats, null),
            "Probe baseline: HasDataProgress is false when the previous baseline is unknown");
        var cumulativeVerdict = unavailableTracker.OnProbeFailed(false, cumulativeStats, start.AddSeconds(20));
        Check(cumulativeVerdict == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Probe baseline: without a valid previous baseline, cumulative rx does not count as progress (zero is not used)");
        var cumulativeDeadVerdict = unavailableTracker.OnProbeFailed(false, cumulativeStats, start.AddSeconds(40));
        Check(cumulativeDeadVerdict == TunnelMonitorVerdict.DeadServer,
            "Probe baseline: dead server is declared after enough consecutive checks with no rx progress");

        var idleTracker = new MonitorProbeTracker();
        var idleFirst = idleTracker.OnProbeFailed(true, unavailableStats, start);
        Check(idleFirst == TunnelMonitorVerdict.ProbeFailedTunnelAlive,
            "Healthy idle tunnel with unavailable stats and working data path stays alive");
        var idleSecond = idleTracker.OnProbeFailed(true, cumulativeStats, start.AddSeconds(60));
        Check(idleSecond == TunnelMonitorVerdict.ProbeFailedTunnelAlive && idleTracker.ConsecutiveFailures == 0 &&
              idleTracker.FailureSinceUtc is null && idleTracker.PreviousRxBytes == 5000,
            "Healthy idle tunnel stays alive across repeated failed IP probes");
        var idleThird = idleTracker.OnProbeFailed(true, null, start.AddSeconds(120));
        Check(idleThird == TunnelMonitorVerdict.ProbeFailedTunnelAlive && idleTracker.PreviousRxBytes is null,
            "Healthy idle tunnel is not cut when stats are unavailable and data path works");

        tracker.Reset();
        Check(tracker.ConsecutiveFailures == 0 && tracker.FailureSinceUtc is null && tracker.PreviousRxBytes is null,
            "Probe tracker reset clears failure window and previous rx baseline");
    }

    private static void TestIdleTransientErrorAndDeadServerAfterAlive()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        // Requested scenario 1: public IP probe always fails, idle tunnel, one transient error → no reconnect.
        var idleTracker = new MonitorProbeTracker();
        var idleStats = new TunnelStats { Available = true, LastHandshakeUtc = start.AddMinutes(-5), RxBytes = 5000, TxBytes = 5000 };
        bool allAlive = true;
        for (int i = 0; i < 30; i++)
        {
            var verdict = idleTracker.OnProbeFailed(true, idleStats, start.AddSeconds(i * 12));
            if (verdict != TunnelMonitorVerdict.ProbeFailedTunnelAlive) allAlive = false;
        }
        Check(allAlive, "Idle tunnel with always-failing public IP probe stays alive for 30 checks");
        Check(idleTracker.ConsecutiveFailures == 0 && idleTracker.FailureSinceUtc is null &&
              idleTracker.PreviousRxBytes == 5000,
            "Idle tunnel: alive verdicts reset failure counter/window while keeping previous rx baseline");
        var transientVerdict = idleTracker.OnProbeFailed(false, idleStats, start.AddSeconds(30 * 12));
        Check(transientVerdict == TunnelMonitorVerdict.ProbeFailedUnknown,
            "public IP probe always fails, idle tunnel, one transient error → no reconnect");
        Check(idleTracker.ConsecutiveFailures == 1 && idleTracker.FailureSinceUtc == start.AddSeconds(30 * 12),
            "Idle tunnel: transient error starts a new failure streak without reaching DeadServer");
        var recoveredAfterTransient = idleTracker.OnProbeFailed(true, idleStats, start.AddSeconds(30 * 12 + 5));
        Check(recoveredAfterTransient == TunnelMonitorVerdict.ProbeFailedTunnelAlive &&
              idleTracker.ConsecutiveFailures == 0 && idleTracker.FailureSinceUtc is null,
            "Idle tunnel: next alive verdict clears the transient error streak");

        // Requested scenario 2: dead server after long alive period → DeadServer within about 60s.
        var deadTracker = new MonitorProbeTracker();
        var aliveStats = new TunnelStats { Available = true, LastHandshakeUtc = start.AddMinutes(-10), RxBytes = 9000, TxBytes = 9000 };
        for (int i = 0; i < 20; i++)
        {
            deadTracker.OnProbeFailed(true, aliveStats, start.AddSeconds(i * 12));
        }
        Check(deadTracker.ConsecutiveFailures == 0 && deadTracker.PreviousRxBytes == 9000,
            "Dead server after alive period: tracker starts clean with latest rx baseline");
        var deadAt = start.AddSeconds(20 * 12);
        var deadStats = new TunnelStats { Available = true, LastHandshakeUtc = deadAt.AddMinutes(-10), RxBytes = 9000, TxBytes = 13000 };
        // 12s healthy interval + 5s public-IP timeout before the first failed check timestamp, then
        // 5s retry delay + 5s public-IP timeout + 4s active data-path check between checks.
        var firstFailed = deadTracker.OnProbeFailed(false, deadStats, deadAt.AddSeconds(17));
        Check(firstFailed == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Dead server after long alive period: first failed check is not DeadServer");
        var secondFailed = deadTracker.OnProbeFailed(false, deadStats, deadAt.AddSeconds(31));
        Check(secondFailed == TunnelMonitorVerdict.ProbeFailedUnknown,
            "Dead server after long alive period: second failed check is not DeadServer");
        var thirdFailed = deadTracker.OnProbeFailed(false, deadStats, deadAt.AddSeconds(45));
        Check(thirdFailed == TunnelMonitorVerdict.DeadServer,
            "dead server after long alive period → DeadServer");
        Check(!TunnelLogic.HasDataProgress(deadStats, 9000) && deadAt.AddSeconds(45) - deadAt <= TimeSpan.FromSeconds(60),
            "Dead server detection requires rx to be unchanged and stays within about 60 seconds");
    }

    private static void TestDnsProbeBypassesResolverCache()
    {
        var query = DnsProbe.BuildQuery("example.com", 0x1234);
        Check(query.Length == 29 && query[0] == 0x12 && query[1] == 0x34,
            "DnsProbe builds a DNS query with the requested transaction ID");
        Check(query[2] == 0x01 && query[3] == 0x00 && query[4] == 0 && query[5] == 1,
            "DnsProbe query sets recursion-desired and QDCOUNT=1");
        Check(query[12] == 7 && Encoding.ASCII.GetString(query, 13, 7) == "example" && query[20] == 3 &&
              Encoding.ASCII.GetString(query, 21, 3) == "com" && query[24] == 0,
            "DnsProbe encodes the host name as DNS labels");
        Check(query[25] == 0 && query[26] == 1 && query[27] == 0 && query[28] == 1,
            "DnsProbe query asks for an IN A record");

        static byte[] Response(ushort id, ushort flags, ushort qd, ushort an)
        {
            var bytes = new byte[12];
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(0, 2), id);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2, 2), flags);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4, 2), qd);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6, 2), an);
            return bytes;
        }
        Check(DnsProbe.IsValidResponse(Response(0x1234, 0x8180, 1, 1), 0x1234),
            "DnsProbe accepts a matching successful DNS response");
        Check(!DnsProbe.IsValidResponse(Response(0x1235, 0x8180, 1, 1), 0x1234),
            "DnsProbe rejects a response with a different transaction ID");
        Check(!DnsProbe.IsValidResponse(Response(0x1234, 0x0100, 1, 1), 0x1234),
            "DnsProbe rejects a query packet (QR bit not set)");
        Check(!DnsProbe.IsValidResponse(Response(0x1234, 0x8183, 1, 0), 0x1234),
            "DnsProbe rejects NXDOMAIN/error responses");
        Check(!DnsProbe.IsValidResponse(Response(0x1234, 0x8180, 1, 0), 0x1234),
            "DnsProbe rejects responses with no answer records");
        Check(!DnsProbe.IsValidResponse(Response(0x1234, 0x8180, 1, 1).AsSpan(0, 8), 0x1234),
            "DnsProbe rejects truncated DNS responses");

        var servers = DnsProbe.SelectServers(new[] { "10.0.0.243", "bad-ip", "::1", " 10.0.0.243 ", "10.0.0.242" });
        Check(servers.Count == 2 && servers[0].ToString() == "10.0.0.243" && servers[1].ToString() == "10.0.0.242",
            "DnsProbe selects only distinct IPv4 tunnel DNS servers");
        Check(DnsProbe.SelectServers(null).Count == 0, "DnsProbe has no servers when the list is missing");
        Check(!DnsProbe.QueryAsync("example.com", Array.Empty<System.Net.IPAddress>(), 100).GetAwaiter().GetResult(),
            "DnsProbe returns false without DNS servers");
    }

    private static void TestProbeDiagnosticsAndDnsRetries()
    {
        Check(ProbeDiagnostics.Describe(new OperationCanceledException()) == "timeout",
            "Probe diagnostics classifies cancellation/timeout as timeout");
        Check(ProbeDiagnostics.Describe(new TimeoutException()) == "timeout",
            "Probe diagnostics classifies TimeoutException as timeout");
        Check(ProbeDiagnostics.Describe(new SocketException((int)SocketError.TimedOut)) == "socket-TimedOut",
            "Probe diagnostics classifies socket errors");
        var httpError = ProbeDiagnostics.Describe(new HttpRequestException("connect failed for 203.0.113.5", new SocketException((int)SocketError.NetworkUnreachable)));
        Check(httpError.Contains("NetworkUnreachable") && !httpError.Contains("203.0.113.5"),
            "Probe diagnostics keeps exception messages (possible IPs) out of the log");

        using var responder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int responderPort = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        var serverTask = Task.Run(async () =>
        {
            try
            {
                var first = await responder.ReceiveAsync();
                var bad = new byte[12];
                BinaryPrimitives.WriteUInt16BigEndian(bad.AsSpan(0, 2), 0xFFFF);
                BinaryPrimitives.WriteUInt16BigEndian(bad.AsSpan(2, 2), 0x8180);
                BinaryPrimitives.WriteUInt16BigEndian(bad.AsSpan(4, 2), 1);
                BinaryPrimitives.WriteUInt16BigEndian(bad.AsSpan(6, 2), 1);
                await responder.SendAsync(bad, bad.Length, first.RemoteEndPoint);
                var second = await responder.ReceiveAsync();
                ushort id = BinaryPrimitives.ReadUInt16BigEndian(second.Buffer.AsSpan(0, 2));
                var good = new byte[12];
                BinaryPrimitives.WriteUInt16BigEndian(good.AsSpan(0, 2), id);
                BinaryPrimitives.WriteUInt16BigEndian(good.AsSpan(2, 2), 0x8180);
                BinaryPrimitives.WriteUInt16BigEndian(good.AsSpan(4, 2), 1);
                BinaryPrimitives.WriteUInt16BigEndian(good.AsSpan(6, 2), 1);
                await responder.SendAsync(good, good.Length, second.RemoteEndPoint);
            }
            catch
            {
            }
        });
        var retryResult = DnsProbe.QueryDetailedAsync("example.com", new[] { IPAddress.Loopback }, 2000, attempts: 3, port: responderPort).GetAwaiter().GetResult();
        serverTask.Wait(3000);
        Check(retryResult.Ok && retryResult.Failures.Any(f => f.Error == "invalid-response" && f.Attempt == 1),
            "DNS probe retries with a fresh transaction after an invalid response");

        using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int silentPort = ((IPEndPoint)silent.Client.LocalEndPoint!).Port;
        var timeoutResult = DnsProbe.QueryDetailedAsync("example.com", new[] { IPAddress.Loopback }, 600, attempts: 2, port: silentPort).GetAwaiter().GetResult();
        Check(!timeoutResult.Ok && timeoutResult.Failures.Count == 2 &&
              timeoutResult.Failures.All(f => f.Error == "timeout") && timeoutResult.ElapsedMs >= 300,
            "DNS probe reports failure type and elapsed time after all attempts time out");
        Check(DnsProbe.DefaultAttempts >= 2,
            "DNS probe uses multiple attempts by default");
    }

    private static void TestTrayExitLeaseMutex()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigA18Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var leasePath = Path.Combine(dir, "tunnel-lease.json");
            var lease = LeaseStore.NewLease(LeaseModes.OwnedActive, "connected");
            lease.EndpointIp = "147.90.21.29";
            lease.EndpointIfIndex = 5;
            lease.EndpointNextHop = "10.1.0.1";
            Check(LeaseStore.Save(lease, leasePath, 2000, out var saveError), "A18 setup saves the lease" + (saveError is not null ? " (" + saveError + ")" : ""));
            string baseline = File.ReadAllText(leasePath);
            using (var held = NamedMutexGuard.TryAcquire(NamedMutexGuard.OperationMutexName, 3000, out _, out var heldError))
            {
                Check(held is not null, "A18 test holds the operation mutex" + (heldError is not null ? " (" + heldError + ")" : ""));
                bool marked = TrayController.TryMarkDetachedIntentional("user-exit", 120, out bool mutexAcquired, out var markError, leasePath: leasePath, state: new PiaState());
                Check(!marked && !mutexAcquired && markError is not null && markError.Contains("timeout") && File.ReadAllText(leasePath) == baseline,
                    "A18 lease is unchanged when the operation mutex cannot be acquired" + (markError is not null ? " (" + markError + ")" : ""));
            }
            bool markedAfter = TrayController.TryMarkDetachedIntentional("user-exit", 3000, out bool acquiredAfter, out var afterError, leasePath: leasePath, state: new PiaState());
            var updated = LeaseStore.Load(leasePath);
            Check(markedAfter && acquiredAfter && updated is not null && updated.Mode == LeaseModes.DetachedIntentional &&
                  updated.ConnectionId == lease.ConnectionId && updated.Reason == "user-exit" &&
                  updated.EndpointIp == lease.EndpointIp && updated.EndpointIfIndex == lease.EndpointIfIndex &&
                  updated.EndpointNextHop == lease.EndpointNextHop,
                "A18 lease is marked DetachedIntentional only after acquiring the operation mutex" + (afterError is not null ? " (" + afterError + ")" : ""));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestBug001LeaseHeartbeatRecheck()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigBug001Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var leasePath = Path.Combine(dir, "tunnel-lease.json");
            bool stateLoaded = false;
            PiaState? LoadState() { stateLoaded = true; return null; }

            var missing = TrayController.AdoptLeaseForHeartbeat("connected", LoadState, () => (false, false), leasePath);
            Check(missing.TunnelMissing && missing.Lease is null && !stateLoaded && !File.Exists(leasePath),
                "BUG-001 missing tunnel service skips lease creation");

            var stopped = TrayController.AdoptLeaseForHeartbeat("connected", LoadState, () => (true, false), leasePath);
            Check(stopped.TunnelMissing && stopped.Lease is null && !stateLoaded && !File.Exists(leasePath),
                "BUG-001 stopped tunnel service skips lease creation");

            var state = new PiaState
            {
                EndpointIp = "147.90.21.29",
                EndpointIfIndex = 5,
                EndpointNextHop = "10.1.0.1",
            };

            var created = TrayController.AdoptLeaseForHeartbeat("connected", () => null, () => (true, true), leasePath);
            var stored = LeaseStore.Load(leasePath);
            Check(!created.TunnelMissing && created.Error is null && created.Lease is not null && !created.AdoptedExisting &&
                  stored is not null && stored.ConnectionId == created.Lease!.ConnectionId &&
                  stored.Mode == LeaseModes.OwnedActive && stored.Reason == "connected",
                "BUG-001 healthy tunnel with missing state and lease creates a fresh OwnedActive lease");

            var existingLease = created.Lease!;
            var adopted = TrayController.AdoptLeaseForHeartbeat("reconnect", () => null, () => (true, true), leasePath);
            Check(!adopted.TunnelMissing && adopted.Error is null && adopted.Lease is not null && adopted.AdoptedExisting &&
                  adopted.Lease!.ConnectionId == existingLease.ConnectionId && adopted.Lease.Mode == LeaseModes.OwnedActive &&
                  adopted.Lease.Reason == "reconnect",
                "BUG-001 healthy tunnel with missing state still adopts the existing lease");

            File.WriteAllText(leasePath, "{broken lease", new UTF8Encoding(false));
            var repaired = TrayController.AdoptLeaseForHeartbeat("connected", () => state, () => (true, true), leasePath);
            var repairedLease = LeaseStore.Load(leasePath);
            var quarantined = Directory.GetFiles(dir, LeaseStore.QuarantinePrefix + "*" + LeaseStore.QuarantineSuffix);
            Check(!repaired.TunnelMissing && repaired.Error is null && repaired.Lease is not null && !repaired.AdoptedExisting &&
                  repairedLease is not null && repairedLease.Mode == LeaseModes.OwnedActive &&
                  repairedLease.EndpointIp == state.EndpointIp && repairedLease.EndpointIfIndex == state.EndpointIfIndex &&
                  repairedLease.EndpointNextHop == state.EndpointNextHop && quarantined.Length == 1,
                "BUG-001 healthy tunnel with corrupt lease quarantines it and adopts a fresh lease");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestA05DetachPersistence()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigA05Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var leasePath = Path.Combine(dir, "tunnel-lease.json");
            var lease = LeaseStore.NewLease(LeaseModes.OwnedActive, "connected");
            lease.EndpointIp = "147.90.21.29";
            lease.EndpointIfIndex = 5;
            lease.EndpointNextHop = "10.1.0.1";
            Check(LeaseStore.Save(lease, leasePath, 2000, out var saveErr), "A05 setup saves the active lease" + (saveErr is not null ? " (" + saveErr + ")" : ""));

            bool marked = LeaseStore.MarkDetachedIntentional("user-exit", new PiaState(), out var markError, 2000, leasePath);
            var detached = LeaseStore.Load(leasePath);
            Check(marked && markError is null && detached is not null &&
                  detached.Mode == LeaseModes.DetachedIntentional && detached.Reason == "user-exit" &&
                  detached.ConnectionId == lease.ConnectionId &&
                  detached.EndpointIp == lease.EndpointIp && detached.EndpointIfIndex == lease.EndpointIfIndex &&
                  detached.EndpointNextHop == lease.EndpointNextHop && detached.UpdatedAtUtc.Length > 0,
                "A05 MarkDetachedIntentional preserves connectionId and endpoint metadata" + (markError is not null ? " (" + markError + ")" : ""));
            Check(!File.Exists(leasePath + ".tmp"), "A05 MarkDetachedIntentional leaves no temp file");

            using (var held = NamedMutexGuard.TryAcquire(NamedMutexGuard.LeaseMutexName, 3000, out _, out var heldErr))
            {
                Check(held is not null, "A05 test holds the lease mutex" + (heldErr is not null ? " (" + heldErr + ")" : ""));
                string beforeBlocked = File.ReadAllText(leasePath);
                bool blocked = LeaseStore.MarkDetachedIntentional("user-exit", null, out var blockedError, 120, leasePath);
                Check(!blocked && blockedError is not null && blockedError.Contains("timeout") &&
                      File.ReadAllText(leasePath) == beforeBlocked,
                    "A05 MarkDetachedIntentional fails closed under lease mutex contention");
                Check(!File.Exists(leasePath + ".tmp"), "A05 failed detach leaves no partial temp file");
            }

            File.WriteAllText(leasePath, "{broken lease", new UTF8Encoding(false));
            string broken = File.ReadAllText(leasePath);
            using (var fileLock = new FileStream(leasePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool failed = LeaseStore.MarkDetachedIntentional("user-exit", null, out var quarantineError, 2000, leasePath);
                Check(!failed && quarantineError is not null && quarantineError.Contains("quarantined", StringComparison.OrdinalIgnoreCase),
                    "A05 invalid lease with failed quarantine returns false" + (quarantineError is not null ? " (" + quarantineError + ")" : ""));
                Check(File.Exists(leasePath) && File.ReadAllText(leasePath) == broken,
                    "A05 invalid lease file stays intact when quarantine fails");
            }
            Check(!File.Exists(leasePath + ".tmp"), "A05 quarantine failure leaves no temp file");
            Check(File.Exists(leasePath), "A05 detach test file exists before cleanup");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestOwnerBoundaryAndStartTolerance()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        static LeaseOwnerFacts Facts(bool exists, bool startMatch, int processAgeSec, int monitorAgeSec, DateTimeOffset now) => new()
        {
            ProcessExists = exists,
            ProcessStartMatches = startMatch,
            ProcessHeartbeatUtc = now.AddSeconds(-processAgeSec),
            MonitorHeartbeatUtc = now.AddSeconds(-monitorAgeSec),
        };
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 45, 10, now), now) == OwnerState.Alive,
            "A09 exact 45s process heartbeat is Alive (strict > comparison)");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 46, 10, now), now) == OwnerState.Lost,
            "A09 46s process heartbeat is Lost");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 10, 120, now), now) == OwnerState.Alive,
            "A09 exact 120s monitor heartbeat is Alive (strict > comparison)");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 10, 121, now), now) == OwnerState.Unresponsive,
            "A09 121s monitor heartbeat is Unresponsive");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 45, 121, now), now) == OwnerState.Unresponsive,
            "A09 fresh-enough process with stale monitor is Unresponsive");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 46, 119, now), now) == OwnerState.Lost,
            "A08/A09 stale process heartbeat takes precedence over fresh monitor");
        Check(WatchdogLogic.EvaluateOwner(Facts(false, true, 0, 0, now), now) == OwnerState.Lost,
            "A06 missing owner process is Lost even with fresh heartbeats");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, false, 0, 0, now), now) == OwnerState.Lost,
            "A10 start-time mismatch is Lost even with fresh heartbeats");

        var healthy = new TunnelHealthFacts
        {
            CaptureOk = true,
            ServiceExists = true,
            ServiceRunning = true,
            AdapterExists = true,
            AdapterUp = true,
            AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|12|0" },
            Dns = new List<string> { "12|10.0.0.243" },
        };
        var unhealthy = new TunnelHealthFacts
        {
            CaptureOk = true,
            ServiceExists = true,
            ServiceRunning = false,
            AdapterExists = true,
            AdapterUp = true,
            AdapterIfIndex = 12,
        };
        var ownedLease = new TunnelLease
        {
            ConnectionId = "owner-test",
            Mode = LeaseModes.OwnedActive,
            Reason = "connected",
            OwnerPid = 100,
            OwnerProcessStartUtc = "2026-01-01T11:00:00Z",
            OwnerSessionId = 1,
            ProcessHeartbeatUtc = "2026-01-01T12:00:00Z",
            MonitorHeartbeatUtc = "2026-01-01T12:00:00Z",
            UpdatedAtUtc = "2026-01-01T12:00:00Z",
            TunnelServiceName = ServiceManager.TunnelName,
            AdapterName = ServiceManager.TunnelName,
            ExePath = @"C:\Program Files\PiaConfig\PiaConfig.exe",
        };
        static WatchdogInputs Inputs(TunnelLease lease, TunnelHealthFacts health, OwnerState owner, int prior = 0, string wdId = "") => new()
        {
            LeaseStatus = LeaseFileStatus.Valid,
            Lease = lease,
            Health = health,
            Owner = owner,
            PreviousUnhealthyChecks = prior,
            WatchdogConnectionId = wdId,
        };
        var adoptedLost = WatchdogLogic.Decide(Inputs(ownedLease, healthy, OwnerState.Lost));
        Check(adoptedLost.AdoptDetachedObserved && adoptedLost.AdoptReason == "owner-lost" &&
              !adoptedLost.RunCleanup && !adoptedLost.IncrementUnhealthy && !adoptedLost.RemoveTask,
            "A06 crash with healthy tunnel adopts DetachedObserved without teardown");
        var adoptedUnresponsive = WatchdogLogic.Decide(Inputs(ownedLease, healthy, OwnerState.Unresponsive));
        Check(adoptedUnresponsive.AdoptDetachedObserved && adoptedUnresponsive.AdoptReason == "owner-unresponsive" &&
              !adoptedUnresponsive.RunCleanup && !adoptedUnresponsive.IncrementUnhealthy,
            "A08 unresponsive owner with healthy tunnel adopts DetachedObserved and preserves tunnel");
        var unresponsiveFirst = WatchdogLogic.Decide(Inputs(ownedLease, unhealthy, OwnerState.Unresponsive));
        var unresponsiveSecond = WatchdogLogic.Decide(Inputs(ownedLease, unhealthy, OwnerState.Unresponsive, prior: 1, wdId: "owner-test"));
        Check(unresponsiveFirst.IncrementUnhealthy && !unresponsiveFirst.RunCleanup && unresponsiveSecond.RunCleanup,
            "A08 unresponsive owner with unhealthy tunnel requires two consecutive checks");

        // A10 exact start-time tolerance boundary on the live current process.
        int currentPid = Environment.ProcessId;
        var currentStart = ProcessIdentity.CurrentStartUtcIso();
        int currentSession = ProcessIdentity.CurrentSessionId();
        var liveLease = new TunnelLease
        {
            ConnectionId = Guid.NewGuid().ToString("N"),
            Mode = LeaseModes.OwnedActive,
            Reason = "connected",
            OwnerPid = currentPid,
            OwnerProcessStartUtc = currentStart,
            OwnerSessionId = currentSession,
            ProcessHeartbeatUtc = LeaseStore.NowIso(),
            MonitorHeartbeatUtc = LeaseStore.NowIso(),
            UpdatedAtUtc = LeaseStore.NowIso(),
            TunnelServiceName = ServiceManager.TunnelName,
            AdapterName = ServiceManager.TunnelName,
            ExePath = AppPaths.ExePath,
        };
        using (var proc = System.Diagnostics.Process.GetCurrentProcess())
        {
            var actual = new DateTimeOffset(proc.StartTime.ToUniversalTime());
            liveLease.OwnerProcessStartUtc = actual.AddSeconds(2).ToString("o", CultureInfo.InvariantCulture);
            Check(ProcessIdentity.IsOwnerAlive(liveLease, out var plus2Detail),
                "A10 owner start time shifted by exactly 2s is still accepted" + (plus2Detail.Length > 0 ? " (" + plus2Detail + ")" : ""));
            liveLease.OwnerProcessStartUtc = actual.AddSeconds(3).ToString("o", CultureInfo.InvariantCulture);
            Check(!ProcessIdentity.IsOwnerAlive(liveLease, out var plus3Detail) && plus3Detail.Contains("process-start-mismatch"),
                "A10 owner start time shifted by 3s is rejected as PID reuse");
            liveLease.OwnerProcessStartUtc = actual.AddSeconds(-2).ToString("o", CultureInfo.InvariantCulture);
            Check(ProcessIdentity.IsOwnerAlive(liveLease, out _),
                "A10 owner start time shifted by -2s is still accepted");
        }
        liveLease.OwnerProcessStartUtc = currentStart;
        liveLease.OwnerSessionId = currentSession == 0 ? 1 : 0;
        Check(!ProcessIdentity.IsOwnerAlive(liveLease, out var sessionDetail) && sessionDetail == "session-mismatch",
            "A11 different owner session id (including session 0) is rejected");
        liveLease.OwnerSessionId = currentSession;
        Check(ProcessIdentity.IsOwnerAlive(liveLease, out _), "A11 matching owner session id is accepted");
    }

    private static void TestLeaseValidationAndMutexGaps()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigLeaseGapTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "tunnel-lease.json");

            static JsonObject BaseLease()
            {
                return new JsonObject
                {
                    ["connectionId"] = JsonValue.Create("11111111-2222-3333-4444-555555555555"),
                    ["mode"] = JsonValue.Create("OwnedActive"),
                    ["reason"] = JsonValue.Create("connected"),
                    ["ownerPid"] = JsonValue.Create(1234),
                    ["ownerProcessStartUtc"] = JsonValue.Create("2026-12-25T10:00:00Z"),
                    ["ownerSessionId"] = JsonValue.Create(1),
                    ["processHeartbeatUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                    ["monitorHeartbeatUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                    ["updatedAtUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                    ["tunnelServiceName"] = JsonValue.Create(ServiceManager.TunnelName),
                    ["adapterName"] = JsonValue.Create(ServiceManager.TunnelName),
                    ["endpointIp"] = JsonValue.Create("147.90.21.29"),
                    ["endpointIfIndex"] = JsonValue.Create(5),
                    ["endpointNextHop"] = JsonValue.Create("10.1.0.1"),
                    ["exePath"] = JsonValue.Create(@"C:\Program Files\PiaConfig\PiaConfig.exe"),
                };
            }
            LeaseReadResult InspectRaw(string text)
            {
                File.WriteAllText(path, text);
                return LeaseStore.Inspect(path);
            }
            LeaseReadResult InspectObj(JsonObject obj) => InspectRaw(obj.ToJsonString());

            var lowerMode = BaseLease();
            lowerMode["mode"] = JsonValue.Create("detachedobserved");
            var normalized = InspectObj(lowerMode);
            Check(normalized.Status == LeaseFileStatus.Valid && normalized.Lease?.Mode == LeaseModes.DetachedObserved,
                "A12 lease mode is normalized case-insensitively");
            var negativeSession = BaseLease();
            negativeSession["ownerSessionId"] = JsonValue.Create(-1);
            Check(InspectObj(negativeSession).Status == LeaseFileStatus.InvalidLease, "A12 negative ownerSessionId is invalid");
            var nonStringEndpoint = BaseLease();
            nonStringEndpoint["endpointIp"] = JsonValue.Create(123);
            Check(InspectObj(nonStringEndpoint).Status == LeaseFileStatus.InvalidLease, "A12 non-string endpointIp is invalid");
            var emptyIpWithHop = BaseLease();
            emptyIpWithHop["endpointIp"] = JsonValue.Create("");
            emptyIpWithHop["endpointIfIndex"] = JsonValue.Create(0);
            emptyIpWithHop["endpointNextHop"] = JsonValue.Create("10.1.0.1");
            Check(InspectObj(emptyIpWithHop).Status == LeaseFileStatus.InvalidLease,
                "A12 empty endpointIp with non-empty endpointNextHop is invalid");

            // A13: failed lease operations leave no .tmp files and operations succeed after contention clears.
            var lease = LeaseStore.NewLease(LeaseModes.OwnedActive, "connected");
            lease.EndpointIp = "147.90.21.29";
            lease.EndpointIfIndex = 5;
            lease.EndpointNextHop = "10.1.0.1";
            Check(LeaseStore.Save(lease, path, 2000, out _), "A13 setup saves lease");
            string baseline = File.ReadAllText(path);
            using (var held = NamedMutexGuard.TryAcquire(NamedMutexGuard.LeaseMutexName, 3000, out _, out _))
            {
                Check(held is not null, "A13 test holds lease mutex");
                Check(!LeaseStore.Update(l => { l.Reason = "x"; return true; }, path, 120, out _), "A13 Update fails closed under contention");
                Check(!LeaseStore.MarkDetachedIntentional("user-exit", null, out _, 120, path), "A13 MarkDetachedIntentional fails closed under contention");
                Check(File.ReadAllText(path) == baseline, "A13 lease file is unchanged after failed operations");
                Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "A13 failed lease operations leave no partial .tmp files");
            }
            Check(LeaseStore.Update(l => { l.Reason = "updated"; return true; }, path, 2000, out var updateErr) &&
                  LeaseStore.Load(path)?.Reason == "updated",
                "A13 Update succeeds after lease mutex contention clears" + (updateErr is not null ? " (" + updateErr + ")" : ""));
            Check(LeaseStore.MarkDetachedIntentional("user-exit", null, out var markErr, 2000, path) &&
                  LeaseStore.Load(path)?.Mode == LeaseModes.DetachedIntentional,
                "A13 MarkDetachedIntentional succeeds after lease mutex contention clears" + (markErr is not null ? " (" + markErr + ")" : ""));
            File.WriteAllText(path, "{invalid lease", new UTF8Encoding(false));
            Check(LeaseStore.QuarantineIfInvalid(out var qPath, out var qErr, path, timeoutMs: 2000) &&
                  qPath is not null && !File.Exists(path),
                "A13 QuarantineIfInvalid succeeds after lease mutex contention clears" + (qErr is not null ? " (" + qErr + ")" : ""));
            Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "A13 successful operations leave no .tmp files");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestRecoveryDecisionMatrixGaps()
    {
        static RecoveryInspection Active(StateFileHealth stateHealth, LeaseFileStatus leaseHealth, bool captureOk = true, bool serviceRunning = true)
            => new()
            {
                StateHealth = stateHealth,
                State = stateHealth == StateFileHealth.Valid ? new PiaState { Status = "connected" } : null,
                LeaseHealth = leaseHealth,
                ServiceExists = serviceRunning,
                ServiceRunning = serviceRunning,
                CaptureOk = captureOk,
                TunnelAdapterExists = captureOk,
                TunnelAdapterUp = captureOk,
                TunnelAdapterIfIndex = captureOk ? 12 : 0,
            };
        static RecoveryInspection Idle(StateFileHealth stateHealth, LeaseFileStatus leaseHealth, bool sessionConf = false)
            => new()
            {
                StateHealth = stateHealth,
                LeaseHealth = leaseHealth,
                SessionConfExists = sessionConf,
            };

        var missingActiveValid = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.Missing, LeaseFileStatus.Valid));
        Check(missingActiveValid.PreserveTunnel && !missingActiveValid.RunDisconnectCleanup && !missingActiveValid.QuarantineCorruptLease,
            "A15 missing state + healthy active tunnel + valid lease preserves tunnel");
        var missingActiveCorrupt = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.Missing, LeaseFileStatus.CorruptJson));
        Check(missingActiveCorrupt.PreserveTunnel && missingActiveCorrupt.QuarantineCorruptLease && missingActiveCorrupt.ReportUnresolved,
            "A15 missing state + healthy active tunnel + corrupt lease preserves and quarantines lease");
        var corruptActiveInvalid = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.CorruptJson, LeaseFileStatus.InvalidLease));
        Check(corruptActiveInvalid.PreserveTunnel && corruptActiveInvalid.QuarantineCorruptState && corruptActiveInvalid.QuarantineCorruptLease,
            "A15 corrupt state + active tunnel + invalid lease preserves tunnel and quarantines both files");
        var invalidActiveMissing = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.InvalidState, LeaseFileStatus.Missing));
        Check(invalidActiveMissing.PreserveTunnel && invalidActiveMissing.QuarantineCorruptState && !invalidActiveMissing.RunDisconnectCleanup,
            "A15 invalid state + active tunnel preserves tunnel and quarantines state");
        var captureFailedActive = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.CorruptJson, LeaseFileStatus.Missing, captureOk: false));
        Check(captureFailedActive.PreserveTunnel && captureFailedActive.ReportUnresolved && !captureFailedActive.RunDisconnectCleanup,
            "A15 failed capture with running service preserves tunnel conservatively");
        var stoppedMissing = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.Missing, LeaseFileStatus.Missing, serviceRunning: false));
        Check(!stoppedMissing.PreserveTunnel && stoppedMissing.RunDisconnectCleanup,
            "A15 missing state + stopped service leftovers runs conservative cleanup");

        var idleInvalidState = RecoveryLogic.DecideStartupRecovery(Idle(StateFileHealth.InvalidState, LeaseFileStatus.Missing));
        Check(idleInvalidState.QuarantineCorruptState && !idleInvalidState.RunDisconnectCleanup && idleInvalidState.ReportUnresolved,
            "A15 invalid state with no resources quarantines only");
        var idleCorruptLease = RecoveryLogic.DecideStartupRecovery(Idle(StateFileHealth.Missing, LeaseFileStatus.CorruptJson));
        Check(idleCorruptLease.RunDisconnectCleanup && !idleCorruptLease.QuarantineCorruptLease,
            "A15 corrupt lease leftover enters cleanup without separate quarantine race");
        var idleInvalidLease = RecoveryLogic.DecideStartupRecovery(Idle(StateFileHealth.Missing, LeaseFileStatus.InvalidLease));
        Check(idleInvalidLease.RunDisconnectCleanup && idleInvalidLease.ReportUnresolved,
            "A15 invalid lease leftover enters cleanup with unresolved report");
        var idleConf = RecoveryLogic.DecideStartupRecovery(Idle(StateFileHealth.Missing, LeaseFileStatus.Missing, sessionConf: true));
        Check(idleConf.RunDisconnectCleanup, "A15 leftover session.conf enters cleanup");
        var idleNothing = RecoveryLogic.DecideStartupRecovery(Idle(StateFileHealth.Missing, LeaseFileStatus.Missing));
        Check(!idleNothing.PreserveTunnel && !idleNothing.RunDisconnectCleanup && !idleNothing.QuarantineCorruptState,
            "A15 clean start does nothing");

        var validConnectedInvalidLease = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.Valid, LeaseFileStatus.InvalidLease));
        Check(validConnectedInvalidLease.PreserveTunnel && validConnectedInvalidLease.QuarantineCorruptLease &&
              validConnectedInvalidLease.ReportUnresolved,
            "A15 valid connected state + running service + invalid lease preserves and quarantines lease");
        var validStoppedInvalidLease = RecoveryLogic.DecideStartupRecovery(Active(StateFileHealth.Valid, LeaseFileStatus.InvalidLease, serviceRunning: false));
        Check(!validStoppedInvalidLease.PreserveTunnel && validStoppedInvalidLease.RunDisconnectCleanup &&
              validStoppedInvalidLease.ReportUnresolved && !validStoppedInvalidLease.QuarantineCorruptLease,
            "A15 valid connected state with stopped service and invalid lease cleans up through disconnect");
        var validConnecting = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Valid,
            State = new PiaState { Status = "connecting" },
            LeaseHealth = LeaseFileStatus.Missing,
        };
        var connectingPlan = RecoveryLogic.DecideStartupRecovery(validConnecting);
        Check(!connectingPlan.PreserveTunnel && connectingPlan.RunDisconnectCleanup,
            "A15 valid connecting state with no tunnel runs cleanup");
    }

    private static void TestWatchdogCoverageGaps()
    {
        static TunnelHealthFacts HealthyFacts() => new()
        {
            CaptureOk = true,
            ServiceExists = true,
            ServiceRunning = true,
            AdapterExists = true,
            AdapterUp = true,
            AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|12|0" },
            Dns = new List<string> { "12|10.0.0.243,10.0.0.242", "5|10.1.0.2" },
        };
        static TunnelLease Lease(string mode, string id = "lease-1") => new()
        {
            ConnectionId = id,
            Mode = mode,
            Reason = "connected",
            OwnerPid = mode is LeaseModes.OwnedActive or LeaseModes.Connecting ? 100 : 0,
            OwnerProcessStartUtc = mode is LeaseModes.OwnedActive or LeaseModes.Connecting ? "2026-01-01T11:00:00Z" : "",
            OwnerSessionId = 1,
            ProcessHeartbeatUtc = "2026-01-01T12:00:00Z",
            MonitorHeartbeatUtc = "2026-01-01T12:00:00Z",
            UpdatedAtUtc = "2026-01-01T12:00:00Z",
            TunnelServiceName = ServiceManager.TunnelName,
            AdapterName = ServiceManager.TunnelName,
            ExePath = @"C:\Program Files\PiaConfig\PiaConfig.exe",
        };
        static WatchdogInputs In(LeaseFileStatus status, TunnelLease? lease, TunnelHealthFacts health,
            OwnerState owner = OwnerState.Lost, bool stateFile = false, bool conf = false, string wdId = "", int prior = 0)
            => new()
            {
                LeaseStatus = status,
                Lease = lease,
                StateFileExists = stateFile,
                SessionConfExists = conf,
                Health = health,
                Owner = owner,
                WatchdogConnectionId = wdId,
                PreviousUnhealthyChecks = prior,
            };

        // B01: healthy structural matrix
        var healthy = HealthyFacts();
        var healthyResult = WatchdogLogic.EvaluateHealth(healthy);
        Check(healthyResult.Healthy && healthyResult.Determinate && healthyResult.Reasons.Count == 0,
            "B01 complete structural tunnel is healthy without reasons");
        foreach (var mode in new[] { LeaseModes.OwnedActive, LeaseModes.Connecting })
        {
            var d = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(mode), healthy, OwnerState.Alive));
            Check(d.Action == "passive-owner-alive" && !d.RunCleanup && !d.AdoptDetachedObserved &&
                  !d.IncrementUnhealthy && !d.RemoveTask && !d.QuarantineLease,
                "B01 healthy " + mode + " with live owner is passive");
        }
        foreach (var mode in new[] { LeaseModes.DetachedIntentional, LeaseModes.DetachedObserved })
        {
            var d = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(mode), healthy));
            Check(d.Action == "passive-detached-healthy" && !d.RunCleanup && !d.AdoptDetachedObserved &&
                  !d.IncrementUnhealthy && !d.RemoveTask,
                "B01 healthy " + mode + " is passive without cleanup");
        }
        var adoptMissing = WatchdogLogic.Decide(In(LeaseFileStatus.Missing, null, healthy));
        Check(adoptMissing.AdoptDetachedObserved && adoptMissing.AdoptReason == "startup-adopt" &&
              !adoptMissing.RunCleanup && !adoptMissing.IncrementUnhealthy,
            "B01 healthy tunnel with missing lease adopts startup-adopt");

        // B02: service missing / not running exact reasons
        var serviceMissing = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = false, ServiceRunning = false,
            AdapterExists = healthy.AdapterExists, AdapterUp = healthy.AdapterUp, AdapterIfIndex = healthy.AdapterIfIndex,
            Routes = healthy.Routes, Dns = healthy.Dns,
        };
        var serviceMissingResult = WatchdogLogic.EvaluateHealth(serviceMissing);
        Check(!serviceMissingResult.Healthy && serviceMissingResult.Reasons.Count == 1 &&
              serviceMissingResult.Reasons[0] == "service-missing",
            "B02 missing service reports only service-missing");
        var serviceStopped = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = false,
            AdapterExists = healthy.AdapterExists, AdapterUp = healthy.AdapterUp, AdapterIfIndex = healthy.AdapterIfIndex,
            Routes = healthy.Routes, Dns = healthy.Dns,
        };
        var serviceStoppedResult = WatchdogLogic.EvaluateHealth(serviceStopped);
        Check(!serviceStoppedResult.Healthy && serviceStoppedResult.Reasons.Count == 1 &&
              serviceStoppedResult.Reasons[0] == "service-not-running",
            "B02 stopped service reports only service-not-running");
        var detachedStoppedFirst = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.DetachedIntentional), serviceStopped));
        var detachedStoppedSecond = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.DetachedIntentional), serviceStopped, prior: 1, wdId: "lease-1"));
        Check(detachedStoppedFirst.IncrementUnhealthy && !detachedStoppedFirst.RunCleanup && detachedStoppedSecond.RunCleanup,
            "B02 stopped service requires two consecutive checks before cleanup");

        // B03: adapter missing / down exact reasons
        var adapterMissing = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = false, AdapterUp = false, AdapterIfIndex = 0,
            Routes = healthy.Routes, Dns = healthy.Dns,
        };
        var adapterMissingResult = WatchdogLogic.EvaluateHealth(adapterMissing);
        Check(!adapterMissingResult.Healthy && adapterMissingResult.Reasons.Count == 1 &&
              adapterMissingResult.Reasons[0] == "adapter-missing",
            "B03 missing adapter reports only adapter-missing");
        var adapterDown = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = false, AdapterIfIndex = 12,
            Routes = healthy.Routes, Dns = healthy.Dns,
        };
        var adapterDownResult = WatchdogLogic.EvaluateHealth(adapterDown);
        Check(!adapterDownResult.Healthy && adapterDownResult.Reasons.Count == 1 &&
              adapterDownResult.Reasons[0] == "adapter-down",
            "B03 down adapter reports only adapter-down");

        // B04: missing routes / wrong interface / zero ifIndex
        var routeZeroMissing = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = new List<string> { "128.0.0.0/1|0.0.0.0|12|0" },
            Dns = healthy.Dns,
        };
        Check(WatchdogLogic.EvaluateHealth(routeZeroMissing).Reasons.SequenceEqual(new[] { "route-0.0.0.0/1-missing" }),
            "B04 missing 0.0.0.0/1 reports route-0.0.0.0/1-missing");
        var routeOneMissing = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0" },
            Dns = healthy.Dns,
        };
        Check(WatchdogLogic.EvaluateHealth(routeOneMissing).Reasons.SequenceEqual(new[] { "route-128.0.0.0/1-missing" }),
            "B04 missing 128.0.0.0/1 reports route-128.0.0.0/1-missing");
        var wrongInterfaceRoutes = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|5|0", "128.0.0.0/1|0.0.0.0|5|0" },
            Dns = healthy.Dns,
        };
        var wrongIfResult = WatchdogLogic.EvaluateHealth(wrongInterfaceRoutes);
        Check(!wrongIfResult.Healthy && wrongIfResult.Reasons.Contains("route-0.0.0.0/1-missing") &&
              wrongIfResult.Reasons.Contains("route-128.0.0.0/1-missing"),
            "B04 routes on another interface do not satisfy tunnel route health");
        var zeroIfIndex = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = true, AdapterIfIndex = 0,
            Routes = healthy.Routes, Dns = healthy.Dns,
        };
        Check(!WatchdogLogic.EvaluateHealth(zeroIfIndex).Healthy, "B04 adapter with ifIndex 0 is unhealthy");

        // B05: DNS missing
        var dnsOtherInterface = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = healthy.Routes,
            Dns = new List<string> { "5|10.1.0.2" },
        };
        var dnsResult = WatchdogLogic.EvaluateHealth(dnsOtherInterface);
        Check(!dnsResult.Healthy && dnsResult.Reasons.SequenceEqual(new[] { "dns-missing" }),
            "B05 DNS only on another interface reports dns-missing");
        var dnsEmptyForTunnel = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true,
            AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = healthy.Routes,
            Dns = new List<string> { "12|", "5|10.1.0.2" },
        };
        Check(WatchdogLogic.EvaluateHealth(dnsEmptyForTunnel).Reasons.SequenceEqual(new[] { "dns-missing" }),
            "B05 empty DNS list for tunnel interface reports dns-missing");

        // B06 / B11: capture failure preserves counters and skips destructive decisions
        var captureFailed = new TunnelHealthFacts { CaptureOk = false };
        var captureHealth = WatchdogLogic.EvaluateHealth(captureFailed);
        Check(!captureHealth.Healthy && !captureHealth.Determinate && captureHealth.Reasons.SequenceEqual(new[] { "capture-failed" }),
            "B06 capture failure is indeterminate with capture-failed reason");
        var capDecision = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.DetachedIntentional), captureFailed, prior: 1, wdId: "lease-1"));
        Check(capDecision.SkipDestructive && !capDecision.QuarantineLease && !capDecision.AdoptDetachedObserved &&
              !capDecision.IncrementUnhealthy && !capDecision.ResetUnhealthy && !capDecision.RunCleanup && !capDecision.RemoveTask &&
              capDecision.NextUnhealthyChecks == 0,
            "B06/B11 capture failure preserves unhealthy counter and skips all destructive actions");
        var capInvalid = WatchdogLogic.Decide(In(LeaseFileStatus.InvalidLease, null, captureFailed));
        Check(capInvalid.SkipDestructive && capInvalid.QuarantineLease && !capInvalid.RunCleanup,
            "B06 capture failure still allows safe invalid-lease quarantine");
        var resetHealthy = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.DetachedIntentional), healthy, prior: 1, wdId: "lease-1"));
        Check(resetHealthy.ResetUnhealthy && !resetHealthy.RunCleanup && !resetHealthy.IncrementUnhealthy,
            "B07/B11 repaired healthy tunnel resets the unhealthy counter");
        var priorTwo = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.DetachedObserved), serviceStopped, prior: 2, wdId: "lease-1"));
        Check(priorTwo.RunCleanup, "B12 persisted prior count >= 2 triggers cleanup on the next unhealthy tick");

        // B08: missing cells from the lease x owner x health matrix
        var unresponsiveUnhealthy = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.OwnedActive), serviceStopped, OwnerState.Unresponsive));
        Check(unresponsiveUnhealthy.IncrementUnhealthy && !unresponsiveUnhealthy.RunCleanup &&
              unresponsiveUnhealthy.CounterKey == "lease-1",
            "B08 owned unresponsive + unhealthy counts under connectionId");
        var connectingLostHealthy = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.Connecting), healthy, OwnerState.Lost));
        Check(connectingLostHealthy.AdoptDetachedObserved && !connectingLostHealthy.RunCleanup,
            "B08 connecting lease with lost owner and healthy tunnel adopts without cleanup");
        var invalidUnhealthy = WatchdogLogic.Decide(In(LeaseFileStatus.InvalidLease, null, serviceMissing));
        Check(invalidUnhealthy.QuarantineLease && invalidUnhealthy.IncrementUnhealthy &&
              !invalidUnhealthy.RunCleanup && invalidUnhealthy.CounterKey == WatchdogLogic.OrphanCounterKey,
            "B08 invalid lease with unhealthy resources counts as orphan");
        var corruptUnhealthySecond = WatchdogLogic.Decide(In(LeaseFileStatus.CorruptJson, null, serviceMissing,
            prior: 1, wdId: WatchdogLogic.OrphanCounterKey));
        Check(corruptUnhealthySecond.QuarantineLease && corruptUnhealthySecond.RunCleanup,
            "B08 corrupt lease with unhealthy resources cleans on second orphan check");

        // B07/B12: counter key change resets count; idle task removal only when nothing exists
        var changedKey = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.OwnedActive), serviceStopped,
            OwnerState.Lost, prior: 1, wdId: "other-id"));
        Check(changedKey.IncrementUnhealthy && !changedKey.RunCleanup && changedKey.NextUnhealthyChecks == 1,
            "B07 changed connectionId resets unhealthy count to 1");
        var idle = new TunnelHealthFacts { CaptureOk = true };
        var idleDecision = WatchdogLogic.Decide(In(LeaseFileStatus.Missing, null, idle));
        Check(idleDecision.RemoveTask && !idleDecision.RunCleanup, "B12 idle with no files or resources removes task");
        var stateOnlyDecision = WatchdogLogic.Decide(In(LeaseFileStatus.Missing, null, idle, stateFile: true));
        Check(stateOnlyDecision.RunCleanup && !stateOnlyDecision.RemoveTask, "B12 leftover state file runs file cleanup, not task removal");
        var confOnlyDecision = WatchdogLogic.Decide(In(LeaseFileStatus.Missing, null, idle, conf: true));
        Check(confOnlyDecision.RunCleanup && !confOnlyDecision.RemoveTask, "B12 leftover session.conf runs cleanup");
        var leaseOnlyDecision = WatchdogLogic.Decide(In(LeaseFileStatus.Valid, Lease(LeaseModes.DetachedIntentional), idle));
        Check(!leaseOnlyDecision.RemoveTask, "B12 present lease prevents idle task removal");

        // B10: exact adapter identity / current ifIndex / unrelated adapters
        var adapters = new SystemState
        {
            Adapters = new List<AdapterInfo>
            {
                new() { Name = "Ethernet", IfIndex = 5, Status = "Up" },
                new() { Name = "PIAConfigTunnel", IfIndex = 15, Status = "Up" },
                new() { Name = "PIAConfigTunnel2", IfIndex = 16, Status = "Up" },
                new() { Name = "Hiddify", Description = "TUN", IfIndex = 20, Status = "Up" },
                new() { Name = "sing-box", Description = "wintun", IfIndex = 21, Status = "Up" },
            },
            Routes = new List<string>
            {
                "0.0.0.0/0|10.2.0.1|5|0",
                "0.0.0.0/1|0.0.0.0|15|0",
                "0.0.0.0/1|0.0.0.0|16|0",
            },
            Dns = new List<string> { "15|10.0.0.243", "16|10.9.9.9" },
        };
        Check(NetworkOps.CurrentTunnelIfIndex(adapters) == 15, "B10 CurrentTunnelIfIndex matches exact PIAConfigTunnel adapter");
        var caseChanged = new SystemState
        {
            Adapters = new List<AdapterInfo> { new() { Name = "piaconfigtunnel", IfIndex = 31, Status = "Up" } },
        };
        Check(NetworkOps.CurrentTunnelIfIndex(caseChanged) == 31, "B10 tunnel adapter name matching is case-insensitive");
        var otherTunnels = NetworkOps.OtherTunnels(adapters.Adapters);
        Check(otherTunnels.Any(a => a.Name == "Hiddify") && otherTunnels.Any(a => a.Name == "sing-box") &&
              !otherTunnels.Any(a => string.Equals(a.Name, ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase)) &&
              !otherTunnels.Any(a => a.Name == "Ethernet"),
            "B10 OtherTunnels lists Hiddify/sing-box and excludes Ethernet and PIAConfigTunnel");
        Check(NetworkOps.HasTunnelRouteResidue(adapters, new PiaState()), "B10 tunnel route on current tunnel ifIndex is residue");
        Check(!NetworkOps.HasTunnelDnsResidue(new SystemState
        {
            Adapters = new List<AdapterInfo>
            {
                new() { Name = "PIAConfigTunnel", IfIndex = 15, Status = "Up" },
                new() { Name = "Ethernet", IfIndex = 5, Status = "Up" },
            },
            Dns = new List<string> { "5|10.2.0.2" },
        }, new PiaState()), "B10 DNS on an unrelated adapter is not tunnel DNS residue");
        var onlyOtherAdapterRoutes = new SystemState
        {
            Adapters = new List<AdapterInfo>
            {
                new() { Name = "PIAConfigTunnel", IfIndex = 15, Status = "Up" },
                new() { Name = "PIAConfigTunnel2", IfIndex = 16, Status = "Up" },
            },
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|16|0" },
        };
        Check(!NetworkOps.HasTunnelRouteResidue(onlyOtherAdapterRoutes, new PiaState()),
            "B10 route on a differently named adapter is not PIAConfigTunnel residue");
    }

    private static void TestWatchdogDetachedLiveness()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        static TunnelStats Stats(long rx, DateTimeOffset? handshake, bool available = true) => new()
        {
            Available = available,
            RxBytes = rx,
            TxBytes = rx + 100,
            LastHandshakeUtc = handshake,
        };
        static DetachedLivenessInput In(WatchdogState? prior, bool physical, bool active, TunnelStats stats,
            DateTimeOffset now, string connectionId = "conn-1") => new()
        {
            ConnectionId = connectionId,
            PriorState = prior,
            PhysicalInternetAvailable = physical,
            ActiveDataPathOk = active,
            Stats = stats,
            NowUtc = now,
        };
        static WatchdogState Next(DetachedLivenessDecision decision, string connectionId = "conn-1") => new()
        {
            ConnectionId = connectionId,
            DeadServerChecks = decision.NextDeadServerChecks,
            LastRxBytes = decision.NextLastRxBytes,
            LastHandshakeUtc = decision.NextLastHandshakeUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "",
            LastLivenessTickUtc = decision.NextLastTickUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "",
        };

        var oldHandshake = t0.AddMinutes(-10);
        var deadStats = Stats(5000, oldHandshake);

        // First tick establishes a baseline and never declares dead.
        var baseline = WatchdogLivenessLogic.Evaluate(In(null, true, false, deadStats, t0));
        Check(baseline.Verdict == DetachedLivenessVerdict.Skipped && baseline.NextDeadServerChecks == 0 &&
              baseline.NextLastRxBytes == 5000 && !baseline.RunCleanup &&
              baseline.Action == "passive-detached-baseline",
            "Watchdog detached liveness: first tick only records the rx/handshake baseline");

        // Healthy idle tunnel: active in-tunnel check succeeds even with unchanged rx and old handshake.
        var twoFailures = new WatchdogState
        {
            ConnectionId = "conn-1",
            DeadServerChecks = 2,
            LastRxBytes = 5000,
            LastHandshakeUtc = oldHandshake.ToString("o", CultureInfo.InvariantCulture),
            LastLivenessTickUtc = t0.ToString("o", CultureInfo.InvariantCulture),
        };
        var idleHealthy = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, true, deadStats, t0.AddSeconds(60)));
        Check(idleHealthy.Verdict == DetachedLivenessVerdict.Healthy && idleHealthy.NextDeadServerChecks == 0 &&
              !idleHealthy.RunCleanup && idleHealthy.Action == "passive-detached-healthy",
            "Watchdog detached liveness: healthy idle tunnel is never deleted when the active check works");
        var repeatedHealthy = WatchdogLivenessLogic.Evaluate(In(Next(idleHealthy), true, true, deadStats, t0.AddSeconds(120)));
        Check(repeatedHealthy.Verdict == DetachedLivenessVerdict.Healthy && repeatedHealthy.NextDeadServerChecks == 0 &&
              !repeatedHealthy.RunCleanup,
            "Watchdog detached liveness: repeated healthy idle ticks stay passive");

        // Dead server: active check fails + rx unchanged + no fresh handshake for 3 consecutive ticks.
        var tick1 = WatchdogLivenessLogic.Evaluate(In(Next(baseline), true, false, deadStats, t0.AddSeconds(60)));
        Check(tick1.Verdict == DetachedLivenessVerdict.FailedCounted && tick1.NextDeadServerChecks == 1 &&
              !tick1.RunCleanup && tick1.Action == "detached-dead-server-counted",
            "Watchdog detached liveness: first failed tick counts without cleanup");
        var tick2 = WatchdogLivenessLogic.Evaluate(In(Next(tick1), true, false, deadStats, t0.AddSeconds(120)));
        Check(tick2.Verdict == DetachedLivenessVerdict.FailedCounted && tick2.NextDeadServerChecks == 2 &&
              !tick2.RunCleanup,
            "Watchdog detached liveness: second failed tick still counts without cleanup");
        var tick3 = WatchdogLivenessLogic.Evaluate(In(Next(tick2), true, false, deadStats, t0.AddSeconds(180)));
        Check(tick3.Verdict == DetachedLivenessVerdict.DeadServer && tick3.NextDeadServerChecks == 3 &&
              tick3.RunCleanup && tick3.Action == "cleanup-detached-dead-server",
            "Watchdog detached liveness: third consecutive failed tick requests cleanup only");

        // A single transient failed tick after a healthy period must not trigger cleanup.
        var transient = WatchdogLivenessLogic.Evaluate(In(Next(idleHealthy), true, false, deadStats, t0.AddSeconds(120)));
        Check(transient.Verdict == DetachedLivenessVerdict.FailedCounted && transient.NextDeadServerChecks == 1 &&
              !transient.RunCleanup,
            "Watchdog detached liveness: one transient failed active check does not delete a healthy idle tunnel");
        var recovered = WatchdogLivenessLogic.Evaluate(In(Next(transient), true, true, deadStats, t0.AddSeconds(180)));
        Check(recovered.Verdict == DetachedLivenessVerdict.Healthy && recovered.NextDeadServerChecks == 0 &&
              !recovered.RunCleanup,
            "Watchdog detached liveness: next healthy active check clears the failure streak");

        // Fresh handshake resets the failure streak even when the active check failed.
        var freshHandshake = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, false,
            Stats(5000, t0.AddSeconds(110)), t0.AddSeconds(120)));
        Check(freshHandshake.Verdict == DetachedLivenessVerdict.Healthy && freshHandshake.NextDeadServerChecks == 0 &&
              !freshHandshake.RunCleanup && freshHandshake.Action == "passive-detached-fresh-handshake",
            "Watchdog detached liveness: a fresh handshake keeps the tunnel alive");

        // Rx progress resets; rx reset re-establishes baseline.
        var rxProgress = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, false,
            Stats(5100, oldHandshake), t0.AddSeconds(120)));
        Check(rxProgress.Verdict == DetachedLivenessVerdict.Healthy && rxProgress.NextDeadServerChecks == 0 &&
              !rxProgress.RunCleanup && rxProgress.Action == "passive-detached-rx-progress",
            "Watchdog detached liveness: rx growth keeps the tunnel alive");
        var rxReset = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, false,
            Stats(4900, oldHandshake), t0.AddSeconds(120)));
        Check(rxReset.Verdict == DetachedLivenessVerdict.Skipped && rxReset.NextDeadServerChecks == 0 &&
              !rxReset.RunCleanup && rxReset.NextLastRxBytes == 4900 && rxReset.Action == "passive-detached-rx-reset",
            "Watchdog detached liveness: rx counter reset re-establishes a conservative baseline");

        // Stats unavailable: inconclusive, never counts, clears baseline.
        var statsUnavailable = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, false,
            Stats(0, null, available: false), t0.AddSeconds(120)));
        Check(statsUnavailable.Verdict == DetachedLivenessVerdict.Skipped && statsUnavailable.NextDeadServerChecks == 0 &&
              !statsUnavailable.RunCleanup && statsUnavailable.NextLastRxBytes is null &&
              statsUnavailable.Action == "passive-detached-stats-unavailable",
            "Watchdog detached liveness: unavailable UAPI stats never counts toward dead-server cleanup");

        // Physical internet down: inconclusive, never counts.
        var physicalDown = WatchdogLivenessLogic.Evaluate(In(twoFailures, false, false, deadStats, t0.AddSeconds(120)));
        Check(physicalDown.Verdict == DetachedLivenessVerdict.Skipped && physicalDown.NextDeadServerChecks == 0 &&
              !physicalDown.RunCleanup && physicalDown.Action == "passive-detached-physical-down",
            "Watchdog detached liveness: physical internet loss never counts toward dead-server cleanup");

        // Sleep resume gap: settle fresh baseline, never counts.
        Check(!WatchdogLivenessLogic.IsResumeGap(t0, t0.AddSeconds(60)),
            "Watchdog detached liveness: normal 60s tick gap is not treated as sleep resume");
        Check(WatchdogLivenessLogic.IsResumeGap(t0, t0.AddSeconds(151)),
            "Watchdog detached liveness: long gap is treated as sleep resume");
        var slept = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, false, deadStats, t0.AddSeconds(600)));
        Check(slept.Verdict == DetachedLivenessVerdict.Skipped && slept.NextDeadServerChecks == 0 &&
              !slept.RunCleanup && slept.Action == "passive-detached-resume-settle",
            "Watchdog detached liveness: first tick after sleep resume settles without counting failure");

        // A changed connectionId starts with a fresh baseline.
        var otherConnection = WatchdogLivenessLogic.Evaluate(In(twoFailures, true, false, deadStats,
            t0.AddSeconds(60), connectionId: "conn-2"));
        Check(otherConnection.Verdict == DetachedLivenessVerdict.Skipped && otherConnection.NextDeadServerChecks == 0 &&
              !otherConnection.RunCleanup && otherConnection.Action == "passive-detached-baseline",
            "Watchdog detached liveness: changed connectionId resets the failure streak and baseline");

        // Physical internet availability from captured network state.
        var physicalState = new SystemState
        {
            DefaultRoute = new PhysicalDefaultRoute { IfIndex = 5, NextHop = "10.1.0.1", Alias = "Ethernet" },
            Adapters = new List<AdapterInfo>
            {
                new() { Name = "Ethernet", IfIndex = 5, Status = "Up" },
                new() { Name = "PIAConfigTunnel", IfIndex = 12, Status = "Up" },
            },
        };
        Check(WatchdogLivenessLogic.IsPhysicalInternetAvailable(physicalState, 12),
            "Watchdog detached liveness: up physical default route is detected");
        var tunnelDefaultRoute = new SystemState
        {
            DefaultRoute = new PhysicalDefaultRoute { IfIndex = 12, NextHop = "0.0.0.0" },
            Adapters = physicalState.Adapters,
        };
        Check(!WatchdogLivenessLogic.IsPhysicalInternetAvailable(tunnelDefaultRoute, 12),
            "Watchdog detached liveness: tunnel default route is not proof of physical internet");
        var physicalAdapterDown = new SystemState
        {
            DefaultRoute = physicalState.DefaultRoute,
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Disconnected" } },
        };
        Check(!WatchdogLivenessLogic.IsPhysicalInternetAvailable(physicalAdapterDown, 12),
            "Watchdog detached liveness: down physical adapter means physical internet unavailable");
        Check(!WatchdogLivenessLogic.IsPhysicalInternetAvailable(new SystemState(), 12),
            "Watchdog detached liveness: missing default route means physical internet unavailable");

        Check(WatchdogLivenessLogic.AppliesToDetachedTunnel(true, true, LeaseFileStatus.Valid, LeaseModes.DetachedIntentional, false) &&
              WatchdogLivenessLogic.AppliesToDetachedTunnel(true, true, LeaseFileStatus.Valid, LeaseModes.DetachedObserved, false),
            "Watchdog detached liveness: applies to healthy detached leases");
        Check(!WatchdogLivenessLogic.AppliesToDetachedTunnel(true, true, LeaseFileStatus.Valid, LeaseModes.OwnedActive, false) &&
              !WatchdogLivenessLogic.AppliesToDetachedTunnel(true, true, LeaseFileStatus.Valid, LeaseModes.Connecting, false),
            "Watchdog detached liveness: does not run active dead-server checks for app-owned tunnels");
        Check(!WatchdogLivenessLogic.AppliesToDetachedTunnel(false, true, LeaseFileStatus.Valid, LeaseModes.DetachedIntentional, false) &&
              !WatchdogLivenessLogic.AppliesToDetachedTunnel(true, false, LeaseFileStatus.Valid, LeaseModes.DetachedIntentional, false) &&
              !WatchdogLivenessLogic.AppliesToDetachedTunnel(true, true, LeaseFileStatus.InvalidLease, LeaseModes.DetachedIntentional, false) &&
              !WatchdogLivenessLogic.AppliesToDetachedTunnel(true, true, LeaseFileStatus.Valid, LeaseModes.DetachedIntentional, true),
            "Watchdog detached liveness: skips capture failures, unhealthy tunnels, invalid leases and adoption ticks");

        // Watchdog state persists the liveness baseline and streak between ticks.
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigDetachedLivenessTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var wdPath = Path.Combine(dir, "watchdog-state.json");
            WatchdogStateStore.Save(Next(tick2), wdPath);
            var loaded = WatchdogStateStore.Load(wdPath);
            Check(loaded is not null && loaded.ConnectionId == "conn-1" && loaded.DeadServerChecks == 2 &&
                  loaded.LastRxBytes == 5000 &&
                  WatchdogLivenessLogic.ParseUtc(loaded.LastLivenessTickUtc) == t0.AddSeconds(120) &&
                  WatchdogLivenessLogic.ParseUtc(loaded.LastHandshakeUtc) == oldHandshake,
                "Watchdog detached liveness: state store persists streak, rx baseline and handshake between ticks");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestRouteDnsAndEndpointLogicGaps()
    {
        // D03: route/DNS verification depends on successful capture and current tunnel adapter residue only.
        var state = new PiaState
        {
            TunnelIfIndex = 12,
            EndpointIp = "147.90.21.29",
            EndpointIfIndex = 5,
            EndpointNextHop = "10.1.0.1",
        };
        var unrelatedChanges = new SystemState
        {
            Routes = new List<string> { "0.0.0.0/0|10.2.0.1|5|0", "192.168.77.0/24|0.0.0.0|5|1" },
            Dns = new List<string> { "5|9.9.9.9" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(!NetworkOps.HasTunnelRouteResidue(unrelatedChanges, state),
            "D03 unrelated interface route differences are not tunnel route residue");
        Check(!NetworkOps.HasTunnelDnsResidue(unrelatedChanges, state),
            "D03 unrelated interface DNS differences are not tunnel DNS residue");
        var tunnelDnsOnly = new SystemState
        {
            Adapters = new List<AdapterInfo> { new() { Name = "PIAConfigTunnel", IfIndex = 15, Status = "Up" } },
            Dns = new List<string> { "15|10.0.0.243,10.0.0.242" },
        };
        Check(NetworkOps.HasTunnelDnsResidue(tunnelDnsOnly, state), "D03 DNS on the current tunnel adapter is residue");
        Check(!NetworkOps.HasTunnelRouteResidue(tunnelDnsOnly, state), "D03 DNS residue alone is not route residue");
        var tunnelRouteOnly = new SystemState
        {
            Adapters = new List<AdapterInfo> { new() { Name = "PIAConfigTunnel", IfIndex = 15, Status = "Up" } },
            Routes = new List<string> { "128.0.0.0/1|0.0.0.0|15|0" },
        };
        Check(NetworkOps.HasTunnelRouteResidue(tunnelRouteOnly, state), "D03 route on the current tunnel adapter is residue");
        var finalCaptureFailed = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: true, routesOk: true, dnsOk: true, ipOk: true, captureOk: false, hadAnything: true, hadState: true);
        Check(!finalCaptureFailed.Fully && !finalCaptureFailed.StateCaptured &&
              !finalCaptureFailed.RoutesOk && !finalCaptureFailed.DnsOk,
            "D03 failed final capture prevents routesOk/dnsOk/Fully success");
        var dnsResidue = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: true, routesOk: true, dnsOk: false, ipOk: false, captureOk: true, hadAnything: true, hadState: true);
        Check(!dnsResidue.Fully && dnsResidue.IpOk == false, "D03 DNS residue makes cleanup incomplete and IP is diagnostic only");

        // D05/D07: endpoint /32 cleanup only with valid ownership metadata and exact tuple.
        var noEndpointScript = NetworkOps.BuildCleanupScript("", 0, "", 0);
        Check(!noEndpointScript.Contains("Remove-NetRoute -DestinationPrefix \"\"") &&
              noEndpointScript.Contains("@{ ok = $true }") &&
              noEndpointScript.Split(new[] { "Remove-NetRoute" }, StringSplitOptions.None).Length == 1,
            "D05/D07 cleanup script with no endpoint metadata removes no endpoint route");
        var badEndpointScript = NetworkOps.BuildCleanupScript("not-an-ip", 5, "10.1.0.1", 0);
        Check(!badEndpointScript.Contains("/32"), "D07 invalid endpoint IP removes no endpoint route");
        var zeroIfEndpointScript = NetworkOps.BuildCleanupScript("147.90.21.29", 0, "10.1.0.1", 0);
        Check(!zeroIfEndpointScript.Contains("/32"), "D07 endpoint route requires endpointIfIndex > 0");
        var validEndpointScript = NetworkOps.BuildCleanupScript("147.90.21.29", 5, "10.1.0.1", 0);
        Check(validEndpointScript.Contains("147.90.21.29/32") && validEndpointScript.Contains("-InterfaceIndex 5") &&
              validEndpointScript.Contains("-NextHop '10.1.0.1'"),
            "D07 valid endpoint metadata removes the exact /32 route tuple");
        var defaultHopScript = NetworkOps.BuildCleanupScript("147.90.21.29", 5, "", 0);
        Check(defaultHopScript.Contains("-NextHop '0.0.0.0'"), "D07 empty endpoint next hop uses exact 0.0.0.0 route tuple");
        var endpointRoutes = new List<string> { "147.90.21.29/32|10.1.0.1|5|1", "192.0.2.55/32|10.1.0.1|5|1" };
        Check(WatchdogLogic.HasExactEndpointRoute(endpointRoutes, "147.90.21.29", 5, "10.1.0.1"),
            "D05 exact endpoint route tuple is recognized");
        Check(!WatchdogLogic.HasExactEndpointRoute(endpointRoutes, "147.90.21.29", 5, "10.1.0.9"),
            "D05 endpoint route with a different next hop does not match");
        Check(!WatchdogLogic.HasExactEndpointRoute(endpointRoutes, "147.90.21.29", 6, "10.1.0.1"),
            "D05 endpoint route with a different ifIndex does not match");
        Check(!WatchdogLogic.HasExactEndpointRoute(endpointRoutes, "", 5, "10.1.0.1") &&
              !WatchdogLogic.HasExactEndpointRoute(endpointRoutes, "147.90.21.29", 0, "10.1.0.1"),
            "D07 empty endpoint metadata never proves route ownership");
        Check(WatchdogLogic.HasExactEndpointRoute(new List<string> { "147.90.21.29/32|0.0.0.0|5|1" }, "147.90.21.29", 5, ""),
            "D05 empty next hop metadata matches only the 0.0.0.0 route tuple");
        var endpointWrongHop = new SystemState
        {
            Routes = new List<string> { "147.90.21.29/32|10.1.0.9|5|1" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(!NetworkOps.HasTunnelRouteResidue(endpointWrongHop, state),
            "D05 route for the endpoint with a different next hop is not residue of the verified tuple");
        var endpointExactLeft = new SystemState
        {
            Routes = new List<string> { "147.90.21.29/32|10.1.0.1|5|1" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(NetworkOps.HasTunnelRouteResidue(endpointExactLeft, state),
            "D05 exact endpoint route tuple is detected as residue");
        var unrelated32 = new SystemState
        {
            Routes = new List<string> { "192.0.2.55/32|10.1.0.1|5|1" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(!NetworkOps.HasTunnelRouteResidue(unrelated32, state),
            "D07 unrelated /32 route is not considered endpoint residue");
    }

    private static string ReadNewLog(long startOffset)
    {
        try
        {
            var path = AppPaths.LogFile;
            if (!File.Exists(path)) return "";
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (startOffset > fs.Length) startOffset = 0;
            fs.Position = startOffset;
            using var reader = new StreamReader(fs);
            return reader.ReadToEnd();
        }
        catch
        {
            return "";
        }
    }

    private static string PickUnusedTestIpv4(IEnumerable<string> routes, string prefix)
    {
        var list = routes.ToList();
        for (int i = 240; i <= 253; i++)
        {
            string ip = prefix + i.ToString(CultureInfo.InvariantCulture);
            if (!list.Any(r => r.StartsWith(ip + "/32|", StringComparison.OrdinalIgnoreCase))) return ip;
        }
        return prefix + "254";
    }

    private static bool ResetDnsServersViaPowerShell(int ifIndex)
    {
        try
        {
            Ps.RunPowerShellJson("Set-DnsClientServerAddress -InterfaceIndex " + ifIndex.ToString(CultureInfo.InvariantCulture) +
                                 " -ResetServerAddresses -ErrorAction Stop; @{ ok = $true }", 30000);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("NATIVE dns reset failed: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
    }

    private static void RunNativeNetworkIntegration()
    {
        Console.WriteLine("NATIVE integration admin=" + AppPaths.IsAdministrator());
        Check(AppPaths.IsAdministrator(), "Native network integration runs as Administrator");
        var state = NetworkOps.CaptureState();
        int ifIndex = state.DefaultRoute?.IfIndex ?? 0;
        if (ifIndex <= 0)
        {
            var fallback = state.Adapters.FirstOrDefault(a => a.IfIndex > 0 &&
                string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(a.Name, ServiceManager.TunnelName, StringComparison.OrdinalIgnoreCase));
            ifIndex = fallback?.IfIndex ?? 0;
        }
        Check(ifIndex > 0, "Native network integration finds a real adapter");
        if (ifIndex <= 0) return;
        var adapterInfo = state.Adapters.FirstOrDefault(a => a.IfIndex == ifIndex);
        bool gotRow = NativeNetwork.TryGetIpInterfaceRow(ifIndex, out var originalRow, out uint getError);
        Check(gotRow && originalRow is not null,
            $"Native network integration reads real adapter row ifIndex={ifIndex} error={getError}");
        if (!gotRow || originalRow is null) return;
        int originalMetric = BitConverter.ToInt32(originalRow, NativeNetwork.OffsetIpInterfaceMetric);
        bool originalAuto = originalRow[NativeNetwork.OffsetIpInterfaceUseAutomaticMetric] != 0;
        byte originalSite = originalRow[NativeNetwork.OffsetIpInterfaceSitePrefixLength];
        var originalDns = NetworkOps.DnsForInterface(state, ifIndex);
        string nextHop = state.DefaultRoute?.NextHop ?? "";
        if (string.IsNullOrWhiteSpace(nextHop)) nextHop = "0.0.0.0";
        Console.WriteLine("NATIVE adapter name=" + (adapterInfo?.Name ?? "") + " ifIndex=" + ifIndex +
                          " metric=" + originalMetric + " automatic=" + originalAuto +
                          " sitePrefixLength=" + originalSite + " dns=[" + string.Join(",", originalDns) + "] nextHop=" + nextHop);
        try
        {
            bool setOk = NativeNetwork.TrySetInterfaceMetric(ifIndex, 1, out uint setError);
            var afterState = NetworkOps.CaptureState();
            int metricAfter = afterState.IpInterfaces.FirstOrDefault(i => i.IfIndex == ifIndex)?.Metric ?? -1;
            bool readAfter = NativeNetwork.TryGetIpInterfaceRow(ifIndex, out var afterRow, out uint readError);
            int rowMetric = afterRow is null ? -1 : BitConverter.ToInt32(afterRow, NativeNetwork.OffsetIpInterfaceMetric);
            bool rowAuto = afterRow is not null && afterRow[NativeNetwork.OffsetIpInterfaceUseAutomaticMetric] != 0;
            byte rowSite = afterRow is null ? (byte)255 : afterRow[NativeNetwork.OffsetIpInterfaceSitePrefixLength];
            Console.WriteLine("NATIVE set result=" + setOk + " error=" + setError + " captureMetric=" + metricAfter +
                              " readRow=" + readAfter + " readError=" + readError +
                              " rowMetric=" + rowMetric + " automatic=" + rowAuto + " sitePrefixLength=" + rowSite);
            Check(setOk && setError == 0, "Native TrySetInterfaceMetric succeeds on real adapter");
            Check(metricAfter == 1 && readAfter && afterRow is not null && rowMetric == 1 && !rowAuto && rowSite == 0,
                "Native TrySetInterfaceMetric sets real adapter metric 1 and disables automatic metric with SitePrefixLength 0");
            long logStart = File.Exists(AppPaths.LogFile) ? new FileInfo(AppPaths.LogFile).Length : 0;
            bool invalidOk = NativeNetwork.TrySetInterfaceMetric(0, 1, out uint invalidError);
            string logTail = ReadNewLog(logStart);
            Check(!invalidOk && invalidError != 0 &&
                  logTail.Contains("SetIpInterfaceEntry failed ifIndex=0") &&
                  logTail.Contains("error=" + invalidError.ToString(CultureInfo.InvariantCulture)),
                "Native metric failure logs SetIpInterfaceEntry error code");
        }
        finally
        {
            bool restored = NativeNetwork.SetIpInterfaceRow(originalRow, out uint restoreError);
            NativeNetwork.TryGetIpInterfaceRow(ifIndex, out var restoredRow, out _);
            int restoredMetric = restoredRow is null ? -1 : BitConverter.ToInt32(restoredRow, NativeNetwork.OffsetIpInterfaceMetric);
            bool restoredAuto = restoredRow is not null && restoredRow[NativeNetwork.OffsetIpInterfaceUseAutomaticMetric] != 0;
            Console.WriteLine("NATIVE restore result=" + restored + " error=" + restoreError +
                              " metric=" + restoredMetric + " automatic=" + restoredAuto);
            Check(restored, $"Native network integration restores original adapter metric row error={restoreError}");
            Check(restoredRow is not null && restoredMetric == originalMetric && restoredAuto == originalAuto,
                "Native network integration restores metric and automatic metric to original values");
        }

        string endpointIp = PickUnusedTestIpv4(state.Routes, "192.0.2.");
        string testV4 = PickUnusedTestIpv4(state.Routes, "198.51.100.");
        string testV6 = "2001:db8::241";
        for (int i = 0x241; i <= 0x24f; i++)
        {
            string candidate = "2001:db8::" + i.ToString("x", CultureInfo.InvariantCulture);
            bool exists = false;
            try { exists = NativeNetwork.TryGetRouteMetric(true, candidate, 128, ifIndex, "::", out _); } catch { }
            if (!exists)
            {
                testV6 = candidate;
                break;
            }
        }
        string wrongHop = string.Equals(nextHop, "203.0.113.253", StringComparison.OrdinalIgnoreCase) ? "203.0.113.254" : "203.0.113.253";
        var tempDns = new List<string> { "203.0.113.53", "203.0.113.54" };
        var safeRouteDeleteV4 = new PlannedRouteDelete { Ipv6 = false, Prefix = testV4, PrefixLength = 32, IfIndex = ifIndex };
        var safeRouteDeleteV6 = new PlannedRouteDelete { Ipv6 = true, Prefix = testV6, PrefixLength = 128, IfIndex = ifIndex };
        try
        {
            NetworkOps.EnsureEndpointRoute(endpointIp, ifIndex, nextHop);
            var afterEndpoint = NetworkOps.CaptureState();
            string expectedEndpointPrefix = endpointIp + "/32|" + nextHop + "|" + ifIndex.ToString(CultureInfo.InvariantCulture) + "|";
            bool endpointInCapture = afterEndpoint.Routes.Any(r => r.StartsWith(expectedEndpointPrefix, StringComparison.OrdinalIgnoreCase));
            bool endpointMetricOk = NativeNetwork.TryGetRouteMetric(false, endpointIp, 32, ifIndex, nextHop, out uint endpointMetric);
            Check(endpointInCapture && endpointMetricOk && endpointMetric == 1,
                "Native endpoint route create is visible in real OS route table with metric 1");
            NetworkOps.EnsureEndpointRoute(endpointIp, ifIndex, nextHop);
            afterEndpoint = NetworkOps.CaptureState();
            Check(afterEndpoint.Routes.Count(r => r.StartsWith(expectedEndpointPrefix, StringComparison.OrdinalIgnoreCase)) == 1 &&
                  NativeNetwork.TryGetRouteMetric(false, endpointIp, 32, ifIndex, nextHop, out _),
                "Native endpoint route re-apply keeps a single exact route");
            NetworkOps.CleanupTunnelNetwork(endpointIp, ifIndex, wrongHop, 0);
            Check(NativeNetwork.TryGetRouteMetric(false, endpointIp, 32, ifIndex, nextHop, out _),
                "Native cleanup with a different next hop preserves the endpoint route");
            NetworkOps.CleanupTunnelNetwork(endpointIp, ifIndex, nextHop, 0);
            Check(!NativeNetwork.TryGetRouteMetric(false, endpointIp, 32, ifIndex, nextHop, out _),
                "Native endpoint route cleanup removes the exact /32 route");

            long flushLogStart = File.Exists(AppPaths.LogFile) ? new FileInfo(AppPaths.LogFile).Length : 0;
            bool flushOk = NativeNetwork.FlushDnsCache();
            string flushLog = ReadNewLog(flushLogStart);
            Check(flushOk && !flushLog.Contains("DnsFlushResolverCache failed"),
                "Native DnsFlushResolverCache succeeds on real Windows");

            var plan = new ApplyTunnelPlan
            {
                Ipv4Routes = new List<PlannedRoutePair>
                {
                    new()
                    {
                        Delete = safeRouteDeleteV4,
                        Create = new PlannedRouteCreate
                        {
                            Ipv6 = false,
                            Prefix = testV4,
                            PrefixLength = 32,
                            IfIndex = ifIndex,
                            NextHop = nextHop,
                            Metric = 1,
                        },
                    },
                },
                DnsIfIndex = ifIndex,
                DnsServers = tempDns,
                MetricIfIndex = ifIndex,
                InterfaceMetric = 1,
                Ipv6Routes = new List<PlannedRoutePair>
                {
                    new()
                    {
                        Delete = safeRouteDeleteV6,
                        Create = new PlannedRouteCreate
                        {
                            Ipv6 = true,
                            Prefix = testV6,
                            PrefixLength = 128,
                            IfIndex = ifIndex,
                            NextHop = "::",
                            Metric = 0,
                        },
                    },
                },
                FlushDns = true,
            };
            NativeNetwork.ApplyTunnel(plan);
            var afterApply = NetworkOps.CaptureState();
            bool v4Ok = NativeNetwork.TryGetRouteMetric(false, testV4, 32, ifIndex, nextHop, out uint v4Metric) && v4Metric == 1;
            bool v6Ok = NativeNetwork.TryGetRouteMetric(true, testV6, 128, ifIndex, "::", out uint v6Metric) && v6Metric == 0;
            Check(v4Ok, "Native ApplyTunnel creates real IPv4 route with metric 1");
            Check(v6Ok, "Native ApplyTunnel creates real IPv6 route with metric 0");
            List<string> dnsNow = new();
            int metricNow = -1;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                afterApply = NetworkOps.CaptureState();
                dnsNow = NetworkOps.DnsForInterface(afterApply, ifIndex);
                metricNow = afterApply.IpInterfaces.FirstOrDefault(i => i.IfIndex == ifIndex)?.Metric ?? -1;
                if (dnsNow.Count == tempDns.Count && dnsNow.SequenceEqual(tempDns, StringComparer.OrdinalIgnoreCase) && metricNow == 1)
                {
                    break;
                }
                Thread.Sleep(100);
            }
            Console.WriteLine("NATIVE dns after apply=[" + string.Join(",", dnsNow) + "]");
            Check(dnsNow.Count == tempDns.Count && dnsNow.SequenceEqual(tempDns, StringComparer.OrdinalIgnoreCase),
                "Native ApplyTunnel sets temporary DNS on real adapter");
            Check(metricNow == 1, "Native ApplyTunnel sets real adapter metric 1");
        }
        catch (Exception ex)
        {
            Console.WriteLine("NATIVE integration operation exception: " + ex.GetType().Name + ": " + ex.Message);
            Check(false, "Native network integration operations complete without exception: " + ex.GetType().Name);
        }
        finally
        {
            try
            {
                NetworkOps.CleanupTunnelNetwork(endpointIp, ifIndex, nextHop, 0);
            }
            catch (Exception ex)
            {
                Console.WriteLine("NATIVE endpoint cleanup exception: " + ex.GetType().Name + ": " + ex.Message);
            }
            try
            {
                NativeNetwork.CleanupTunnel(new CleanupTunnelPlan
                {
                    TunnelRoutes = new List<PlannedRouteDelete> { safeRouteDeleteV4, safeRouteDeleteV6 },
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine("NATIVE route cleanup exception: " + ex.GetType().Name + ": " + ex.Message);
            }
            try
            {
                bool dnsRestored;
                if (originalDns.Count > 0)
                {
                    NativeNetwork.SetDnsServersRequired(ifIndex, originalDns);
                    dnsRestored = true;
                }
                else
                {
                    dnsRestored = ResetDnsServersViaPowerShell(ifIndex);
                }
                Check(dnsRestored, "Native network integration restores original DNS");
            }
            catch (Exception ex)
            {
                Console.WriteLine("NATIVE dns restore exception: " + ex.GetType().Name + ": " + ex.Message);
                Check(false, "Native network integration restores original DNS without exception");
            }
            bool restoredMetric = NativeNetwork.SetIpInterfaceRow(originalRow, out uint restoreError);
            NativeNetwork.TryGetIpInterfaceRow(ifIndex, out var finalRow, out _);
            int finalMetric = finalRow is null ? -1 : BitConverter.ToInt32(finalRow, NativeNetwork.OffsetIpInterfaceMetric);
            bool finalAuto = finalRow is not null && finalRow[NativeNetwork.OffsetIpInterfaceUseAutomaticMetric] != 0;
            Console.WriteLine("NATIVE final restore result=" + restoredMetric + " error=" + restoreError +
                              " metric=" + finalMetric + " automatic=" + finalAuto);
            Check(restoredMetric && finalRow is not null && finalMetric == originalMetric && finalAuto == originalAuto,
                "Native network integration leaves adapter metric restored");
            var finalDns = new List<string>();
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var finalState = NetworkOps.CaptureState();
                finalDns = NetworkOps.DnsForInterface(finalState, ifIndex);
                bool matched = finalDns.Count == originalDns.Count &&
                               finalDns.OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                                   .SequenceEqual(originalDns.OrderBy(d => d, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
                if (matched) break;
                Thread.Sleep(100);
            }
            bool dnsMatches = finalDns.Count == originalDns.Count &&
                              finalDns.OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                                  .SequenceEqual(originalDns.OrderBy(d => d, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            Check(dnsMatches, "Native network integration leaves adapter DNS restored [" + string.Join(",", finalDns) + "]");
            Check(!NativeNetwork.TryGetRouteMetric(false, testV4, 32, ifIndex, nextHop, out _) &&
                  !NativeNetwork.TryGetRouteMetric(true, testV6, 128, ifIndex, "::", out _) &&
                  !NativeNetwork.TryGetRouteMetric(false, endpointIp, 32, ifIndex, nextHop, out _),
                "Native network integration leaves no test route residue");
        }
    }

    private static void TestReadOnlyTimingDiagnostics()
    {
        var captureSw = System.Diagnostics.Stopwatch.StartNew();
        string captureInfo = "";
        try
        {
            var state = NetworkOps.CaptureState();
            captureInfo = "routes=" + state.Routes.Count + " adapters=" + state.Adapters.Count +
                          " dns=" + state.Dns.Count + " ifaces=" + state.IpInterfaces.Count +
                          " v6=" + state.Ipv6DefaultRoutes.Count + " v6b=" + state.Ipv6BlockRoutes.Count +
                          " defaultIf=" + (state.DefaultRoute?.IfIndex ?? 0) +
                          " metrics=" + string.Join(",", state.IpInterfaces.Take(6).Select(i => i.IfIndex + ":" + i.Metric));
        }
        catch (Exception ex)
        {
            captureInfo = ex.GetType().Name;
        }
        captureSw.Stop();
        var serviceSw = System.Diagnostics.Stopwatch.StartNew();
        var nativeService = ServiceManager.NativeQuery(ServiceManager.TunnelName);
        serviceSw.Stop();
        var adapterSw = System.Diagnostics.Stopwatch.StartNew();
        NetworkOps.TryGetAdapter(ServiceManager.TunnelName, out _);
        adapterSw.Stop();
        Console.WriteLine("TIMING captureStateMs=" + captureSw.ElapsedMilliseconds + " (" + captureInfo + ")" +
                          " nativeServiceQueryMs=" + serviceSw.ElapsedMilliseconds + " exists=" + nativeService.Exists +
                          " nativeAdapterQueryMs=" + adapterSw.ElapsedMilliseconds);
    }

    private sealed record ParsedRouteScriptOp(bool Create, bool Ipv6, string Prefix, int PrefixLength, int IfIndex, string? NextHop, int Metric);

    private static List<ParsedRouteScriptOp> ParseRouteScript(string script)
    {
        var result = new List<ParsedRouteScriptOp>();
        var rx = new Regex(@"(?<kind>Remove|New)-NetRoute -DestinationPrefix '(?<prefix>[^']+)' -InterfaceIndex (?<if>\d+)(?: -NextHop '(?<hop>[^']*)')?(?: -RouteMetric (?<metric>\d+))?");
        foreach (Match m in rx.Matches(script))
        {
            string prefix = m.Groups["prefix"].Value;
            int slash = prefix.LastIndexOf('/');
            string address = slash >= 0 ? prefix.Substring(0, slash) : prefix;
            int length = -1;
            if (slash >= 0 && int.TryParse(prefix.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var parsedLength))
            {
                length = parsedLength;
            }
            int metric = 0;
            if (m.Groups["metric"].Success)
            {
                int.TryParse(m.Groups["metric"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out metric);
            }
            int.TryParse(m.Groups["if"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int ifIndex);
            string? hop = m.Groups["hop"].Success ? m.Groups["hop"].Value : null;
            result.Add(new ParsedRouteScriptOp(
                m.Groups["kind"].Value == "New",
                address.IndexOf(':') >= 0,
                address,
                length,
                ifIndex,
                hop,
                metric));
        }
        return result;
    }

    private static void TestNativeNetworkOperations()
    {
        var endpoint = NativeRoutePlan.BuildEndpointRoute("147.90.21.29", 5, "10.1.0.1");
        Check(!endpoint.Delete.Ipv6 && endpoint.Delete.Prefix == "147.90.21.29" && endpoint.Delete.PrefixLength == 32 &&
              endpoint.Delete.IfIndex == 5 && endpoint.Delete.NextHop == "10.1.0.1",
            "Native endpoint route plan deletes the exact /32 tuple first");
        Check(!endpoint.Create.Ipv6 && endpoint.Create.Prefix == "147.90.21.29" && endpoint.Create.PrefixLength == 32 &&
              endpoint.Create.IfIndex == 5 && endpoint.Create.NextHop == "10.1.0.1" && endpoint.Create.Metric == 1,
            "Native endpoint route plan creates the exact /32 tuple with metric 1");

        bool badIpThrew = false;
        bool zeroIfThrew = false;
        try { NativeRoutePlan.BuildEndpointRoute("not-an-ip", 5, "10.1.0.1"); }
        catch (PiaStepException ex) { badIpThrew = ex.Code == "PC-3004"; }
        try { NativeRoutePlan.BuildEndpointRoute("147.90.21.29", 0, "10.1.0.1"); }
        catch (PiaStepException ex) { zeroIfThrew = ex.Code == "PC-3004"; }
        Check(badIpThrew && zeroIfThrew, "Native endpoint route plan keeps PC-3004 validation for invalid IP/index");

        var dns = new List<string> { "10.0.0.243", "10.0.0.242" };
        var applyPlan = NativeRoutePlan.BuildApplyTunnel(12, dns);
        var applyScript = NetworkOps.BuildApplyScript(12, dns);
        var scriptOps = ParseRouteScript(applyScript);
        var planOps = new List<ParsedRouteScriptOp>();
        foreach (var pair in applyPlan.Ipv4Routes.Concat(applyPlan.Ipv6Routes))
        {
            planOps.Add(new ParsedRouteScriptOp(false, pair.Delete.Ipv6, pair.Delete.Prefix, pair.Delete.PrefixLength,
                pair.Delete.IfIndex, null, 0));
            planOps.Add(new ParsedRouteScriptOp(true, pair.Create.Ipv6, pair.Create.Prefix, pair.Create.PrefixLength,
                pair.Create.IfIndex, pair.Create.NextHop, (int)pair.Create.Metric));
        }
        bool applyRoutesMatch = scriptOps.Count == 8 && scriptOps.Count == planOps.Count;
        if (applyRoutesMatch)
        {
            for (int i = 0; i < planOps.Count; i++)
            {
                var s = scriptOps[i];
                var p = planOps[i];
                if (s.Create != p.Create || s.Ipv6 != p.Ipv6 || s.Prefix != p.Prefix || s.PrefixLength != p.PrefixLength ||
                    s.IfIndex != p.IfIndex || s.Metric != p.Metric)
                {
                    applyRoutesMatch = false;
                    break;
                }
                if (s.Create)
                {
                    string expectedHop = p.Ipv6 ? "::" : "0.0.0.0";
                    if (s.NextHop is not null || p.NextHop != expectedHop)
                    {
                        applyRoutesMatch = false;
                        break;
                    }
                }
                else if (s.NextHop is not null)
                {
                    applyRoutesMatch = false;
                    break;
                }
            }
        }
        Check(applyRoutesMatch,
            "Native apply-network plan matches legacy PowerShell routes in order (split /1 metric 0, IPv6 blackholes)");

        var dnsMatch = Regex.Match(applyScript, @"Set-DnsClientServerAddress -InterfaceIndex (\d+) -ServerAddresses @\(([^)]*)\)");
        var scriptDns = new List<string>();
        if (dnsMatch.Success)
        {
            foreach (Match q in Regex.Matches(dnsMatch.Groups[2].Value, "'([^']*)'")) scriptDns.Add(q.Groups[1].Value);
        }
        Check(dnsMatch.Success && int.TryParse(dnsMatch.Groups[1].Value, out int scriptDnsIf) && scriptDnsIf == applyPlan.DnsIfIndex &&
              scriptDns.SequenceEqual(applyPlan.DnsServers),
            "Native apply-network plan sets the same DNS servers on the tunnel interface");

        var metricMatch = Regex.Match(applyScript, @"Set-NetIPInterface -InterfaceIndex (\d+) -AddressFamily IPv4 -InterfaceMetric (\d+)");
        Check(metricMatch.Success && int.TryParse(metricMatch.Groups[1].Value, out int scriptMetricIf) && scriptMetricIf == applyPlan.MetricIfIndex &&
              int.TryParse(metricMatch.Groups[2].Value, out int scriptMetric) && (uint)scriptMetric == applyPlan.InterfaceMetric &&
              applyPlan.InterfaceMetric == 1,
            "Native apply-network plan sets IPv4 interface metric 1 like the legacy script");
        Check(applyScript.Contains("ipconfig.exe /flushdns") && applyPlan.FlushDns,
            "Native apply-network plan flushes the DNS resolver cache like the legacy script");
        Check(applyScript.Contains("$v6ok = $false; try") && applyScript.Contains("catch { $v6ok = $false }") &&
              applyPlan.Ipv6Routes.Count == 2,
            "Native apply-network plan keeps IPv6 blackhole routes best-effort like the legacy script");

        var cleanupCases = new (string Ip, int If, string Hop, int Tunnel)[]
        {
            ("147.90.21.29", 5, "10.1.0.1", 12),
            ("147.90.21.29", 5, "", 12),
            ("147.90.21.29", 5, "10.1.0.1", 0),
            ("", 0, "", 0),
            ("not-an-ip", 5, "10.1.0.1", 0),
            ("147.90.21.29", 0, "10.1.0.1", 0),
        };
        bool cleanupMatch = true;
        foreach (var c in cleanupCases)
        {
            var cleanupScript = NetworkOps.BuildCleanupScript(c.Ip, c.If, c.Hop, c.Tunnel);
            var cleanupPlan = NativeRoutePlan.BuildCleanupTunnel(c.Ip, c.If, c.Hop, c.Tunnel);
            var parsed = ParseRouteScript(cleanupScript);
            var expected = new List<ParsedRouteScriptOp>();
            if (cleanupPlan.EndpointRoute is not null)
            {
                var ep = cleanupPlan.EndpointRoute;
                expected.Add(new ParsedRouteScriptOp(false, ep.Ipv6, ep.Prefix, 32, ep.IfIndex, ep.NextHop, 0));
            }
            foreach (var t in cleanupPlan.TunnelRoutes)
            {
                expected.Add(new ParsedRouteScriptOp(false, t.Ipv6, t.Prefix, t.PrefixLength, t.IfIndex, t.NextHop, 0));
            }
            if (parsed.Count != expected.Count || parsed.Any(o => o.Create) || expected.Any(o => o.Create))
            {
                cleanupMatch = false;
                break;
            }
            for (int i = 0; i < parsed.Count; i++)
            {
                var s = parsed[i];
                var e = expected[i];
                if (s.Ipv6 != e.Ipv6 || s.Prefix != e.Prefix || s.PrefixLength != e.PrefixLength ||
                    s.IfIndex != e.IfIndex || s.NextHop != e.NextHop)
                {
                    cleanupMatch = false;
                    break;
                }
            }
            if (!cleanupMatch) break;
        }
        Check(cleanupMatch, "Native cleanup plan matches legacy PowerShell cleanup operations for every endpoint/tunnel case");
        var defaultHopPlan = NativeRoutePlan.BuildCleanupTunnel("147.90.21.29", 5, "", 0);
        Check(defaultHopPlan.EndpointRoute is not null && defaultHopPlan.EndpointRoute.NextHop == "0.0.0.0" &&
              defaultHopPlan.TunnelRoutes.Count == 0,
            "Native cleanup uses the 0.0.0.0 next hop only for valid endpoint metadata");
    }

    private static void TestNativeNetworkFailureReporting()
    {
        long logStart = File.Exists(AppPaths.LogFile) ? new FileInfo(AppPaths.LogFile).Length : 0;
        bool metricOk = NativeNetwork.TrySetInterfaceMetric(0, 1, out uint metricError);
        string metricLog = ReadNewLog(logStart);
        Check(!metricOk && metricError != 0, "Native metric failure returns Win32 error code");
        Check(metricLog.Contains("SetIpInterfaceEntry failed ifIndex=0") &&
              metricLog.Contains("error=" + metricError.ToString(CultureInfo.InvariantCulture)),
            "Native metric failure logs Win32 error code");

        bool dnsThrew = false;
        try
        {
            NativeNetwork.SetDnsServersRequired(999999, new[] { "1.1.1.1" });
        }
        catch (PiaStepException ex)
        {
            dnsThrew = ex.Code == "PC-7000" &&
                       ex.Message.Contains("ConvertInterfaceIndexToLuid", StringComparison.Ordinal) &&
                       ex.Message.Contains("error=", StringComparison.Ordinal);
        }
        Check(dnsThrew, "Native DNS failure reports PC-7000 with error code");

        bool routeThrew = false;
        try
        {
            NativeNetwork.CreateRouteRequired(new PlannedRouteCreate
            {
                Ipv6 = false,
                Prefix = "192.0.2.1",
                PrefixLength = 32,
                IfIndex = 999999,
                NextHop = "0.0.0.0",
                Metric = 1,
            });
        }
        catch (PiaStepException ex)
        {
            routeThrew = ex.Code == "PC-7000" &&
                         ex.Message.Contains("ConvertInterfaceIndexToLuid", StringComparison.Ordinal) &&
                         ex.Message.Contains("error=", StringComparison.Ordinal);
        }
        Check(routeThrew, "Native route failure reports PC-7000 with error code");

        long deleteLogStart = File.Exists(AppPaths.LogFile) ? new FileInfo(AppPaths.LogFile).Length : 0;
        NativeNetwork.DeleteMatchingRoutesBestEffort(new PlannedRouteDelete { Ipv6 = false, Prefix = "bad-prefix", PrefixLength = 32, IfIndex = 5 });
        string deleteLog = ReadNewLog(deleteLogStart);
        Check(deleteLog.Contains("DeleteMatchingRoutes skipped") && deleteLog.Contains("bad-prefix"),
            "Native route delete with invalid metadata logs a warning");
    }

    private static void TestAuditHardening()
    {
        var inject = new AwgKeyResponse
        {
            PeerIp = "10.107.4.142\r\nPostUp = evil",
            ServerKey = "a2V5",
            ServerIp = "147.90.21.29\n",
            ServerPort = 1338,
            DnsServers = new List<string> { "10.0.0.243\nPostUp = dns" },
            Obfuscation = new Dictionary<string, string> { ["jc"] = "5\r\nTable = on", ["i1"] = "x\nPostUp = y" },
        };
        var built = ConfigBuilder.Build(inject, "cHJpdmF0ZWtleQ==");
        var confLines = built.Text.Split("\r\n");
        Check(!confLines.Any(l => l.StartsWith("PostUp =", StringComparison.Ordinal)), "Config strips newline injection from server values");
        Check(!confLines.Any(l => l.StartsWith("Table = on", StringComparison.Ordinal)), "Config strips newline injection from obfuscation values");
        Check(confLines.Contains("Address = 10.107.4.142PostUp = evil/32"), "Config keeps injected text on the same line");

        var state = new PiaState
        {
            TunnelIfIndex = 12,
            EndpointIp = "147.90.21.29",
            EndpointIfIndex = 5,
            EndpointNextHop = "10.1.0.1",
        };
        var clean = new SystemState
        {
            Routes = new List<string> { "0.0.0.0/0|10.1.0.1|5|0", "192.168.1.0/24|0.0.0.0|5|256" },
            Dns = new List<string> { "5|10.1.0.2" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(!NetworkOps.HasTunnelRouteResidue(clean, state), "NetworkOps no route residue when tunnel routes and endpoint route are gone");
        Check(!NetworkOps.HasTunnelDnsResidue(clean, state), "NetworkOps no DNS residue when tunnel adapter is gone");
        var tunnelRouteLeft = new SystemState
        {
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0" },
            Dns = new List<string> { "5|10.1.0.2" },
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, IfIndex = 12, Status = "Up" } },
        };
        Check(NetworkOps.HasTunnelRouteResidue(tunnelRouteLeft, state), "NetworkOps detects leftover tunnel route on the tunnel adapter");
        var endpointLeft = new SystemState
        {
            Routes = new List<string> { "147.90.21.29/32|10.1.0.1|5|1" },
            Dns = new List<string> { "12|10.0.0.243,10.0.0.242" },
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, IfIndex = 12, Status = "Up" } },
        };
        Check(NetworkOps.HasTunnelRouteResidue(endpointLeft, state), "NetworkOps detects leftover endpoint route");
        Check(NetworkOps.HasTunnelDnsResidue(endpointLeft, state), "NetworkOps detects leftover tunnel DNS on the tunnel adapter");
        var oldIfIndexReused = new SystemState
        {
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|12|0" },
            Dns = new List<string> { "12|10.0.0.243,10.0.0.242" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 12, Status = "Up" } },
        };
        Check(!NetworkOps.HasTunnelRouteResidue(oldIfIndexReused, state), "Stale tunnel ifIndex reused by another adapter is not route residue");
        Check(!NetworkOps.HasTunnelDnsResidue(oldIfIndexReused, state), "Stale tunnel ifIndex reused by another adapter is not DNS residue");
        Check(NetworkOps.CurrentTunnelIfIndex(oldIfIndexReused) == 0, "CurrentTunnelIfIndex is 0 when no tunnel adapter exists");
        var tunnelRecreated = new SystemState
        {
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|15|0" },
            Dns = new List<string> { "15|10.0.0.243,10.0.0.242" },
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, IfIndex = 15, Status = "Up" } },
        };
        Check(NetworkOps.CurrentTunnelIfIndex(tunnelRecreated) == 15, "CurrentTunnelIfIndex returns the current tunnel adapter index");
        Check(NetworkOps.HasTunnelRouteResidue(tunnelRecreated, state), "Route residue is checked on the current tunnel adapter index");
        Check(NetworkOps.HasTunnelDnsResidue(tunnelRecreated, state), "DNS residue is checked on the current tunnel adapter index");
        var scriptNoTunnel = NetworkOps.BuildCleanupScript("147.90.21.29", 5, "10.1.0.1", 0);
        Check(scriptNoTunnel.Contains("147.90.21.29/32") && !scriptNoTunnel.Contains("0.0.0.0/1") && !scriptNoTunnel.Contains("128.0.0.0/1"),
            "Cleanup does not touch tunnel routes when there is no tunnel adapter");
        var scriptWithTunnel = NetworkOps.BuildCleanupScript("147.90.21.29", 5, "10.1.0.1", 12);
        Check(scriptWithTunnel.Contains("'0.0.0.0/1' -InterfaceIndex 12") && scriptWithTunnel.Contains("'128.0.0.0/1' -InterfaceIndex 12"),
            "Cleanup removes tunnel routes only from the current tunnel adapter");

        var changedPublicIp = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: true, routesOk: true, dnsOk: true, ipOk: false, captureOk: true, hadAnything: true, hadState: true);
        Check(changedPublicIp.Fully && changedPublicIp.IpOk == false && changedPublicIp.StateCaptured,
            "Disconnect with a changed public IP is still fully complete");
        Check(ConnectionManager.ShouldDeleteState(changedPublicIp),
            "Leftover state is deleted even when the public IP changed (connect can proceed)");
        var captureFailed = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: true, routesOk: true, dnsOk: true, ipOk: true, captureOk: false, hadAnything: true, hadState: true);
        Check(!captureFailed.Fully && !captureFailed.StateCaptured && !captureFailed.RoutesOk && !captureFailed.DnsOk,
            "Failed CaptureState is never reported as a successful disconnect");
        Check(!ConnectionManager.ShouldDeleteState(captureFailed), "State file is kept when disconnect could not be verified");
        var routesLeft = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: true, routesOk: false, dnsOk: true, ipOk: true, captureOk: true, hadAnything: true, hadState: true);
        Check(!routesLeft.Fully, "Route residue still makes disconnect incomplete");
        var adapterLeft = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: false, routesOk: true, dnsOk: true, ipOk: true, captureOk: true, hadAnything: true, hadState: true);
        Check(!adapterLeft.Fully, "Tunnel adapter residue still makes disconnect incomplete");

        var leaseNotConfirmed = ConnectionManager.EvaluateDisconnect(
            serviceGone: true, adapterGone: true, routesOk: true, dnsOk: true, ipOk: true, captureOk: true, hadAnything: true, hadState: true);
        Check(leaseNotConfirmed.Fully && !leaseNotConfirmed.LeaseCleanupComplete,
            "DisconnectResult starts with lease cleanup unconfirmed until lease deletion succeeds");
        Check(!ConnectionManager.IsCleanupComplete(leaseNotConfirmed),
            "Cleanup is incomplete while lease deletion is unconfirmed");
        Check(ConnectionManager.ShouldDeleteStateAfterLeaseCleanup(leaseNotConfirmed, true),
            "State deletion is allowed after verified cleanup and successful lease deletion");
        Check(!ConnectionManager.ShouldDeleteStateAfterLeaseCleanup(leaseNotConfirmed, false),
            "State is kept when lease deletion fails after verified network cleanup");
        leaseNotConfirmed.LeaseCleanupComplete = true;
        Check(ConnectionManager.IsCleanupComplete(leaseNotConfirmed),
            "Cleanup is complete only after verified network and lease cleanup");
        var networkIncompleteLeaseDone = new DisconnectResult { Fully = false, LeaseCleanupComplete = true };
        Check(!ConnectionManager.IsCleanupComplete(networkIncompleteLeaseDone),
            "Lease cleanup alone does not make incomplete network cleanup complete");
        Check(!ConnectionManager.ShouldDeleteStateAfterLeaseCleanup(networkIncompleteLeaseDone, true),
            "State is kept when network cleanup is incomplete even if lease deletion succeeds");
        var networkDoneLeaseIncomplete = new DisconnectResult { Fully = true, LeaseCleanupComplete = false };
        Check(!ConnectionManager.IsCleanupComplete(networkDoneLeaseIncomplete),
            "Verified network cleanup without lease deletion is incomplete");
        Check(ConnectionManager.ShouldDeleteState(networkDoneLeaseIncomplete),
            "Existing ShouldDeleteState contract remains network-baseline only");

        Check(ConnectionManager.ChecksStatusLine(true, true) == "  Checks: HTTP ok, DNS ok", "Checks line reports real ok/ok");
        Check(ConnectionManager.ChecksStatusLine(false, true).Contains("HTTP failed") && ConnectionManager.ChecksStatusLine(false, true).Contains("DNS ok"),
            "Checks line reports HTTP failure with DNS ok");
        Check(ConnectionManager.ChecksStatusLine(true, false).Contains("HTTP ok") && ConnectionManager.ChecksStatusLine(true, false).Contains("DNS failed"),
            "Checks line reports DNS failure with HTTP ok");
        Check(ConnectionManager.ChecksStatusLine(false, false).Contains("HTTP failed, DNS failed"), "Checks line reports both failures");

        var ipv6Risk = new SystemState
        {
            Ipv6DefaultRoutes = new List<string> { "::/0|5|Ethernet" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(NetworkOps.HasIpv6LeakRisk(ipv6Risk, 12), "IPv6 leak risk detects default route outside tunnel");
        var ipv6TunnelOnly = new SystemState
        {
            Ipv6DefaultRoutes = new List<string> { "::/0|12|PIAConfigTunnel" },
            Adapters = new List<AdapterInfo> { new() { Name = "PIAConfigTunnel", IfIndex = 12, Status = "Up" } },
        };
        Check(!NetworkOps.HasIpv6LeakRisk(ipv6TunnelOnly, 12), "IPv6 leak risk ignores route on tunnel interface");
        var ipv6DownAdapter = new SystemState
        {
            Ipv6DefaultRoutes = new List<string> { "::/0|5|Ethernet" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Disconnected" } },
        };
        Check(!NetworkOps.HasIpv6LeakRisk(ipv6DownAdapter, 12), "IPv6 leak risk ignores route on down adapter");
        Check(!NetworkOps.HasIpv6LeakRisk(new SystemState(), 12), "IPv6 leak risk false when no IPv6 default route");
        var killLine = ConnectionManager.KillSwitchLine();
        Check(killLine.Contains("no firewall rules") && killLine.Contains("may go direct without protection") && !killLine.Contains("0.0.0.0/1"),
            "Kill-switch line is accurate and does not describe routes as kill-switch");

        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigHealthCleanup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var stale = Path.Combine(dir, "health-old.conf");
            var staleSpeed = Path.Combine(dir, "speed-old.conf");
            var keep = Path.Combine(dir, "other.txt");
            File.WriteAllText(stale, "PrivateKey = dummy");
            File.WriteAllText(staleSpeed, "PrivateKey = dummy");
            File.WriteAllText(keep, "keep");
            HealthTester.CleanupStaleTempFiles(dir);
            Check(!File.Exists(stale), "HealthTester removes stale health-*.conf files");
            Check(!File.Exists(staleSpeed), "HealthTester removes stale speed-*.conf files");
            Check(File.Exists(keep), "HealthTester leaves unrelated files intact");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestTrayIconFactory()
    {
        foreach (var state in Enum.GetValues<TrayVisualState>())
        {
            try
            {
                using var icon = TrayIconFactory.Create(state);
                Check(icon.Width > 0 && icon.Height > 0, "TrayIconFactory creates icon for " + state);
                if (state == TrayVisualState.Connecting)
                {
                    using var blinkIcon = TrayIconFactory.Create(state, alternate: true);
                    Check(blinkIcon.Width > 0 && blinkIcon.Height > 0, "TrayIconFactory creates blinking icon for Connecting");
                }
            }
            catch (Exception ex)
            {
                Check(false, "TrayIconFactory threw " + ex.GetType().Name + " for " + state);
            }
        }
        var connectedColor = TrayIconFactory.StateColor(TrayVisualState.Connected);
        Check(connectedColor.G > connectedColor.R && connectedColor.G > connectedColor.B, "TrayIconFactory connected color is green");
        var readyColor = TrayIconFactory.StateColor(TrayVisualState.Ready);
        Check(Math.Abs(readyColor.R - readyColor.G) < 40 &&
              Math.Abs(readyColor.G - readyColor.B) < 40 &&
              Math.Abs(readyColor.R - readyColor.B) < 40,
            "TrayIconFactory ready color is gray");
        var disconnectedColor = TrayIconFactory.StateColor(TrayVisualState.Disconnected);
        Check(Math.Abs(disconnectedColor.R - disconnectedColor.G) < 40 &&
              Math.Abs(disconnectedColor.G - disconnectedColor.B) < 40 &&
              Math.Abs(disconnectedColor.R - disconnectedColor.B) < 40,
            "TrayIconFactory user-disconnected color is gray");
        Check(readyColor.ToArgb() == disconnectedColor.ToArgb(), "TrayIconFactory ready and disconnected share gray");
        var errorColor = TrayIconFactory.StateColor(TrayVisualState.Error);
        Check(errorColor.R > errorColor.G && errorColor.R > errorColor.B, "TrayIconFactory error color is red");
        Check(TrayIconFactory.StateColor(TrayVisualState.Connecting, false).ToArgb() != TrayIconFactory.StateColor(TrayVisualState.Connecting, true).ToArgb(),
            "TrayIconFactory connecting blink colors differ");
        using (var lockBitmap = TrayIconFactory.RenderBitmap(TrayVisualState.Connected))
        {
            var corner = lockBitmap.GetPixel(0, 0);
            var body = lockBitmap.GetPixel(8, 20);
            Check(corner.A == 0, "TrayIconFactory lock icon has no background square");
            Check(body.A == 255 && body.G > body.R && body.G > body.B, "TrayIconFactory lock body uses state color");
        }
        var appIconSource = TrayIconFactory.CreateImageSource(TrayVisualState.Ready);
        Check(appIconSource is not null && appIconSource.Width > 0 && appIconSource.Height > 0,
            "TrayIconFactory creates a WPF app icon source in the state color");
        Check(TrayLogic.VisualState(new QuickStatus(), false, error: true) == TrayVisualState.Error,
            "TrayLogic surfaces the error visual state");
    }

    private static void TestIpv6LeakProtection()
    {
        var blocked = new SystemState
        {
            Ipv6DefaultRoutes = new List<string> { "::/0|5|Ethernet" },
            Ipv6BlockRoutes = new List<string> { "::/1|12", "8000::/1|12" },
            Adapters = new List<AdapterInfo>
            {
                new() { Name = "Ethernet", IfIndex = 5, Status = "Up" },
                new() { Name = ServiceManager.TunnelName, IfIndex = 12, Status = "Up" },
            },
        };
        Check(NetworkOps.IsIpv6BlockActive(blocked, 12), "IPv6 block is active when both /1 routes exist on the tunnel");
        Check(!NetworkOps.IsIpv6BlockActive(blocked, 7), "IPv6 block requires routes on the tunnel interface index");
        Check(!NetworkOps.HasIpv6LeakRisk(blocked, 12), "IPv6 leak risk is suppressed while leak-protection routes are active");
        Check(NetworkOps.HasIpv6BlockResidue(blocked), "IPv6 block residue is detected on the current tunnel adapter");
        var partial = new SystemState
        {
            Ipv6BlockRoutes = new List<string> { "::/1|12" },
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, IfIndex = 12, Status = "Up" } },
        };
        Check(!NetworkOps.IsIpv6BlockActive(partial, 12), "IPv6 block is incomplete when one /1 route is missing");
        Check(NetworkOps.HasIpv6BlockResidue(partial), "IPv6 block residue detects a leftover single /1 route");
        var otherInterface = new SystemState
        {
            Ipv6BlockRoutes = new List<string> { "::/1|5", "8000::/1|5" },
            Adapters = new List<AdapterInfo>
            {
                new() { Name = "Ethernet", IfIndex = 5, Status = "Up" },
                new() { Name = ServiceManager.TunnelName, IfIndex = 12, Status = "Up" },
            },
        };
        Check(!NetworkOps.HasIpv6BlockResidue(otherInterface), "IPv6 block residue ignores routes on other adapters");
        Check(!NetworkOps.IsIpv6BlockActive(otherInterface, 12), "IPv6 block ignores routes on other adapters");
        var residue = new SystemState
        {
            Adapters = new List<AdapterInfo> { new() { Name = ServiceManager.TunnelName, IfIndex = 12, Status = "Up" } },
            Ipv6BlockRoutes = new List<string> { "::/1|12" },
        };
        Check(NetworkOps.HasTunnelRouteResidue(residue, new PiaState()), "Route residue includes leftover IPv6 block routes");
        var applyScript = NetworkOps.BuildApplyScript(12, new List<string> { "10.0.0.243" });
        Check(applyScript.Contains("New-NetRoute -DestinationPrefix '::/1' -InterfaceIndex 12") &&
              applyScript.Contains("New-NetRoute -DestinationPrefix '8000::/1' -InterfaceIndex 12"),
            "Tunnel network apply installs IPv6 blackhole routes");
        Check(applyScript.Contains("ipv6Blocked = $v6ok"), "Tunnel network apply reports IPv6 block result");
        var cleanupScript = NetworkOps.BuildCleanupScript("147.90.21.29", 5, "10.1.0.1", 12);
        Check(cleanupScript.Contains("'::/1' -InterfaceIndex 12") && cleanupScript.Contains("'8000::/1' -InterfaceIndex 12"),
            "Cleanup removes IPv6 blackhole routes only from the current tunnel adapter");
        var cleanupNoTunnel = NetworkOps.BuildCleanupScript("147.90.21.29", 5, "10.1.0.1", 0);
        Check(!cleanupNoTunnel.Contains("::/1"), "Cleanup does not touch IPv6 routes without a tunnel adapter");
        Check(ConnectionManager.Ipv6ProtectionLine(blocked, 12).Contains("leak protection active"),
            "IPv6 status line reports active leak protection");
        var leakRisk = new SystemState
        {
            Ipv6DefaultRoutes = new List<string> { "::/0|5|Ethernet" },
            Adapters = new List<AdapterInfo> { new() { Name = "Ethernet", IfIndex = 5, Status = "Up" } },
        };
        Check(ConnectionManager.Ipv6ProtectionLine(leakRisk, 12).Contains("possible leak"),
            "IPv6 status line reports an unblocked leak route");
        Check(ConnectionManager.Ipv6ProtectionLine(new SystemState(), 12).Contains("no leak route detected"),
            "IPv6 status line reports no leak route when none exists");
    }

    private static void TestCorruptedStateRecovery()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigRecoveryTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var statePath = Path.Combine(dir, "state.json");

            static JsonArray StrArray(params string[] values)
            {
                var arr = new JsonArray();
                foreach (var v in values) arr.Add(JsonValue.Create(v));
                return arr;
            }

            static JsonObject ValidState(string status = "connected")
            {
                bool connected = string.Equals(status, "connected", StringComparison.OrdinalIgnoreCase);
                var o = new JsonObject
                {
                    ["status"] = JsonValue.Create(status),
                    ["region"] = JsonValue.Create("us_california"),
                    ["serverIp"] = JsonValue.Create("147.90.21.29"),
                    ["serverCn"] = JsonValue.Create("Server-11338-4a"),
                    ["serverPort"] = JsonValue.Create(1338),
                    ["peerIp"] = JsonValue.Create("10.107.4.142"),
                    ["dnsServers"] = StrArray("10.0.0.243", "10.0.0.242"),
                    ["tunnelIfIndex"] = JsonValue.Create(connected ? 12 : 0),
                    ["endpointIp"] = JsonValue.Create("147.90.21.29"),
                    ["endpointIfIndex"] = JsonValue.Create(5),
                    ["endpointNextHop"] = JsonValue.Create("10.1.0.1"),
                    ["exitPublicIp"] = JsonValue.Create(connected ? "147.90.21.111" : ""),
                    ["baselinePublicIp"] = JsonValue.Create("172.16.0.10"),
                    ["baselineRoutes"] = StrArray("0.0.0.0/0|10.1.0.1|5|0", "10.0.0.0/8|0.0.0.0|5|256"),
                    ["baselineDns"] = StrArray("5|10.1.0.2,10.1.0.3", "6|"),
                    ["startedAtUtc"] = JsonValue.Create("2026-12-25T10:00:00Z"),
                    ["updatedAtUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                };
                return o;
            }

            StateReadResult InspectObject(JsonObject obj)
            {
                File.WriteAllText(statePath, obj.ToJsonString());
                return StateStore.Inspect(statePath);
            }

            StateReadResult InspectRaw(string text)
            {
                File.WriteAllText(statePath, text);
                return StateStore.Inspect(statePath);
            }

            var missing = StateStore.Inspect(statePath);
            Check(missing.Status == StateFileStatus.Missing && missing.State is null, "StateStore Inspect reports missing state");
            var corrupt = InspectRaw("{ not valid json");
            Check(corrupt.Status == StateFileStatus.CorruptJson && corrupt.State is null && corrupt.Reason.Length > 0,
                "StateStore Inspect reports corrupt JSON");
            Check(StateStore.Load(statePath) is null, "StateStore Load returns null for corrupt JSON");
            var nonObject = InspectRaw("[1,2,3]");
            Check(nonObject.Status == StateFileStatus.InvalidState && nonObject.Reason.Contains("object"),
                "StateStore Inspect reports non-object JSON as structurally invalid state");

            // ---- 1-3: empty object, missing status, unknown status
            var emptyObj = InspectRaw("{}");
            Check(emptyObj.Status == StateFileStatus.InvalidState && emptyObj.State is null && emptyObj.Reason.Contains("status"),
                "Empty JSON object is structurally invalid state (missing status)");
            var noStatus = ValidState();
            noStatus.Remove("status");
            var noStatusResult = InspectObject(noStatus);
            Check(noStatusResult.Status == StateFileStatus.InvalidState && noStatusResult.Reason.Contains("status"),
                "State object with missing status is structurally invalid");
            var unknownStatus = ValidState();
            unknownStatus["status"] = JsonValue.Create("disconnected");
            var unknownResult = InspectObject(unknownStatus);
            Check(unknownResult.Status == StateFileStatus.InvalidState && unknownResult.Reason.Contains("unknown status"),
                "State object with unknown status is structurally invalid");

            // ---- 4: connected state with missing endpoint metadata
            foreach (var field in new[] { "endpointIp", "endpointIfIndex", "endpointNextHop" })
            {
                var missingEndpoint = ValidState("connected");
                missingEndpoint.Remove(field);
                var r = InspectObject(missingEndpoint);
                Check(r.Status == StateFileStatus.InvalidState && r.Reason.Contains(field),
                    "Connected state without " + field + " is structurally invalid");
            }

            // ---- 5: invalid IP addresses
            foreach (var pair in new[]
                     {
                         ("serverIp", "999.1.1.1"),
                         ("endpointIp", "not-an-ip"),
                         ("endpointNextHop", "10.1.0.999"),
                         ("peerIp", "::1"),
                         ("baselinePublicIp", "300.1.1.1"),
                         ("exitPublicIp", "bad-ip"),
                     })
            {
                var badIp = ValidState();
                badIp[pair.Item1] = JsonValue.Create(pair.Item2);
                var r = InspectObject(badIp);
                Check(r.Status == StateFileStatus.InvalidState && r.Reason.Contains(pair.Item1),
                    "Invalid IPv4 in " + pair.Item1 + " is structurally invalid");
            }
            var badDnsList = ValidState();
            badDnsList["dnsServers"] = StrArray("10.0.0.243", "not-an-ip");
            var badDnsListResult = InspectObject(badDnsList);
            Check(badDnsListResult.Status == StateFileStatus.InvalidState && badDnsListResult.Reason.Contains("dnsServers"),
                "Invalid IP in dnsServers is structurally invalid");

            // ---- 6: invalid interface indexes
            foreach (var pair in new[]
                     {
                         ("endpointIfIndex", 0),
                         ("endpointIfIndex", -2),
                         ("tunnelIfIndex", -1),
                     })
            {
                var badIndex = ValidState();
                badIndex[pair.Item1] = JsonValue.Create(pair.Item2);
                var r = InspectObject(badIndex);
                Check(r.Status == StateFileStatus.InvalidState && r.Reason.Contains(pair.Item1),
                    "Invalid " + pair.Item1 + "=" + pair.Item2 + " is structurally invalid");
            }
            var connectedZeroTunnel = ValidState("connected");
            connectedZeroTunnel["tunnelIfIndex"] = JsonValue.Create(0);
            var connectedZeroResult = InspectObject(connectedZeroTunnel);
            Check(connectedZeroResult.Status == StateFileStatus.InvalidState && connectedZeroResult.Reason.Contains("tunnelIfIndex"),
                "Connected state with tunnelIfIndex 0 is structurally invalid");

            // ---- 7: missing or empty baseline snapshots
            foreach (var field in new[] { "baselineRoutes", "baselineDns" })
            {
                var missingSnapshot = ValidState();
                missingSnapshot.Remove(field);
                var r = InspectObject(missingSnapshot);
                Check(r.Status == StateFileStatus.InvalidState && r.Reason.Contains(field),
                    "Missing " + field + " is structurally invalid");
                var emptySnapshot = ValidState();
                emptySnapshot[field] = new JsonArray();
                var re = InspectObject(emptySnapshot);
                Check(re.Status == StateFileStatus.InvalidState && re.Reason.Contains(field),
                    "Empty " + field + " is structurally invalid");
            }

            // ---- 8: malformed route snapshot entries
            foreach (var entry in new[]
                     {
                         "0.0.0.0/0|10.1.0.1|5",
                         "0.0.0.0/33|10.1.0.1|5|0",
                         "not-an-ip/24|10.1.0.1|5|0",
                         "10.0.0.0/8|10.1.0.999|5|0",
                         "10.0.0.0/8|10.1.0.1|0|0",
                         "10.0.0.0/8|10.1.0.1|5|-1",
                         "",
                     })
            {
                var badRoute = ValidState();
                badRoute["baselineRoutes"] = StrArray(entry);
                var r = InspectObject(badRoute);
                Check(r.Status == StateFileStatus.InvalidState && r.Reason.Contains("baselineRoutes"),
                    "Malformed baselineRoutes entry '" + entry + "' is structurally invalid");
            }
            var nonStringRoute = ValidState();
            var routeArray = new JsonArray();
            routeArray.Add(JsonValue.Create(123));
            nonStringRoute["baselineRoutes"] = routeArray;
            Check(InspectObject(nonStringRoute).Status == StateFileStatus.InvalidState,
                "Non-string baselineRoutes entry is structurally invalid");

            // ---- 9: malformed DNS snapshot entries
            foreach (var entry in new[]
                     {
                         "5",
                         "abc|1.1.1.1",
                         "0|1.1.1.1",
                         "5|10.0.0.999",
                         "5|10.0.0.1,bad",
                         "5|10.0.0.1|10.0.0.2",
                         "",
                     })
            {
                var badDns = ValidState();
                badDns["baselineDns"] = StrArray(entry);
                var r = InspectObject(badDns);
                Check(r.Status == StateFileStatus.InvalidState && r.Reason.Contains("baselineDns"),
                    "Malformed baselineDns entry '" + entry + "' is structurally invalid");
            }
            var nonStringDns = ValidState();
            var dnsArray = new JsonArray();
            dnsArray.Add(JsonValue.Create(5));
            nonStringDns["baselineDns"] = dnsArray;
            Check(InspectObject(nonStringDns).Status == StateFileStatus.InvalidState,
                "Non-string baselineDns entry is structurally invalid");

            // ---- 10-11: valid connecting and connected states
            var validConnecting = InspectObject(ValidState("connecting"));
            Check(validConnecting.Status == StateFileStatus.Valid && validConnecting.State is not null &&
                  validConnecting.State.Status == "connecting" && validConnecting.State.TunnelIfIndex == 0 &&
                  validConnecting.Reason.Length == 0,
                "Valid connecting state is accepted");
            var validConnected = InspectObject(ValidState("connected"));
            Check(validConnected.Status == StateFileStatus.Valid && validConnected.State is not null &&
                  validConnected.State.Status == "connected" && validConnected.State.TunnelIfIndex == 12 &&
                  validConnected.State.Region == "us_california",
                "Valid connected state is accepted");
            Check(StateStore.Load(statePath)?.Region == "us_california", "StateStore Load still works with optional path");

            // ---- 12: existing legitimate historical state compatibility (optional fields absent, unknown fields ignored)
            var compat = ValidState("connected");
            compat.Remove("startedAtUtc");
            compat.Remove("updatedAtUtc");
            compat["baselinePublicIp"] = JsonValue.Create("");
            compat["exitPublicIp"] = JsonValue.Create("");
            compat["futureUnknownField"] = JsonValue.Create("ignored");
            var compatResult = InspectObject(compat);
            Check(compatResult.Status == StateFileStatus.Valid && compatResult.State is not null &&
                  compatResult.State.Status == "connected",
                "Legitimate historical state without optional timestamps/public IPs stays valid and ignores unknown fields");
            var pascal = ValidState();
            var renamed = new JsonObject();
            foreach (var kv in pascal)
            {
                var name = char.ToUpperInvariant(kv.Key[0]) + kv.Key.Substring(1);
                renamed[name] = kv.Value?.DeepClone();
            }
            var pascalResult = InspectObject(renamed);
            Check(pascalResult.Status == StateFileStatus.Valid, "PascalCase property names remain compatible");

            // ---- quarantine behavior
            File.WriteAllText(statePath, "{ not valid json");
            bool quarantined = StateStore.TryQuarantineCorrupt(out var qPath, out var qError, statePath);
            Check(quarantined && qError is null && !string.IsNullOrEmpty(qPath) && !File.Exists(statePath),
                "Quarantine atomically renames the corrupted state file");
            Check(qPath is not null && Path.GetFileName(qPath!).StartsWith(StateStore.QuarantinePrefix) &&
                  Path.GetFileName(qPath!).EndsWith(StateStore.QuarantineSuffix) &&
                  File.ReadAllText(qPath!) == "{ not valid json",
                "Quarantine preserves the corrupted file content");
            Check(StateStore.TryQuarantineCorrupt(out var qPath2, out _, statePath) && qPath2 is null,
                "Quarantine of a missing state file is a safe no-op");

            var lockedDir = Path.Combine(dir, "locked");
            Directory.CreateDirectory(lockedDir);
            var lockedPath = Path.Combine(lockedDir, "state.json");
            File.WriteAllText(lockedPath, "{}");
            using (var lockStream = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool lockedQuarantine = StateStore.TryQuarantineCorrupt(out var lockedOut, out var lockedError, lockedPath, reason: "missing required field 'status'");
                Check(!lockedQuarantine && lockedOut is null && !string.IsNullOrEmpty(lockedError),
                    "Quarantine failure reports an error when the state file is locked by Windows file sharing");
                Check(File.Exists(lockedPath) && File.ReadAllText(lockedPath) == "{}",
                    "Quarantine failure leaves the original invalid state file intact");
            }
            bool retryQuarantine = StateStore.TryQuarantineCorrupt(out var retryPath, out _, lockedPath, reason: "missing required field 'status'");
            Check(retryQuarantine && !string.IsNullOrEmpty(retryPath) && !File.Exists(lockedPath) &&
                  File.ReadAllText(retryPath!) == "{}",
                "Quarantine retry succeeds after the file lock is released");

            foreach (var f in Directory.GetFiles(dir, StateStore.QuarantinePrefix + "*" + StateStore.QuarantineSuffix))
            {
                File.Delete(f);
            }
            for (int i = 0; i < 7; i++)
            {
                File.WriteAllText(statePath, "{bad " + i + "}");
                StateStore.TryQuarantineCorrupt(out _, out _, statePath);
            }
            var keptByCap = Directory.GetFiles(dir, StateStore.QuarantinePrefix + "*" + StateStore.QuarantineSuffix);
            Check(keptByCap.Length == 5, "Quarantine retains at most five historical corrupt-state files");

            var pruneDir = Path.Combine(dir, "prune");
            Directory.CreateDirectory(pruneDir);
            var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 7; i++)
            {
                var p = Path.Combine(pruneDir, "state.corrupt-20260101T00000" + i + ".000Z.json");
                File.WriteAllText(p, "x" + i);
                File.SetLastWriteTimeUtc(p, baseTime.AddMinutes(i));
            }
            StateStore.PruneQuarantine(pruneDir, 5);
            var keptNames = Directory.GetFiles(pruneDir, "state.corrupt-*.json")
                .Select(Path.GetFileName)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            Check(keptNames.Count == 5 &&
                  !keptNames.Contains("state.corrupt-20260101T000000.000Z.json") &&
                  !keptNames.Contains("state.corrupt-20260101T000001.000Z.json") &&
                  keptNames.Contains("state.corrupt-20260101T000006.000Z.json"),
                "Quarantine pruning keeps the five newest files");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        // ---- 13-15: startup recovery decisions for invalid state (in addition to corrupt JSON)
        var invalidNoResources = new RecoveryInspection { StateHealth = StateFileHealth.InvalidState };
        var i1 = RecoveryLogic.DecideStartupRecovery(invalidNoResources);
        Check(i1.QuarantineCorruptState && !i1.PreserveTunnel && !i1.RunDisconnectCleanup && i1.ReportUnresolved,
            "Invalid state with no tunnel resources enters quarantine-only recovery without speculative cleanup");

        var invalidActiveResources = new RecoveryInspection
        {
            StateHealth = StateFileHealth.InvalidState,
            ServiceExists = true,
            ServiceRunning = true,
            CaptureOk = true,
            TunnelAdapterExists = true,
            TunnelAdapterUp = true,
        };
        var i2 = RecoveryLogic.DecideStartupRecovery(invalidActiveResources);
        Check(i2.QuarantineCorruptState && i2.PreserveTunnel && !i2.RunDisconnectCleanup,
            "Invalid state with an active healthy tunnel resources is preserved and quarantined, not torn down");

        var invalidStoppedResources = new RecoveryInspection
        {
            StateHealth = StateFileHealth.InvalidState,
            ServiceExists = true,
            ServiceRunning = false,
            CaptureOk = true,
            TunnelAdapterIfIndex = 0,
        };
        var i3 = RecoveryLogic.DecideStartupRecovery(invalidStoppedResources);
        Check(i3.QuarantineCorruptState && !i3.PreserveTunnel && i3.RunDisconnectCleanup,
            "Invalid state with leftover PIAConfig resources triggers conservative cleanup");
        Check(i3.RunDisconnectCleanup && !i3.PreserveTunnel && !invalidNoResources.HasPiaResources,
            "Invalid state never authorizes speculative baseline cleanup (resource-only conservative path)");

        // Existing corrupt JSON decisions still behave identically
        var corruptNoResources = new RecoveryInspection { StateHealth = StateFileHealth.CorruptJson };
        var p1 = RecoveryLogic.DecideStartupRecovery(corruptNoResources);
        Check(p1.QuarantineCorruptState && !p1.PreserveTunnel && !p1.RunDisconnectCleanup && p1.ReportUnresolved,
            "Startup recovery quarantines corrupt JSON state when no PIAConfig resources exist");

        var corruptActive = new RecoveryInspection
        {
            StateHealth = StateFileHealth.CorruptJson,
            ServiceExists = true,
            ServiceRunning = true,
            CaptureOk = true,
            TunnelAdapterExists = true,
            TunnelAdapterUp = true,
        };
        var p2 = RecoveryLogic.DecideStartupRecovery(corruptActive);
        Check(p2.QuarantineCorruptState && p2.PreserveTunnel && !p2.RunDisconnectCleanup,
            "Startup recovery preserves a healthy active tunnel with corrupt JSON state");

        var corruptStoppedService = new RecoveryInspection
        {
            StateHealth = StateFileHealth.CorruptJson,
            ServiceExists = true,
            ServiceRunning = false,
            CaptureOk = true,
        };
        var p3 = RecoveryLogic.DecideStartupRecovery(corruptStoppedService);
        Check(p3.QuarantineCorruptState && !p3.PreserveTunnel && p3.RunDisconnectCleanup,
            "Startup recovery cleans PIAConfig resources with corrupt JSON state when the tunnel is not up");

        var corruptCaptureFailed = new RecoveryInspection
        {
            StateHealth = StateFileHealth.CorruptJson,
            ServiceRunning = true,
            CaptureOk = false,
        };
        var p4 = RecoveryLogic.DecideStartupRecovery(corruptCaptureFailed);
        Check(p4.QuarantineCorruptState && p4.PreserveTunnel && p4.ReportUnresolved && !p4.RunDisconnectCleanup,
            "Startup recovery conservatively preserves a running service when network capture fails");

        var missingNoResources = new RecoveryInspection { StateHealth = StateFileHealth.Missing };
        var p5 = RecoveryLogic.DecideStartupRecovery(missingNoResources);
        Check(!p5.QuarantineCorruptState && !p5.PreserveTunnel && !p5.RunDisconnectCleanup,
            "Startup recovery does nothing when state is missing and no resources exist");

        var missingActive = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            ServiceRunning = true,
            CaptureOk = true,
            TunnelAdapterExists = true,
            TunnelAdapterUp = true,
        };
        var p6 = RecoveryLogic.DecideStartupRecovery(missingActive);
        Check(p6.PreserveTunnel && !p6.RunDisconnectCleanup,
            "Startup recovery preserves a healthy active tunnel when state is missing");

        var missingService = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            ServiceExists = true,
        };
        var p7 = RecoveryLogic.DecideStartupRecovery(missingService);
        Check(!p7.QuarantineCorruptState && p7.RunDisconnectCleanup,
            "Startup recovery cleans leftover resources when state is missing");

        var validConnectedRunning = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Valid,
            State = new PiaState { Status = "connected" },
            ServiceExists = true,
            ServiceRunning = true,
        };
        var p8 = RecoveryLogic.DecideStartupRecovery(validConnectedRunning);
        Check(!p8.QuarantineCorruptState && p8.PreserveTunnel && !p8.RunDisconnectCleanup,
            "Startup recovery keeps existing valid connected-state adoption behavior");

        var validConnectedStopped = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Valid,
            State = new PiaState { Status = "connected" },
            ServiceExists = false,
            ServiceRunning = false,
        };
        var p9 = RecoveryLogic.DecideStartupRecovery(validConnectedStopped);
        Check(!p9.PreserveTunnel && p9.RunDisconnectCleanup,
            "Startup recovery cleans valid connected state when the tunnel is down");

        var validNonConnected = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Valid,
            State = new PiaState { Status = "connecting" },
        };
        var p10 = RecoveryLogic.DecideStartupRecovery(validNonConnected);
        Check(!p10.PreserveTunnel && p10.RunDisconnectCleanup,
            "Startup recovery cleans valid non-connected leftover state");

        var confOnly = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            SessionConfExists = true,
        };
        var p11 = RecoveryLogic.DecideStartupRecovery(confOnly);
        Check(p11.RunDisconnectCleanup, "Startup recovery cleans a leftover session.conf when state is missing");
    }

    private static void TestMainLogic()
    {
        var regions = new List<RegionInfo>
        {
            new() { Id = "us_california", Name = "US California", Country = "US", AwgServers = new List<ServerEntry> { new("1.1.1.1", "a", 1338) } },
            new() { Id = "greenland", Name = "Greenland", Country = "GL", AwgServers = new List<ServerEntry> { new("2.2.2.2", "b", 1338) } },
            new() { Id = "no_awg", Name = "No AWG", Country = "NL", AwgServers = new List<ServerEntry>() },
        };
        Check(MainLogic.FilterRegions(regions, "", false, Array.Empty<string>()).Count == 2, "MainLogic lists only AWG regions");
        Check(MainLogic.FilterRegions(regions, "calif", false, Array.Empty<string>()).Single().Id == "us_california", "MainLogic search matches name");
        Check(MainLogic.FilterRegions(regions, "GL", false, Array.Empty<string>()).Single().Id == "greenland", "MainLogic search matches country");
        Check(MainLogic.FilterRegions(regions, "GREEN", false, Array.Empty<string>()).Single().Id == "greenland", "MainLogic search matches id/name case-insensitive");
        Check(MainLogic.FilterRegions(regions, "", true, new[] { "greenland" }).Single().Id == "greenland", "MainLogic favorites-only filter");
        Check(MainLogic.FilterRegions(regions, "", true, Array.Empty<string>()).Count == 0, "MainLogic favorites-only empty");
        Check(MainLogic.FilterRegions(regions, "zzz", false, Array.Empty<string>()).Count == 0, "MainLogic search no match");

        var settings = new UiSettings();
        Check(MainLogic.ToggleFavorite(settings, "us_california") && settings.Favorites.Count == 1, "MainLogic ToggleFavorite adds");
        Check(MainLogic.IsFavorite(settings, "US_CALIFORNIA"), "MainLogic IsFavorite is case-insensitive");
        Check(!MainLogic.ToggleFavorite(settings, "US_CALIFORNIA") && settings.Favorites.Count == 0, "MainLogic ToggleFavorite removes");
        Check(!MainLogic.IsFavorite(settings, "us_california"), "MainLogic IsFavorite after remove");

        var serverA = new ServerTarget { Region = regions[0], Server = new ServerEntry("1.1.1.1", "Server-A", 1338) };
        var serverB = new ServerTarget { Region = regions[0], Server = new ServerEntry("1.1.1.2", "Server-B", 1338) };
        var serverAWithNewIp = new ServerTarget { Region = regions[0], Server = new ServerEntry("9.9.9.9", "Server-A", 1338) };
        var serverOtherRegion = new ServerTarget { Region = regions[1], Server = new ServerEntry("2.2.2.2", "Server-C", 1338) };
        var keyA = MainLogic.FavoriteKey(serverA);
        Check(keyA == "us_california|Server-A", "Favorite key uses region and CN");
        Check(MainLogic.FavoriteKey(serverAWithNewIp) == keyA, "Favorite key does not include the IP address");
        Check(MainLogic.TryParseFavoriteKey("us_california|Server-A", out var favoriteRegion, out var favoriteCn) &&
              favoriteRegion == "us_california" && favoriteCn == "Server-A", "Favorite key parses region and CN");
        Check(!MainLogic.TryParseFavoriteKey("us_california", out _, out _), "Legacy favorite has no server key separator");
        var serverFavSettings = new UiSettings();
        Check(MainLogic.ToggleFavorite(serverFavSettings, serverA) && serverFavSettings.Favorites.Count == 1, "Server favorite adds per server");
        Check(MainLogic.IsFavorite(serverFavSettings, serverAWithNewIp), "Server favorite matches same CN with a new IP");
        Check(!MainLogic.IsFavorite(serverFavSettings, serverB), "Server favorite does not mark sibling server in same region");
        Check(!MainLogic.IsFavorite(serverFavSettings, serverOtherRegion), "Server favorite does not mark other region");
        Check(MainLogic.FilterServerTargets(new[] { serverA, serverB, serverOtherRegion }, "", true, serverFavSettings.Favorites).Single().Key == serverA.Key,
            "Server favorites filter keeps only the starred server");
        var favSorted = ServerHealthLogic.SortForDisplay(new[] { serverA, serverB, serverOtherRegion },
            new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase),
            new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(30), ServerSortMode.Favorites,
            new[] { MainLogic.FavoriteKey(serverB) });
        Check(favSorted[0].Key == serverB.Key && favSorted[0].Key != serverA.Key, "Server favorites sort puts only starred server first");

        var legacySettings = new UiSettings { Favorites = new List<string> { "us_california", "greenland" } };
        var migrationTargets = new[] { serverA, serverB, serverOtherRegion };
        Check(!MainLogic.MigrateFavorites(legacySettings, migrationTargets) &&
              legacySettings.Favorites.SequenceEqual(new[] { "us_california", "greenland" }),
            "Favorite migration preserves legacy region favorites without expanding or replacing them");
        var serverFavorites = new UiSettings { Favorites = new List<string> { "us_california|Server-A", "tr|Old-CN" } };
        var serverFavoritesSnapshot = serverFavorites.Favorites.ToList();
        var changedCnTargets = new[]
        {
            new ServerTarget { Region = regions[0], Server = new ServerEntry("1.1.1.1", "Server-A", 1338) },
            serverOtherRegion,
        };
        Check(!MainLogic.MigrateFavorites(serverFavorites, changedCnTargets) &&
              serverFavorites.Favorites.SequenceEqual(serverFavoritesSnapshot),
            "Favorite migration keeps unavailable per-server keys when PIA CN changes");
        var messyFavorites = new UiSettings { Favorites = new List<string> { " tr|Server-B ", "greenland" } };
        Check(MainLogic.MigrateFavorites(messyFavorites, migrationTargets) &&
              messyFavorites.Favorites.SequenceEqual(new[] { "tr|Server-B", "greenland" }),
            "Favorite migration trims keys without removing or reordering favorites");
        Check(MainLogic.IsFavoriteTarget(new[] { "us_california" }, serverA), "Legacy region favorite still matches for compatibility");
        Check(MainLogic.FilterServerTargets(new[] { serverA, serverB }, "", true, new[] { "us_california" }).Count == 2,
            "Legacy region favorite fallback keeps region filter behavior");

        var slotSettings = new UiSettings();
        for (int i = 0; i < 13; i++) MainLogic.ToggleFavorite(slotSettings, "tr|Server-" + i);
        Check(slotSettings.Favorites.Count == 13 && slotSettings.HomeFavoriteSlots is not null &&
              slotSettings.HomeFavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
              slotSettings.HomeFavoriteSlots.SequenceEqual(Enumerable.Range(0, 12).Select(i => "tr|Server-" + i)) &&
              !slotSettings.HomeFavoriteSlots.Contains("tr|Server-12"),
            "Home favorite slots keep the first twelve favorites and the thirteenth plus do not change slots");
        var addSlotSettings = new UiSettings { Favorites = new List<string> { "a|1" } };
        MainLogic.EnsureHomeFavoriteSlots(addSlotSettings);
        Check(MainLogic.SetHomeFavoriteSlot(addSlotSettings, 3, "a|1") &&
              addSlotSettings.HomeFavoriteSlots![3] == "a|1" && addSlotSettings.HomeFavoriteSlots[0] == "" &&
              addSlotSettings.HomeFavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount,
            "Replacing a home favorite slot moves the chosen favorite to that slot");
        Check(!MainLogic.SetHomeFavoriteSlot(addSlotSettings, 1, "missing|9"),
            "Home favorite slot picker only accepts favorites from the full list");
        var replaceListBefore = addSlotSettings.Favorites.ToList();
        Check(MainLogic.SetHomeFavoriteSlot(addSlotSettings, 2, "a|1") &&
              addSlotSettings.HomeFavoriteSlots[2] == "a|1" && addSlotSettings.HomeFavoriteSlots[3] == "" &&
              addSlotSettings.Favorites.SequenceEqual(replaceListBefore),
            "Replacing a slot keeps the full favorites list separate and unchanged");
        var moveSettings = new UiSettings { Favorites = new List<string> { "a|1", "b|2", "c|3" } };
        MainLogic.EnsureHomeFavoriteSlots(moveSettings);
        Check(MainLogic.MoveHomeFavoriteSlot(moveSettings, 0, 2) &&
              moveSettings.HomeFavoriteSlots!.Take(4).SequenceEqual(new[] { "b|2", "c|3", "a|1", "" }) &&
              moveSettings.HomeFavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount,
            "Home favorite slots reorder by drag move without sorting or dropping slots");
        Check(!MainLogic.ToggleFavorite(slotSettings, "tr|Server-12") &&
              !slotSettings.Favorites.Contains("tr|Server-12") &&
              slotSettings.HomeFavoriteSlots!.SequenceEqual(Enumerable.Range(0, 12).Select(i => "tr|Server-" + i)),
            "Removing a favorite beyond the twelve slots leaves the home slots unchanged");

        Check(MainLogic.DefaultColumnWidths.Length == 7 && MainLogic.MinColumnWidths.Length == 7, "Table has seven configured columns");
        double tableWidth = MainLogic.TableWidth(MainLogic.DefaultColumnWidths, MainLogic.SplitterWidth);
        Check(tableWidth <= MainLogic.ListInteriorWidth(MainLogic.DefaultWindowWidth), "Last-test column fits at default window width");
        Check(tableWidth + MainLogic.VerticalScrollbarAllowance <= MainLogic.ListInteriorWidth(MainLogic.MinWindowWidth),
            "Last-test column fits at minimum window width with scrollbar allowance");
        Check(MainLogic.DefaultColumnWidths[6] >= 132 && MainLogic.MinColumnWidths[6] >= 132, "Last-test column width budget is preserved");
        Check(MainLogic.FormatTestTime(null) == "—", "Empty last-test time uses dash");
        Check(MainLogic.FormatTestTime(DateTimeOffset.UtcNow).Contains(":"), "Last-test time includes date and time");

        var rangeTop = MainLogic.VisibleRowRange(0, 460, MainLogic.RowSlotHeight, 1000, 2);
        Check(rangeTop.First == 0 && rangeTop.LastExclusive > 0 && rangeTop.LastExclusive - rangeTop.First <= 16,
            "Virtualized row range starts at top with a small visible window");
        var rangeMid = MainLogic.VisibleRowRange(MainLogic.RowSlotHeight * 500, 460, MainLogic.RowSlotHeight, 1000, 2);
        Check(rangeMid.First <= 498 && rangeMid.LastExclusive >= 510 && rangeMid.LastExclusive - rangeMid.First <= 16,
            "Virtualized row range tracks the scrolled middle region");
        var rangeEnd = MainLogic.VisibleRowRange(999999, 460, MainLogic.RowSlotHeight, 100, 2);
        Check(rangeEnd.LastExclusive == 100 && rangeEnd.First < rangeEnd.LastExclusive && rangeEnd.LastExclusive - rangeEnd.First <= 16,
            "Virtualized row range clamps at the end");
        var rangeEmpty = MainLogic.VisibleRowRange(0, 460, MainLogic.RowSlotHeight, 0, 2);
        Check(rangeEmpty.First == 0 && rangeEmpty.LastExclusive == 0, "Virtualized row range is empty for no rows");
    }

    private static void TestMainWindowService()
    {
        var connected = new QuickStatus
        {
            Connected = true,
            Region = "us_california",
            ServerIp = "147.90.21.29",
            ServerCn = "Server-1",
            ServiceExists = true,
            StateExists = true,
        };
        var ready = new QuickStatus();
        var leftover = new QuickStatus { StateExists = true, ServiceRunning = true };

        var displayConnected = MainWindowService.BuildStatusDisplay(connected, false, false, false, "", "US California");
        Check(displayConnected.Tone == StatusTone.Success &&
              displayConnected.Text == TrayLogic.ConnectedLabel(connected, "US California"),
            "MainWindowService connected status display");
        var displayConnecting = MainWindowService.BuildStatusDisplay(ready, false, true, true, "Server-1", "");
        Check(displayConnecting.Tone == StatusTone.Accent &&
              displayConnecting.Text == "در حال اتصال به " + MainLogic.Ltr("Server-1"),
            "MainWindowService connecting status display uses target name");
        var displayConnectingNoName = MainWindowService.BuildStatusDisplay(ready, false, true, true, "", "");
        Check(displayConnectingNoName.Tone == StatusTone.Accent && displayConnectingNoName.Text == "در حال اتصال…",
            "MainWindowService connecting status display without target name");
        var displayLeftover = MainWindowService.BuildStatusDisplay(leftover, false, false, false, "", "");
        Check(displayLeftover.Tone == StatusTone.Accent && displayLeftover.Text == "قطع — باقیمانده اتصال قبلی",
            "MainWindowService leftover status display");
        var displayReady = MainWindowService.BuildStatusDisplay(ready, false, false, false, "", "");
        Check(displayReady.Tone == StatusTone.Muted && displayReady.Text == "قطع",
            "MainWindowService disconnected status display");
        var displayFailed = MainWindowService.BuildStatusDisplay(null, true, true, true, "x", "");
        Check(displayFailed.Tone == StatusTone.Error && displayFailed.Text == "نامشخص",
            "MainWindowService status read failure display");

        var buttonsSelected = MainWindowService.BuildConnectionButtons(ready, true, true, false, false, false, false, false);
        Check(buttonsSelected.ConnectEnabled && !buttonsSelected.DisconnectEnabled && !buttonsSelected.CanCancelConnect,
            "MainWindowService connection buttons allow connect for selected server");
        var buttonsConnected = MainWindowService.BuildConnectionButtons(connected, true, true, false, false, false, false, false);
        Check(!buttonsConnected.ConnectEnabled && buttonsConnected.DisconnectEnabled,
            "MainWindowService connection buttons allow disconnect when connected");
        var buttonsCancel = MainWindowService.BuildConnectionButtons(connected, true, true, true, true, false, false, false);
        Check(!buttonsCancel.ConnectEnabled && buttonsCancel.DisconnectEnabled && buttonsCancel.CanCancelConnect,
            "MainWindowService connection buttons allow cancel while connecting");
        var buttonsCancelRequested = MainWindowService.BuildConnectionButtons(ready, true, true, true, true, false, false, true);
        Check(!buttonsCancelRequested.ConnectEnabled && !buttonsCancelRequested.DisconnectEnabled && !buttonsCancelRequested.CanCancelConnect,
            "MainWindowService connection buttons disable cancel after request");
        var buttonsNotLoggedIn = MainWindowService.BuildConnectionButtons(ready, false, true, false, false, false, false, false);
        Check(!buttonsNotLoggedIn.ConnectEnabled && !buttonsNotLoggedIn.DisconnectEnabled,
            "MainWindowService connection buttons require login");
        var buttonsTesting = MainWindowService.BuildConnectionButtons(ready, true, true, false, false, true, false, false);
        Check(!buttonsTesting.ConnectEnabled && !buttonsTesting.DisconnectEnabled,
            "MainWindowService connection buttons disable actions during tests");

        Check(MainWindowService.BuildSelectionHint(ready, true, false, "", "") ==
              "برای اتصال، یک سرور را از فهرست انتخاب کنید یا روی سرور دوبار کلیک کنید.",
            "MainWindowService selection hint without selection");
        Check(MainWindowService.BuildSelectionHint(ready, false, false, "", "").Contains("ابتدا وارد شوید"),
            "MainWindowService selection hint requires login");
        Check(MainWindowService.BuildSelectionHint(ready, true, true, "Server-1", "1.2.3.4") ==
              "سرور انتخاب شده: " + MainLogic.Ltr("Server-1") + " — " + MainLogic.Ltr("1.2.3.4"),
            "MainWindowService selection hint names selected server");
        Check(MainWindowService.BuildSelectionHint(connected, true, true, "Server-1", "1.2.3.4") == "",
            "MainWindowService selection hint empty when connected");

        var targetA = new ServerTarget
        {
            Region = new RegionInfo { Id = "us_california", Name = "US California", Country = "US" },
            Server = new ServerEntry("147.90.21.29", "Server-1", 1338),
        };
        var targetB = new ServerTarget
        {
            Region = new RegionInfo { Id = "nl_amsterdam", Name = "NL Amsterdam", Country = "NL" },
            Server = new ServerEntry("1.2.3.4", "Server-2", 1338),
        };
        var targetC = new ServerTarget
        {
            Region = new RegionInfo { Id = "us_california", Name = "US California", Country = "US" },
            Server = new ServerEntry("5.6.7.8", "Server-3", 1338),
        };
        var all = new List<ServerTarget> { targetA, targetB, targetC };
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero);
        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = new ServerHealthRecord { ServerKey = targetA.Key, Healthy = true, LatencyMs = 100, TestedAtUtc = now },
            [targetB.Key] = new ServerHealthRecord { ServerKey = targetB.Key, Healthy = false, LatencyMs = 0, TestedAtUtc = now },
        };
        var favorites = new List<string> { MainLogic.FavoriteKey(targetA) };

        var filtered = MainWindowService.ApplyServerFilter(all, "", false, favorites, "", records, now, ServerSortMode.Default, false);
        Check(filtered.OrderedTargets.Count == 3 && filtered.Favorites.Count == 1 &&
              filtered.FooterText == MainWindowService.BuildFooterText(3, 3, 1),
            "MainWindowService filter returns ordered list and footer");
        Check(filtered.OrderedTargets[0].Key == targetA.Key && filtered.OrderedTargets[1].Key == targetC.Key &&
              filtered.OrderedTargets[2].Key == targetB.Key,
            "MainWindowService filter keeps healthy then untested then failed order");
        var favoritesOnly = MainWindowService.ApplyServerFilter(all, "", true, favorites, "", records, now, ServerSortMode.Default, false);
        Check(favoritesOnly.OrderedTargets.Count == 1 && favoritesOnly.OrderedTargets[0].Key == targetA.Key,
            "MainWindowService favorites filter keeps only favorites");
        var countryOnly = MainWindowService.ApplyServerFilter(all, "", false, favorites, "NL", records, now, ServerSortMode.Default, false);
        Check(countryOnly.OrderedTargets.Count == 1 && countryOnly.OrderedTargets[0].Key == targetB.Key,
            "MainWindowService country filter applies selected country");
        var searchOnly = MainWindowService.ApplyServerFilter(all, "Server-3", false, favorites, "", records, now, ServerSortMode.Default, false);
        Check(searchOnly.OrderedTargets.Count == 1 && searchOnly.OrderedTargets[0].Key == targetC.Key,
            "MainWindowService search filter matches server cn");
        Check(MainWindowService.BuildFooterText(1, 3, 1) ==
              "نمایش " + MainLogic.Ltr("1") + " سرور از " + MainLogic.Ltr("3") + " | علاقه مندی ها: " + MainLogic.Ltr("1"),
            "MainWindowService footer text exact");
        Check(MainWindowService.DefaultSortDescending(ServerSortMode.Speed) &&
              MainWindowService.DefaultSortDescending(ServerSortMode.LastTest) &&
              !MainWindowService.DefaultSortDescending(ServerSortMode.Latency),
            "MainWindowService default sort direction");
        var toggled = MainWindowService.NextSortState(ServerSortMode.Default, false, ServerSortMode.Default);
        Check(toggled.Mode == ServerSortMode.Default && toggled.Descending,
            "MainWindowService clicking same column toggles direction");
        var changed = MainWindowService.NextSortState(ServerSortMode.Default, false, ServerSortMode.Speed);
        Check(changed.Mode == ServerSortMode.Speed && changed.Descending,
            "MainWindowService clicking new column uses default direction");

        var countryMissing = MainWindowService.RefreshCountryOptions(all, "ZZ");
        Check(countryMissing.SelectedCountryCode == "" && countryMissing.ButtonText == "همه کشورها" &&
              countryMissing.Options.Any(o => o.Code == "US") && countryMissing.Options.Any(o => o.Code == "NL"),
            "MainWindowService clears missing selected country and builds options");
        var countryUs = MainWindowService.RefreshCountryOptions(all, "us");
        Check(countryUs.SelectedCountryCode == "us" &&
              countryUs.ButtonText == MainWindowService.BuildCountryButtonText(countryUs.Options, "US"),
            "MainWindowService keeps valid selected country and button text");
        Check(MainWindowService.BuildLastUpdatedText(null, false) == "بروزرسانی: " + MainLogic.Ltr("نامشخص"),
            "MainWindowService last updated text unknown");
        Check(!MainWindowService.BuildLastUpdatedText(now, false).EndsWith(" (ذخیره شده)") &&
              MainWindowService.BuildLastUpdatedText(now, true).EndsWith(" (ذخیره شده)") &&
              MainWindowService.BuildLastUpdatedToolTip(now, true).Contains("(نسخه ذخیره شده)"),
            "MainWindowService last updated cache suffix and tooltip");

        var speedTargets = MainWindowService.SelectSpeedTargets(all, new List<string> { targetB.Key, "missing" }, targetA);
        Check(speedTargets.Count == 1 && speedTargets[0].Key == targetB.Key,
            "MainWindowService speed selection prefers selected keys present in list");
        var fallbackSpeed = MainWindowService.SelectSpeedTargets(all, new List<string>(), targetA);
        Check(fallbackSpeed.Count == 1 && fallbackSpeed[0].Key == targetA.Key,
            "MainWindowService speed selection falls back to selected target");
        var connectedStatus = new QuickStatus
        {
            Connected = true,
            Region = targetA.RegionId,
            ServerIp = targetA.Server.Ip,
            ServerCn = targetA.Server.Cn,
        };
        var speedUiEmpty = MainWindowService.BuildSpeedUiState(new List<ServerTarget>(), ready, true, true, false, 20_000_000, "", t => t.Server.Cn);
        Check(!speedUiEmpty.TestEnabled && speedUiEmpty.StatusText.Contains("سرور را انتخاب کنید"),
            "MainWindowService speed UI empty selection");
        var speedUiConnected = MainWindowService.BuildSpeedUiState(new List<ServerTarget> { targetA }, connectedStatus, true, false, false, 20_000_000, "", t => "US California");
        Check(speedUiConnected.TestEnabled && speedUiConnected.StatusText.Contains("از داخل تونل PiaConfig"),
            "MainWindowService speed UI single connected server runs without wireproxy");
        var speedUiWireproxy = MainWindowService.BuildSpeedUiState(new List<ServerTarget> { targetA }, ready, true, false, false, 20_000_000, "", t => "US California");
        Check(!speedUiWireproxy.TestEnabled && speedUiWireproxy.StatusText.Contains("wireproxy-awg.exe"),
            "MainWindowService speed UI reports missing wireproxy");
        var speedUiMulti = MainWindowService.BuildSpeedUiState(new List<ServerTarget> { targetA, targetB }, ready, true, true, false, 20_000_000, "قبلی", t => t.Server.Cn);
        Check(speedUiMulti.TestEnabled && speedUiMulti.ButtonContent.Contains("2") &&
              speedUiMulti.StatusText.EndsWith(" | قبلی") && speedUiMulti.UsageText.Contains("مصرف تقریبی برای"),
            "MainWindowService speed UI multi-server summary and usage");
        Check(MainWindowService.FormatMb(1_500_000) == "1.5", "MainWindowService FormatMb");
        Check(MainWindowService.DescribeSpeedError("PC-6001: x").Contains("wireproxy-awg.exe"),
            "MainWindowService speed error maps PC-6001");
        Check(MainWindowService.DescribeSpeedError("PC-6003: boom") == "اتصال تست از طریق wireproxy برقرار نشد: boom",
            "MainWindowService speed error maps PC-6003");
        var mixedSummary = MainWindowService.BuildSpeedSummary(false, new List<string> { "ok" }, new List<string> { "bad" });
        Check(mixedSummary.Contains("موفق: ok") && mixedSummary.Contains("ناموفق: bad"),
            "MainWindowService speed summary combines success and failure");
        Check(MainWindowService.BuildSpeedSummary(true, new List<string>(), new List<string>()) == "تست لغو شد." &&
              MainWindowService.BuildSpeedSummary(false, new List<string>(), new List<string>()) == "نتیجه ای ثبت نشد.",
            "MainWindowService speed summary empty cases");

        var tempPath = Path.Combine(Path.GetTempPath(), "PiaConfigServiceTests-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new ServerHealthStore(tempPath);
            store.Records[targetA.Key] = new ServerHealthRecord
            {
                ServerKey = targetA.Key,
                Healthy = true,
                LatencyMs = 50,
                TestedAtUtc = now,
                DownloadMbps = 42,
                SpeedTestedAtUtc = now.AddMinutes(-1),
            };
            MainWindowService.ApplyHealthResults(store, new[]
            {
                new HealthTestResult { Target = targetA, Healthy = false, LatencyMs = 0, Error = "timeout" },
            }, now.AddMinutes(5));
            Check(!store.Records[targetA.Key].Healthy && store.Records[targetA.Key].Error == "timeout" &&
                  store.Records[targetA.Key].DownloadMbps == 42,
                "MainWindowService health results keep previous speed fields");
            MainWindowService.ApplySpeedResults(store, new (ServerTarget Target, SpeedTestResult Result)[]
            {
                (targetA, new SpeedTestResult { Ok = true, DownloadMbps = 88.5 }),
            }, now.AddMinutes(6));
            Check(store.Records[targetA.Key].DownloadMbps == 88.5 && !store.Records[targetA.Key].Healthy &&
                  store.Records[targetA.Key].LatencyMs == 0,
                "MainWindowService speed results update speed fields and keep health fields");
        }
        finally
        {
            try { File.Delete(tempPath); } catch { }
        }

        var healthResults = new List<HealthTestResult>
        {
            new() { Target = targetA, Healthy = true, LatencyMs = 10 },
            new() { Target = targetB, Healthy = false },
        };
        Check(MainWindowService.BuildHealthInitialText("تست", 2) == "تست: 0 از " + MainLogic.Ltr("2"),
            "MainWindowService health initial text");
        Check(MainWindowService.BuildHealthProgressText("تست", new HealthProgress { Completed = 1, Total = 2, HealthyCount = 1, FailedCount = 0 }) ==
              "تست: " + MainLogic.Ltr("1") + " از " + MainLogic.Ltr("2") + " — سالم: " + MainLogic.Ltr("1") + "، ناموفق: " + MainLogic.Ltr("0"),
            "MainWindowService health progress text");
        Check(MainWindowService.BuildHealthFinalStatus("تست", 3, healthResults, null, false).Contains("انجام نشده: " + MainLogic.Ltr("1")),
            "MainWindowService health final status reports not run");
        Check(MainWindowService.BuildHealthFinalStatus("تست", 2, healthResults.GetRange(0, 1), null, true).StartsWith("تست لغو شد") &&
              MainWindowService.BuildHealthFinalStatus("تست", 2, healthResults, "خطا", false).Contains("ناموفق بود: خطا"),
            "MainWindowService health final status handles cancel and error");
    }

    private static void TestUiThemeBase()
    {
        var light = UiTheme.LoadThemeResources(UiThemeMode.Light);
        var dark = UiTheme.LoadThemeResources(UiThemeMode.Dark);
        Check(light["UiFontFamily"] is System.Windows.Media.FontFamily font &&
              font.Source.Contains("Vazirmatn", StringComparison.OrdinalIgnoreCase),
            "UiTheme light theme supplies the Vazirmatn font");
        Check(dark["UiFontFamily"] is System.Windows.Media.FontFamily darkFont &&
              darkFont.Source.Contains("Vazirmatn", StringComparison.OrdinalIgnoreCase),
            "UiTheme dark theme supplies the Vazirmatn font");
        Check(light.MergedDictionaries.Count == 2 && dark.MergedDictionaries.Count == 2,
            "UiTheme theme resources merge colors and base styles");
        var lightColors = light.MergedDictionaries[0];
        var darkColors = dark.MergedDictionaries[0];
        var baseStyles = light.MergedDictionaries[1];
        string[] brushKeys =
        {
            "UiBgBrush", "UiBgGradientBrush", "UiWindowBrush", "UiWindowAltBrush", "UiCardBrush", "UiLineBrush", "UiTextBrush",
            "UiMutedBrush", "UiAccentBrush", "UiAccentHoverBrush", "UiOnAccentBrush", "UiAccentSoftBrush",
            "UiSuccessBrush", "UiSuccessSoftBrush", "UiWarningBrush", "UiErrorBrush", "UiErrorSoftBrush", "UiCardBorderBrush",
            "UiCardHoverBrush", "UiSelectionBrush", "UiScrollThumbBrush",
        };
        bool KeysMatch(System.Windows.ResourceDictionary dict, string[] keys)
        {
            var present = dict.Keys.Cast<object>().Select(k => k?.ToString() ?? "").OrderBy(k => k, StringComparer.Ordinal).ToList();
            var expected = keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            return present.SequenceEqual(expected);
        }
        Check(KeysMatch(lightColors, brushKeys) && KeysMatch(darkColors, brushKeys),
            "UiTheme light and dark palettes define the same color keys");
        System.Windows.Media.Color ColorOf(System.Windows.ResourceDictionary dict, string key)
        {
            return ((System.Windows.Media.SolidColorBrush)dict[key]).Color;
        }
        Check(ColorOf(lightColors, "UiBgBrush") == System.Windows.Media.Color.FromRgb(0xE6, 0xEA, 0xF2) &&
              ColorOf(lightColors, "UiAccentBrush") == System.Windows.Media.Color.FromRgb(0x3B, 0x5B, 0xDB) &&
              ColorOf(darkColors, "UiBgBrush") == System.Windows.Media.Color.FromRgb(0x04, 0x06, 0x0C) &&
              ColorOf(darkColors, "UiAccentBrush") == System.Windows.Media.Color.FromRgb(0x7F, 0xA2, 0xFF),
            "UiTheme palettes use the design v6 light and dark base colors");
        Check(darkColors["UiBgGradientBrush"] is System.Windows.Media.RadialGradientBrush darkGradient &&
              darkGradient.GradientStops.Count == 3 &&
              lightColors["UiBgGradientBrush"] is System.Windows.Media.SolidColorBrush,
            "UiTheme dark palette has the top radial background gradient and light stays flat");

        string[] styleKeys =
        {
            "UiWindowTitle", "UiSectionTitle", "UiBodyText", "UiCaptionText", "UiLtrText",
            "UiButtonPrimary", "UiButtonSecondary", "UiButtonDanger", "UiButtonGhost", "UiIconButton",
            "UiCard", "UiCardFlat", "UiChip", "UiChipActive", "UiInputTextBox", "UiInputPasswordBox",
            "UiListBox", "UiListItem", "UiListHeader", "UiListRowText",
        };
        bool HasKey(System.Windows.ResourceDictionary dict, object key)
        {
            return dict.Keys.Cast<object>().Any(k => Equals(k, key));
        }
        Check(styleKeys.All(k => HasKey(baseStyles, k)),
            "UiTheme base dictionary defines typography, button, card, chip, input and list styles");
        Check(HasKey(baseStyles, typeof(System.Windows.Controls.TextBox)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.PasswordBox)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.ListBox)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.ListBoxItem)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.ComboBox)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.ComboBoxItem)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.ToolTip)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.ContextMenu)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.MenuItem)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.CheckBox)) &&
              HasKey(baseStyles, typeof(System.Windows.Controls.Primitives.ScrollBar)),
            "UiTheme base dictionary provides implicit input, list, combo, menu, tooltip, checkbox and scrollbar styles");
        Check(baseStyles.Contains(typeof(System.Windows.Shapes.Path)) &&
              ((System.Windows.Style)baseStyles[typeof(System.Windows.Shapes.Path)]).Setters.Any(s =>
                  s is System.Windows.Setter { Property: var prop } setter &&
                  prop == System.Windows.FrameworkElement.FlowDirectionProperty &&
                  Equals(setter.Value, System.Windows.FlowDirection.LeftToRight)),
            "UiTheme keeps non-directional line icons left-to-right in RTL");
        bool UsesIdealTextFormatting(object styleKey)
        {
            if (!baseStyles.Contains(styleKey) || baseStyles[styleKey] is not System.Windows.Style style) return false;
            return style.Setters.OfType<System.Windows.Setter>().Any(s =>
                s.Property == System.Windows.Media.TextOptions.TextFormattingModeProperty &&
                Equals(s.Value, System.Windows.Media.TextFormattingMode.Ideal));
        }
        Check(UsesIdealTextFormatting(typeof(System.Windows.Controls.ToolTip)) &&
              UsesIdealTextFormatting(typeof(System.Windows.Controls.ContextMenu)) &&
              UsesIdealTextFormatting(typeof(System.Windows.Controls.MenuItem)) &&
              UsesIdealTextFormatting(typeof(System.Windows.Controls.ComboBox)) &&
              UsesIdealTextFormatting(typeof(System.Windows.Controls.ComboBoxItem)),
            "ThemeBase tooltip, context menu and combo styles use Ideal text formatting");
        var compactMenu = baseStyles["CompactContextMenuStyle"] as System.Windows.Style;
        Check(compactMenu is not null &&
              compactMenu.Setters.OfType<System.Windows.Setter>().Any(s =>
                  s.Property == System.Windows.FrameworkElement.MinWidthProperty && Equals(s.Value, 0.0)) &&
              ((System.Windows.Style)baseStyles[typeof(System.Windows.Controls.ContextMenu)]).Setters
                  .OfType<System.Windows.Setter>().Any(s =>
                      s.Property == System.Windows.FrameworkElement.MinWidthProperty && Equals(s.Value, 190.0)),
            "ThemeBase provides a compact context menu style that sizes to its text");
        var designTokensLight = new Dictionary<string, string>
        {
            ["UiBgBrush"] = "#FFE6EAF2", ["UiWindowBrush"] = "#FFFFFFFF", ["UiWindowAltBrush"] = "#FFFFFFFF",
            ["UiCardBrush"] = "#FFF4F6FA", ["UiLineBrush"] = "#FFDFE4EE", ["UiTextBrush"] = "#FF141C2E",
            ["UiMutedBrush"] = "#FF5F6B85", ["UiAccentBrush"] = "#FF3B5BDB", ["UiOnAccentBrush"] = "#FFFFFFFF",
            ["UiAccentSoftBrush"] = "#FFE7ECFD", ["UiSuccessBrush"] = "#FF0F9D6E", ["UiWarningBrush"] = "#FFB26B00",
            ["UiErrorBrush"] = "#FFD6373D", ["UiErrorSoftBrush"] = "#FFFDECEC", ["UiCardHoverBrush"] = "#FFEEF1F8",
            ["UiSelectionBrush"] = "#FFE7ECFD",
        };
        var designTokensDark = new Dictionary<string, string>
        {
            ["UiBgBrush"] = "#FF04060C", ["UiWindowBrush"] = "#FF0A1020", ["UiWindowAltBrush"] = "#FF0E1628",
            ["UiCardBrush"] = "#FF121C31", ["UiLineBrush"] = "#FF263553", ["UiTextBrush"] = "#FFF2F7FF",
            ["UiMutedBrush"] = "#FF9FADCC", ["UiAccentBrush"] = "#FF7FA2FF", ["UiOnAccentBrush"] = "#FF07122E",
            ["UiAccentSoftBrush"] = "#FF18294F", ["UiSuccessBrush"] = "#FF3EE0A0", ["UiWarningBrush"] = "#FFFFC857",
            ["UiErrorBrush"] = "#FFFF7A8A", ["UiErrorSoftBrush"] = "#FF2E1520", ["UiCardHoverBrush"] = "#FF16223A",
            ["UiSelectionBrush"] = "#FF18294F",
        };
        Check(designTokensLight.All(kv => ColorOf(lightColors, kv.Key).ToString() == kv.Value) &&
              designTokensDark.All(kv => ColorOf(darkColors, kv.Key).ToString() == kv.Value),
            "UiTheme light and dark tokens match the design CSS colors");
        var primaryStyle = (System.Windows.Style)baseStyles["UiButtonPrimary"];
        Check(primaryStyle.TargetType == typeof(System.Windows.Controls.Button) && primaryStyle.Setters.Count >= 3 &&
              primaryStyle.BasedOn is System.Windows.Style,
            "UiTheme primary button style has control setters and inherits the button base");
        var listStyle = (System.Windows.Style)baseStyles["UiListBox"];
        Check(listStyle.Setters.Any(s => s is System.Windows.Setter setter &&
              setter.Property == System.Windows.Controls.VirtualizingPanel.VirtualizationModeProperty &&
              Equals(setter.Value, System.Windows.Controls.VirtualizationMode.Recycling)),
            "UiTheme list style enables virtualization recycling");
    }

    private static void TestRtlNonMirroring()
    {
        static byte[] RenderHosted(System.Windows.FrameworkElement child, System.Windows.FlowDirection flow, int width, int height)
        {
            var host = new System.Windows.Controls.Border
            {
                Width = width,
                Height = height,
                Background = System.Windows.Media.Brushes.White,
                FlowDirection = flow,
                Child = child,
            };
            host.Measure(new System.Windows.Size(width, height));
            host.Arrange(new System.Windows.Rect(0, 0, width, height));
            host.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(host);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            bool anyInk = false;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i] < 250 || pixels[i + 1] < 250 || pixels[i + 2] < 250)
                {
                    anyInk = true;
                    break;
                }
            }
            if (anyInk) return pixels;
            var window = new System.Windows.Window
            {
                WindowStyle = System.Windows.WindowStyle.None,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                Width = width,
                Height = height,
                Left = -20000,
                Top = -20000,
                Content = host,
            };
            try
            {
                window.Show();
                window.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                bitmap.Render(host);
                bitmap.CopyPixels(pixels, width * 4, 0);
                return pixels;
            }
            finally
            {
                try { window.Close(); } catch { }
            }
        }

        var usLtr = RenderHosted(new FlagIcon { Width = 24, Height = 16, CountryCode = "US" }, System.Windows.FlowDirection.LeftToRight, 24, 16);
        var usRtl = RenderHosted(new FlagIcon { Width = 24, Height = 16, CountryCode = "US" }, System.Windows.FlowDirection.RightToLeft, 24, 16);
        Check(usLtr.SequenceEqual(usRtl), "US flag bitmap is not mirrored inside an RTL parent");
        int leftScore = 0, rightScore = 0;
        for (int y = 0; y < 7; y++)
        {
            for (int x = 0; x < 9; x++)
            {
                int li = (y * 24 + x) * 4;
                int ri = (y * 24 + (23 - x)) * 4;
                leftScore += usLtr[li] - usLtr[li + 2];
                rightScore += usLtr[ri] - usLtr[ri + 2];
            }
        }
        Check(leftScore > rightScore + 400, "US flag blue canton stays on the left in RTL");

        var iconGeometries = new Dictionary<string, string>
        {
            ["check"] = "M 2.5 7 L 5.5 10 L 11.5 4",
            ["speed"] = "M 13,2 L 4,14 L 11,14 L 10,22 L 20,10 L 13,10 Z",
            ["health"] = "M 5,20 L 5,16 M 10,20 L 10,12 M 15,20 L 15,8 M 20,20 L 20,4",
            ["panel"] = "M4 4h16v16H4z M15 4v16",
        };
        foreach (var pair in iconGeometries)
        {
            System.Windows.FrameworkElement MakeIcon() => new IconPath
            {
                Width = 24,
                Height = 24,
                Data = System.Windows.Media.Geometry.Parse(pair.Value),
                Stroke = System.Windows.Media.Brushes.Black,
                StrokeThickness = 2,
                Stretch = System.Windows.Media.Stretch.Uniform,
            };
            var ltr = RenderHosted(MakeIcon(), System.Windows.FlowDirection.LeftToRight, 24, 24);
            var rtl = RenderHosted(MakeIcon(), System.Windows.FlowDirection.RightToLeft, 24, 24);
            Check(ltr.SequenceEqual(rtl), "IconPath " + pair.Key + " is not mirrored inside an RTL parent");
            Check(ltr.Any(b => b < 128), "IconPath " + pair.Key + " renders visible pixels");
        }
        Check(new FlagIcon().FlowDirection == System.Windows.FlowDirection.LeftToRight &&
              new IconPath().FlowDirection == System.Windows.FlowDirection.LeftToRight &&
              new Sparkline().FlowDirection == System.Windows.FlowDirection.LeftToRight &&
              new StackedBar().FlowDirection == System.Windows.FlowDirection.LeftToRight,
            "Central non-mirroring controls keep LTR orientation");
    }

    private static void TestGroup7Components()
    {
        Check(Enum.GetValues<ToastTone>().Contains(ToastTone.Info) &&
              AppToast.ToastWidth == 340 && AppToast.AccentWidth == 4 &&
              AppToast.ToneBrushKey(ToastTone.Info) == "UiAccentBrush" &&
              AppToast.ToneBrushKey(ToastTone.Success) == "UiSuccessBrush" &&
              AppToast.ToneBrushKey(ToastTone.Warning) == "UiWarningBrush" &&
              AppToast.ToneBrushKey(ToastTone.Error) == "UiErrorBrush" &&
              AppToast.ToneIconData(ToastTone.Success) != AppToast.ToneIconData(ToastTone.Info) &&
              AppToast.ToneIconData(ToastTone.Error) == AppToast.ToneIconData(ToastTone.Warning),
            "AppToast exposes the design toast width, accent bar and tone palette including info");

        var banner = new StatusBanner();
        banner.Title = "تداخل با VPN دیگر";
        banner.Message = "متن راهنما";
        banner.Tone = StatusTone.Accent;
        Check(banner.Title == "تداخل با VPN دیگر" && banner.Message == "متن راهنما" &&
              banner.Tone == StatusTone.Accent && banner.CornerRadius.TopLeft == 10 &&
              banner.Child is System.Windows.Controls.Grid &&
              StatusBanner.ToneResourceKey(StatusTone.Success) == "UiSuccessBrush" &&
              StatusBanner.ToneResourceKey(StatusTone.Accent) == "UiWarningBrush" &&
              StatusBanner.ToneResourceKey(StatusTone.Error) == "UiErrorBrush" &&
              StatusBanner.ToneResourceKey(StatusTone.Muted) == "UiAccentBrush",
            "StatusBanner component keeps design tone tokens and title/message");

        MessageCenter.Clear();
        for (int i = 1; i <= 55; i++)
        {
            MessageCenter.Add("عنوان " + i, "پیام " + i, i % 2 == 0 ? ToastTone.Success : ToastTone.Info);
        }
        var snapshot = MessageCenter.Snapshot();
        Check(MessageCenter.Count == MessageCenter.MaxEntries &&
              snapshot.Count == MessageCenter.MaxEntries &&
              snapshot[0].Title == "عنوان 55" && snapshot[0].Tone == ToastTone.Info &&
              snapshot[^1].Title == "عنوان 6",
            "MessageCenter keeps the newest bounded toast messages");
        MessageCenter.Clear();
        Check(MessageCenter.Count == 0 && MessageCenter.Snapshot().Count == 0,
            "MessageCenter clears all messages");

        var lightPalette = TrayMenuPalette.FromTheme(UiThemeMode.Light);
        var darkPalette = TrayMenuPalette.FromTheme(UiThemeMode.Dark);
        Check(lightPalette.Window == System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF) &&
              lightPalette.Card == System.Windows.Media.Color.FromRgb(0xF4, 0xF6, 0xFA) &&
              lightPalette.Line == System.Windows.Media.Color.FromRgb(0xDF, 0xE4, 0xEE) &&
              lightPalette.Text == System.Windows.Media.Color.FromRgb(0x14, 0x1C, 0x2E) &&
              lightPalette.Accent == System.Windows.Media.Color.FromRgb(0x3B, 0x5B, 0xDB) &&
              darkPalette.Window == System.Windows.Media.Color.FromRgb(0x0A, 0x10, 0x20) &&
              darkPalette.Card == System.Windows.Media.Color.FromRgb(0x12, 0x1C, 0x31) &&
              darkPalette.Line == System.Windows.Media.Color.FromRgb(0x26, 0x35, 0x53) &&
              darkPalette.Text == System.Windows.Media.Color.FromRgb(0xF2, 0xF7, 0xFF) &&
              darkPalette.Accent == System.Windows.Media.Color.FromRgb(0x7F, 0xA2, 0xFF) &&
              darkPalette.Success == System.Windows.Media.Color.FromRgb(0x3E, 0xE0, 0xA0) &&
              darkPalette.Warning == System.Windows.Media.Color.FromRgb(0xFF, 0xC8, 0x57) &&
              darkPalette.Error == System.Windows.Media.Color.FromRgb(0xFF, 0x7A, 0x8A),
            "TrayMenuPalette follows the design light and dark tokens");

        var connected = new QuickStatus { Connected = true, Region = "tr", ServerCn = "Server-A" };
        var menuSettings = new UiSettings
        {
            LastRegion = "tr",
            LastServerCn = "Server-A",
            LastServerIp = "1.1.1.1",
            Favorites = new List<string> { "greenland|Server-1", "us_california|Server-2" },
        };
        var connectedMenu = TrayMenuBuilder.Build(connected, busy: false, canCancelConnect: false, menuSettings);
        Check(connectedMenu.All(e => e.Text != "PiaConfig" && !e.Text.Contains("باز کردن پنجره") &&
                                     !e.Text.Contains("وضعیت") && !e.Text.StartsWith("اتصال به ")) &&
              connectedMenu.First().Action == TrayMenuAction.Disconnect &&
              connectedMenu.Any(e => e.Action == TrayMenuAction.ChangeServer && e.Text == TrayMenuBuilder.ChangeServerText) &&
              connectedMenu.Any(e => e.Text == TrayMenuBuilder.FavoritesLabel) &&
              connectedMenu.Count(e => e.Kind == TrayMenuEntryKind.Favorite) == 2 &&
              connectedMenu.First(e => e.FavoriteRegion == "greenland").CountryCode == "GL" &&
              connectedMenu.First(e => e.FavoriteRegion == "us_california").CountryCode == "US" &&
              connectedMenu.Last().Text == TrayMenuBuilder.ExitText && connectedMenu.Last().Tag == "danger",
            "Tray menu has no status line or open-window item and lists favorites with flags");
        var disconnected = new QuickStatus { Connected = false };
        var connectMenu = TrayMenuBuilder.Build(disconnected, busy: false, canCancelConnect: false, menuSettings);
        var connectItem = connectMenu.First();
        Check(connectItem.Kind == TrayMenuEntryKind.Action && connectItem.Action == TrayMenuAction.Connect &&
              connectItem.Text.StartsWith("اتصال به ") && connectItem.Enabled &&
              !connectItem.Text.Any(c => c == '\u2066' || c == '\u2067' || c == '\u2068' || c == '\u2069' ||
                                         (c >= '\u202A' && c <= '\u202E')) &&
              TrayMenuBuilder.Build(disconnected, busy: true, canCancelConnect: false, menuSettings).First().Enabled == false,
            "Tray menu shows the connect-to-last-server action without isolate glyphs and disables it while busy");
        Check(connectMenu.All(e => !e.Text.Any(c => c == '\u2066' || c == '\u2067' || c == '\u2068' || c == '\u2069')),
            "Tray menu items contain no isolate characters that Vazirmatn cannot draw");
        var emptyMenu = TrayMenuBuilder.Build(disconnected, busy: false, canCancelConnect: false, new UiSettings());
        Check(emptyMenu.First().Text == TrayMenuBuilder.ChooseServerText &&
              emptyMenu.Any(e => e.Text == TrayMenuBuilder.NoFavoritesText && !e.Enabled),
            "Tray menu offers server selection and an empty-favorites placeholder");
    }

    private static void TestFlagIcons()
    {
        var codes = MainLogic.KnownCountryCodes();
        Check(codes.Count >= 119, "FlagIconProvider known country list covers PIA countries");
        Check(codes.All(c => MainLogic.IsKnownCountryCode(c) && FlagIconProvider.CodeFor(c) == c.ToUpperInvariant()),
            "FlagIconProvider keeps every known country code");
        string[] piaCodes = (
            "AD AE AL AM AR AT AU AZ BA BD BE BG BM BN BO BR BS BT BY CA CH CL CN CO CR CU CY CZ DE DK DO DZ " +
            "EC EE EG ES FI FR GB GE GH GL GR GT GU HK HN HR HU ID IE IL IM IN IS IT JE JM JP KE KH KR KY KZ " +
            "LA LB LI LK LT LU LV MA MC MD ME MK MM MN MO MT MX MY NG NL NO NP NZ PA PE PH PK PL PR PT QA RO " +
            "RS SA SE SG SI SK TH TR TT TW UA US UY UZ VE VN ZA").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Check(piaCodes.Length >= 113 && piaCodes.All(MainLogic.IsKnownCountryCode),
            "Every PIA server-list country code is known");
        Check(MainLogic.IsKnownCountryCode("GL") && MainLogic.CountryDisplayName("GL") == "گرینلند" &&
              MainLogic.CountryEnglishName("GL") == "Greenland",
            "Greenland country names are present");
        bool allImages = true;
        int loaded = 0;
        foreach (var code in codes)
        {
            var image = FlagIconProvider.GetFlag(code) as System.Windows.Media.Imaging.BitmapSource;
            if (image is null || image.PixelWidth != 320 || image.PixelHeight < 100)
            {
                allImages = false;
                break;
            }
            loaded++;
        }
        Check(allImages && loaded == codes.Count,
            "FlagIconProvider embeds a high-resolution 320px PNG for every known country code");
        Check(piaCodes.All(c => FlagIconProvider.GetFlag(c) is System.Windows.Media.Imaging.BitmapSource),
            "Every PIA server-list country has an embedded flag file");
        var gl = FlagIconProvider.GetFlag("GL") as System.Windows.Media.Imaging.BitmapSource;
        Check(gl is not null && gl.PixelWidth == 320 && gl.PixelHeight == 213,
            "Greenland flag loads at high resolution with correct aspect");
        Check(FlagIconProvider.CodeFor("zz") == FlagIconProvider.NeutralCode &&
              FlagIconProvider.CodeFor("") == FlagIconProvider.NeutralCode &&
              FlagIconProvider.CodeFor(null) == FlagIconProvider.NeutralCode,
            "FlagIconProvider maps unknown and empty codes to the neutral icon");
        var neutral = FlagIconProvider.GetNeutral() as System.Windows.Media.Imaging.BitmapSource;
        var unknown = FlagIconProvider.GetFlag("zz") as System.Windows.Media.Imaging.BitmapSource;
        Check(neutral is not null && unknown is not null &&
              neutral.PixelWidth == 320 && neutral.PixelHeight == 213 &&
              unknown.PixelWidth == 320 && unknown.PixelHeight == 213,
            "FlagIconProvider neutral icon loads at 320x213 for unknown codes");
        var us = FlagIconProvider.GetFlag(" us ") as System.Windows.Media.Imaging.BitmapSource;
        Check(us is not null && us.PixelWidth == 320 && us.PixelHeight > 0,
            "FlagIconProvider trims and resolves known country codes");
        var decodedUs = FlagIconProvider.GetFlag("US", 52) as System.Windows.Media.Imaging.BitmapSource;
        Check(decodedUs is not null && us is not null &&
              decodedUs.PixelWidth > 0 && decodedUs.PixelWidth <= 52 && decodedUs.PixelHeight > 0 &&
              Math.Abs((double)decodedUs.PixelWidth / decodedUs.PixelHeight -
                       (double)us.PixelWidth / us.PixelHeight) < 0.08,
            "FlagIconProvider decodes flags at the requested physical pixel width for crisp DPI scaling");
        var flagView = new FlagIcon { Width = 24, Height = 16, CountryCode = "GL" };
        flagView.Measure(new System.Windows.Size(24, 16));
        flagView.Arrange(new System.Windows.Rect(0, 0, 24, 16));
        Check(Math.Abs(flagView.ActualWidth - 24) < 0.5 && Math.Abs(flagView.ActualHeight - 16) < 0.5 &&
              FlagIcon.CountryCodeProperty is not null &&
              typeof(FlagIcon).GetProperty("BorderBrush") is null,
            "FlagIcon lays out a borderless flag view for country codes");
    }

    private static void TestMainWindowConstruction()
    {
        MiniHomeWindow? window = null;
        try
        {
            window = new MiniHomeWindow();
            Check(window.Title.StartsWith("PiaConfig"), "Main window constructs with title");
            Check(window.FlowDirection == System.Windows.FlowDirection.RightToLeft, "Main window is right-to-left");
            Check(window.Width == MiniHomeWindow.MiniWindowWidth && window.Height == MiniHomeWindow.MiniWindowHeight,
                "Main window opens at the Mini Home size");
            Check(window.ViewModel is not null && !window.ViewModel.CardsExpanded && !window.ViewModel.PanelOpen,
                "Main window opens on Mini Home without cards or panel");
            Check(typeof(MiniHomeWindow).Assembly.GetType("PiaConfig.MainWindow") is null,
                "Old MainWindow type is removed and MiniHomeWindow is the only main window");
        }
        catch (Exception ex)
        {
            Check(false, "Main window construction threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
        }
    }

    private static MiniQuickTarget MiniTestQuickTarget(string name = "United States - Los Angeles 1")
    {
        return new MiniQuickTarget(true, name, "us_california", "147.90.21.29", "", "fastest");
    }

    private static MiniHomeUpdate MiniTestUpdate(
        QuickStatus? status = null,
        bool statusReadFailed = false,
        bool loggedIn = true,
        bool busy = false,
        bool busyConnecting = false,
        bool reconnecting = false,
        bool cleanupRetryPending = false,
        bool cancelRequested = false,
        int lastConnectCode = 0,
        string lastError = "",
        string connectingTargetName = "",
        MiniQuickTarget? quickTarget = null,
        string connectedDisplayName = "",
        DateTimeOffset? nowUtc = null,
        bool sessionExpired = false,
        DateTimeOffset? snoozeUntilUtc = null,
        bool snoozeFeatureEnabled = false)
    {
        return new MiniHomeUpdate(
            status ?? new QuickStatus(),
            statusReadFailed,
            loggedIn,
            busy,
            busyConnecting,
            reconnecting,
            cleanupRetryPending,
            cancelRequested,
            lastConnectCode,
            lastError,
            connectingTargetName,
            quickTarget ?? MiniTestQuickTarget(),
            connectedDisplayName,
            nowUtc ?? new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            sessionExpired,
            snoozeUntilUtc,
            snoozeFeatureEnabled);
    }

    private static void TestMiniHomeViewModel()
    {
        var targetA = new ServerTarget
        {
            Region = new RegionInfo { Id = "us_california", Name = "US California", Country = "US" },
            Server = new ServerEntry("147.90.21.29", "Server-1", 1338),
        };
        var targetB = new ServerTarget
        {
            Region = new RegionInfo { Id = "nl_amsterdam", Name = "NL Amsterdam", Country = "NL" },
            Server = new ServerEntry("1.2.3.4", "Server-2", 1338),
        };
        var targetC = new ServerTarget
        {
            Region = new RegionInfo { Id = "tr", Name = "Turkey", Country = "TR" },
            Server = new ServerEntry("5.6.7.8", "Server-3", 1338),
        };
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = "United States - Los Angeles 1",
            [targetB.Key] = "Netherlands - Amsterdam 1",
            [targetC.Key] = "Turkey - Istanbul 1",
        };
        var targets = new List<ServerTarget> { targetA, targetB, targetC };

        var health = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = new ServerHealthRecord { ServerKey = targetA.Key, Healthy = true, LatencyMs = 150 },
            [targetB.Key] = new ServerHealthRecord { ServerKey = targetB.Key, Healthy = true, LatencyMs = 60 },
            [targetC.Key] = new ServerHealthRecord { ServerKey = targetC.Key, Healthy = false, LatencyMs = 10 },
        };
        var fastest = MiniHomeService.SelectQuickTarget(targets, health, new UiSettings(), names);
        Check(fastest.Available && fastest.Source == "fastest" && fastest.DisplayName == "Netherlands - Amsterdam 1" &&
              fastest.RegionId == "nl_amsterdam" && fastest.ServerIp == "1.2.3.4",
            "MiniHomeService quick target picks the lowest healthy latency result when no last server exists");
        var fallbackSettings = new UiSettings
        {
            LastServerRegion = "tr",
            LastServerIp = "5.6.7.8",
            LastServerCn = "Server-3",
        };
        var lastPreferred = MiniHomeService.SelectQuickTarget(targets, health, fallbackSettings, names);
        Check(lastPreferred.Available && lastPreferred.Source == "last" &&
              lastPreferred.DisplayName == "Turkey - Istanbul 1" && lastPreferred.RegionId == "tr" &&
              lastPreferred.ServerIp == "5.6.7.8",
            "MiniHomeService quick target prefers the last connected server over the fastest server");
        var fallback = MiniHomeService.SelectQuickTarget(targets, new Dictionary<string, ServerHealthRecord>(), fallbackSettings, names);
        Check(fallback.Available && fallback.Source == "last" && fallback.DisplayName == "Turkey - Istanbul 1" &&
              fallback.RegionId == "tr",
            "MiniHomeService quick target falls back to the last server when no latency results exist");
        var lastRegionOnly = MiniHomeService.SelectQuickTarget(targets, null, new UiSettings { LastRegion = "nl_amsterdam" }, names);
        Check(lastRegionOnly.Available && lastRegionOnly.Source == "last" && lastRegionOnly.RegionId == "nl_amsterdam",
            "MiniHomeService quick target falls back to the last region when the last server is missing");
        var missingLast = MiniHomeService.SelectQuickTarget(targets, health,
            new UiSettings { LastServerRegion = "missing_region", LastRegion = "missing_region" }, names);
        Check(missingLast.Available && missingLast.Source == "fastest" &&
              missingLast.RegionId == "nl_amsterdam",
            "MiniHomeService quick target falls back to the fastest server when the saved server is not in the list");
        var none = MiniHomeService.SelectQuickTarget(targets, new Dictionary<string, ServerHealthRecord>(), new UiSettings(), names);
        Check(!none.Available && none.Source == "none" && none.Explanation.Length > 0,
            "MiniHomeService quick target is unavailable with an explanation when no server is known");
        var noList = MiniHomeService.SelectQuickTarget(new List<ServerTarget>(), health, new UiSettings(), names);
        Check(!noList.Available && noList.Explanation.Contains("فهرست سرورها"),
            "MiniHomeService quick target explains when the server list is not ready");

        int connects = 0, cancels = 0, disconnects = 0, panels = 0, logins = 0;
        var vm = new MiniHomeViewModel(
            "2.3.1",
            connect: () => { connects++; return Task.CompletedTask; },
            cancelConnect: () => { cancels++; return Task.CompletedTask; },
            disconnect: () => { disconnects++; return Task.CompletedTask; },
            openPanel: () => panels++,
            openLogin: () => logins++);
        Check(vm.VersionText == "نسخه " + MainLogic.Ltr("2.3.1"), "MiniHomeViewModel version text comes from the app and uses Ltr");

        var texts = new List<string>();
        void Collect()
        {
            texts.Add(vm.VersionText);
            texts.Add(vm.StatusText);
            texts.Add(vm.ServerText);
            texts.Add(vm.HintText);
            texts.Add(vm.TimerText);
            texts.Add(vm.PrimaryActionText);
            texts.Add(vm.PrimaryActionToolTip);
            texts.Add(vm.PowerToolTip);
            texts.Add(vm.SnoozeToolTip);
        }

        vm.Update(MiniTestUpdate(quickTarget: MiniTestQuickTarget()));
        Collect();
        Check(vm.State == MiniConnectionState.Disconnected && vm.Tone == StatusTone.Muted &&
              vm.StatusText == "قطع" && vm.PrimaryActionText == "اتصال سریع به سریع ترین" &&
              vm.PrimaryActionEnabled && vm.ShowPrimaryAction && vm.PowerEnabled && !vm.ShowSnooze &&
              !vm.ShowTimer && !vm.IsSpinning && vm.ServerText == MainLogic.Ltr("United States - Los Angeles 1"),
            "MiniHomeViewModel disconnected state texts, tone and actions");
        vm.PrimaryActionCommand.Execute(null);
        vm.PowerCommand.Execute(null);
        Check(connects == 2, "MiniHomeViewModel quick connect and power commands connect");
        vm.Update(MiniTestUpdate(quickTarget: MiniTestQuickTarget() with { Source = "last" }));
        Check(vm.PrimaryActionText == "اتصال به آخرین سرور" &&
              vm.PrimaryActionToolTip == "اتصال به آخرین سرور",
            "MiniHomeViewModel shows the last-server action text and tooltip for source last");
        vm.Update(MiniTestUpdate(quickTarget: MiniTestQuickTarget()));

        vm.Update(MiniTestUpdate(quickTarget: new MiniQuickTarget(false, "", "", "", "سروری پیدا نشد.", "none")));
        Collect();
        Check(vm.State == MiniConnectionState.Disconnected && !vm.PrimaryActionEnabled && !vm.PowerEnabled &&
              vm.HintText == "سروری پیدا نشد." && !vm.PrimaryActionCommand.CanExecute(null) && !vm.PowerCommand.CanExecute(null),
            "MiniHomeViewModel disabled quick connect shows the explanation");
        vm.PrimaryActionCommand.Execute(null);
        Check(connects == 2, "MiniHomeViewModel disabled quick connect command does not run");

        vm.Update(MiniTestUpdate(loggedIn: false));
        Collect();
        Check(vm.State == MiniConnectionState.NotLoggedIn && vm.Tone == StatusTone.Muted && vm.StatusText == "قطع" &&
              vm.PrimaryActionText == "ورود به حساب کاربری" && vm.PrimaryActionEnabled && !vm.PowerEnabled &&
              vm.HintText.Contains("وارد حساب کاربری"),
            "MiniHomeViewModel not logged in state");
        vm.PrimaryActionCommand.Execute(null);
        Check(logins == 1, "MiniHomeViewModel login action opens the login page");
        Check(!vm.CardsExpanded && !vm.PanelOpen && !vm.ShowCards && !vm.MaximizeEnabled,
            "MiniHomeViewModel starts in Mini mode");
        vm.ToggleCardsCommand.Execute(null);
        Check(vm.CardsExpanded && vm.ShowCards && vm.MaximizeEnabled && !vm.PanelOpen &&
              vm.ToggleCardsToolTip.Contains("بستن"),
            "MiniHomeViewModel expands cards");
        vm.ToggleCardsCommand.Execute(null);
        Check(!vm.CardsExpanded && !vm.ShowCards && !vm.MaximizeEnabled && vm.ToggleCardsToolTip == "نمایش کارت ها",
            "MiniHomeViewModel collapses cards back to Mini Home");
        vm.PanelCommand.Execute(null);
        Check(vm.PanelOpen && vm.ShowCards && vm.MaximizeEnabled && vm.IsServersTab && vm.PanelToolTip == "بستن پنل",
            "MiniHomeViewModel panel opens with servers tab");
        vm.SelectPanelTab(MiniPanelTab.Settings);
        Check(vm.IsSettingsTab && !vm.IsServersTab && !vm.IsAccountTab && !vm.IsEventsTab,
            "MiniHomeViewModel panel switches tabs");
        vm.ToggleCardsCommand.Execute(null);
        Check(!vm.PanelOpen && !vm.CardsExpanded && !vm.ShowCards && vm.PanelToolTip.Contains("پنل"),
            "MiniHomeViewModel cards arrow closes panel back to Mini Home");
        vm.OpenServersPanelCommand.Execute(null);
        Check(vm.PanelOpen && vm.IsServersTab, "MiniHomeViewModel open servers command opens the panel on servers tab");
        vm.ToggleCardsCommand.Execute(null);

        vm.Update(MiniTestUpdate(busy: true, busyConnecting: true, connectingTargetName: "Netherlands - Amsterdam 1"));
        Collect();
        Check(vm.State == MiniConnectionState.Connecting && vm.Tone == StatusTone.Accent &&
              vm.StatusText == "در حال اتصال…" && vm.ServerText == "در حال اتصال به " + MainLogic.Ltr("Netherlands - Amsterdam 1") &&
              vm.PrimaryActionText == "لغو اتصال" && vm.PrimaryActionEnabled && vm.PowerEnabled && vm.IsSpinning,
            "MiniHomeViewModel connecting state with cancel");
        vm.PrimaryActionCommand.Execute(null);
        Check(cancels == 1, "MiniHomeViewModel cancel command cancels the connection");
        vm.Update(MiniTestUpdate(busy: true, busyConnecting: true, cancelRequested: true));
        Collect();
        Check(vm.PrimaryActionText == "در حال لغو اتصال…" && !vm.PrimaryActionEnabled && !vm.PowerEnabled,
            "MiniHomeViewModel cancel requested state disables cancel again");

        vm.Update(MiniTestUpdate(busy: true));
        Collect();
        Check(vm.State == MiniConnectionState.Disconnecting && vm.Tone == StatusTone.Accent &&
              vm.StatusText == "در حال قطع اتصال…" && !vm.ShowPrimaryAction && !vm.PowerEnabled,
            "MiniHomeViewModel disconnecting state");

        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var connected = new QuickStatus
        {
            Connected = true,
            Region = "us_california",
            ServerIp = "147.90.21.29",
            ServerCn = "Server-1",
            StartedAtUtc = now.AddSeconds(-3723),
        };
        vm.Update(MiniTestUpdate(status: connected, connectedDisplayName: "United States - Los Angeles 1", nowUtc: now));
        Collect();
                Check(vm.State == MiniConnectionState.Connected && vm.Tone == StatusTone.Success && vm.StatusText == "متصل" &&
              vm.ServerText == MainLogic.Ltr("United States - Los Angeles 1") && vm.ShowTimer &&
              vm.TimerText == MainLogic.Ltr("01:02:03") && vm.ShowSnooze && !vm.SnoozeEnabled &&
              vm.SnoozeToolTip.Contains("تنظیمات") && !vm.ShowPrimaryAction && vm.PowerEnabled && !vm.IsSpinning,
            "MiniHomeViewModel connected state server name, timer and flag-gated snooze");
        vm.Update(MiniTestUpdate(status: connected, connectedDisplayName: "United States - Los Angeles 1",
            nowUtc: now, snoozeFeatureEnabled: true));
        Check(vm.SnoozeEnabled && vm.SnoozeToolTip.Contains("توقف موقت"),
            "MiniHomeViewModel enables snooze when the snooze flag is on and connected");
        vm.PowerCommand.Execute(null);
        Check(disconnects == 1, "MiniHomeViewModel power command disconnects when connected");
        var snoozeUntil = now.AddMinutes(30);
        int connectsBeforeSnooze = connects;
        vm.Update(MiniTestUpdate(status: new QuickStatus(), nowUtc: now, snoozeUntilUtc: snoozeUntil,
            snoozeFeatureEnabled: true));
        Check(vm.State == MiniConnectionState.Snoozed && vm.Tone == StatusTone.Muted &&
              vm.StatusText == "توقف موقت" && vm.HintText.Contains("30:00") &&
              vm.PrimaryActionText == "ادامه اتصال" && vm.PrimaryActionEnabled &&
              vm.PowerEnabled && vm.PowerToolTip == "ادامه اتصال" && !vm.ShowSnooze &&
              !vm.SnoozeEnabled && vm.ShowPrimaryAction,
            "MiniHomeViewModel snoozed state shows countdown and resume actions");
        vm.PrimaryActionCommand.Execute(null);
        Check(connects == connectsBeforeSnooze + 1, "MiniHomeViewModel snoozed primary action resumes the connection");
        vm.Update(MiniTestUpdate(status: new QuickStatus(), nowUtc: now, snoozeUntilUtc: now.AddMinutes(-1),
            snoozeFeatureEnabled: true));
        Check(vm.State == MiniConnectionState.Disconnected && vm.StatusText == "قطع",
            "MiniHomeViewModel expired snooze falls back to disconnected when no resume is pending");
        vm.Update(MiniTestUpdate(status: connected, connectedDisplayName: "United States - Los Angeles 1", nowUtc: now.AddSeconds(1)));
        Check(vm.TimerText == MainLogic.Ltr("01:02:04"), "MiniHomeViewModel connection timer advances");
        var connectedNoStart = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "147.90.21.29", ServerCn = "Server-1" };
        var vmNoStart = new MiniHomeViewModel("0.9.8");
        vmNoStart.Update(MiniTestUpdate(status: connectedNoStart, connectedDisplayName: "United States - Los Angeles 1", nowUtc: now));
        Check(vmNoStart.TimerText == MainLogic.Ltr("00:00:00"), "MiniHomeViewModel timer starts at zero without state start time");
        vmNoStart.Update(MiniTestUpdate(status: connectedNoStart, connectedDisplayName: "United States - Los Angeles 1", nowUtc: now.AddSeconds(5)));
        Check(vmNoStart.TimerText == MainLogic.Ltr("00:00:05"), "MiniHomeViewModel timer tracks elapsed connection time");

        vm.Update(MiniTestUpdate(busy: true, busyConnecting: true, reconnecting: true));
        Collect();
        Check(vm.State == MiniConnectionState.Reconnecting && vm.Tone == StatusTone.Accent &&
              vm.StatusText == "اتصال مجدد…" && !vm.ShowPrimaryAction && !vm.PowerEnabled && vm.IsSpinning,
            "MiniHomeViewModel reconnecting state");

        vm.Update(MiniTestUpdate(lastConnectCode: 1, lastError: "PC-3006: tunnel verification timed out"));
        Collect();
        Check(vm.State == MiniConnectionState.Error && vm.Tone == StatusTone.Error &&
              vm.StatusText == "اتصال ناموفق بود" && vm.PrimaryActionText == "تلاش دوباره" &&
              vm.PrimaryActionEnabled && vm.PowerEnabled && vm.HintText == "جزئیات در بخش رویدادها ثبت شد." &&
              vm.PrimaryActionToolTip.Contains("PC-3006"),
            "MiniHomeViewModel error state with retry");
        vm.PrimaryActionCommand.Execute(null);
        Check(connects == 4, "MiniHomeViewModel retry action connects again");
        vm.Update(MiniTestUpdate(lastConnectCode: 1, lastError: "failed",
            quickTarget: new MiniQuickTarget(false, "", "", "", "سرور قبلی موجود نیست.", "none")));
        Check(vm.State == MiniConnectionState.Error && !vm.PrimaryActionEnabled && !vm.PowerEnabled &&
              vm.HintText == "سرور قبلی موجود نیست.",
            "MiniHomeViewModel error state without target disables retry with explanation");
        vm.Update(MiniTestUpdate(statusReadFailed: true));
        Check(vm.State == MiniConnectionState.Error && vm.Tone == StatusTone.Error && vm.StatusText == "وضعیت نامشخص",
            "MiniHomeViewModel status read failure state");

        var leftover = new QuickStatus { StateExists = true, ServiceRunning = true, ServiceExists = true };
        vm.Update(MiniTestUpdate(status: leftover));
        Collect();
        Check(vm.State == MiniConnectionState.IncompleteCleanup && vm.Tone == StatusTone.Accent &&
              vm.StatusText == "قطع — باقیمانده اتصال قبلی" && vm.PrimaryActionText == "پاکسازی باقیمانده" &&
              vm.PrimaryActionEnabled && vm.PowerEnabled,
            "MiniHomeViewModel incomplete cleanup state");
        vm.PrimaryActionCommand.Execute(null);
        Check(disconnects == 2, "MiniHomeViewModel cleanup action disconnects leftovers");
        vm.Update(MiniTestUpdate(status: leftover, cleanupRetryPending: true, reconnecting: true));
        Check(vm.State == MiniConnectionState.IncompleteCleanup && vm.HintText.Contains("پاکسازی خودکار") &&
              !vm.PrimaryActionEnabled && !vm.PowerEnabled,
            "MiniHomeViewModel cleanup retry pending keeps incomplete cleanup state and disables actions");
        vm.Update(MiniTestUpdate(status: leftover, cleanupRetryPending: true));
        Check(vm.State == MiniConnectionState.IncompleteCleanup && vm.PrimaryActionEnabled,
            "MiniHomeViewModel incomplete cleanup allows manual retry between automatic attempts");

        bool noZwnj = true;
        bool noArabicForms = true;
        foreach (var text in texts)
        {
            if (text.Contains('\u200c')) noZwnj = false;
            if (text.Contains('\u064a') || text.Contains('\u0643')) noArabicForms = false;
        }
        Check(noZwnj, "MiniHomeViewModel UI texts contain no ZWNJ");
        Check(noArabicForms, "MiniHomeViewModel UI texts use Persian letter forms");
    }

    private static void TestMiniHomeCards()
    {
        var miniSpec = MiniHomeLayout.Compute(false, false, 1920, 1080);
        Check(miniSpec.Width == 312 && miniSpec.Height == 312 && !miniSpec.CanResize &&
              !miniSpec.MaximizeEnabled && !miniSpec.CardsVisible && !miniSpec.PanelVisible,
            "MiniHomeLayout Mini Home is fixed 312x312 with maximize disabled");
        var cardsSpec = MiniHomeLayout.Compute(true, false, 1920, 1080);
        Check(cardsSpec.Width == 436 && cardsSpec.Height == 926 && cardsSpec.CanResize &&
              cardsSpec.MaximizeEnabled && cardsSpec.CardsVisible && !cardsSpec.PanelVisible,
            "MiniHomeLayout cards view uses the fixed 436x926 main column with maximize enabled");
        var panelSpec = MiniHomeLayout.Compute(false, true, 1920, 1080);
        Check(panelSpec.Width == 1076 && panelSpec.Height == 926 && panelSpec.CardsVisible &&
              panelSpec.PanelVisible && panelSpec.MaximizeEnabled,
            "MiniHomeLayout panel view uses the fixed 1076x926 size with cards and panel visible");
        var clampedHeight = MiniHomeLayout.Compute(true, false, 1280, 720);
        Check(clampedHeight.Width == 436 && clampedHeight.Height == 704, "MiniHomeLayout clamps height to small work area");
        var clampedPanel = MiniHomeLayout.Compute(false, true, 900, 700);
        Check(clampedPanel.Width == 884 && clampedPanel.Height == 684 &&
              clampedPanel.MinWidth <= clampedPanel.Width && clampedPanel.MinHeight <= clampedPanel.Height,
            "MiniHomeLayout clamps the panel to the screen without invalid minimums");
        Check(MiniCardLayout.DefaultOrder.SequenceEqual(new[]
              {
                  "protection", "server", "recent", "usage", "favorites",
              }) &&
              MiniCardLayout.Cards.All(c => c.Title.Length > 0 && c.EstimatedHeight > 0) &&
              MiniCardLayout.TitleFor("usage") == "مصرف" &&
              MiniCardLayout.TitleFor("server") == "سرور و IP" &&
              MiniCardLayout.TitleFor("selected") == "سرور و IP" &&
              MiniCardLayout.TitleFor("ip") == "سرور و IP" &&
              MiniCardLayout.ComputeCardsHeight(null) == 926,
            "MiniCardLayout exposes the default five cards with merged server and IP card and 926 height");
        Check(MiniCardLayout.ComputeCardsHeight(new[] { "usage" }) == 926 - 112 - 7 &&
              MiniCardLayout.ComputeCardsHeight(new[] { "favorites" }) == 926 - 132 - 7 &&
              MiniCardLayout.ComputeCardsHeight(new[] { "server" }) == 926 - 168 - 7 &&
              MiniCardLayout.ComputeCardsHeight(MiniCardLayout.DefaultOrder) == MiniCardLayout.MinCardsHeight,
            "MiniCardLayout lowers height for hidden cards and stops at the minimum");
        var normalizedCards = MiniCardLayout.NormalizeOrder(new[] { "usage", "unknown", "USAGE", "ip", "selected" });
        Check(normalizedCards.Count == 5 && normalizedCards[0] == "usage" &&
              normalizedCards.Skip(1).SequenceEqual(new[] { "server", "protection", "recent", "favorites" }) &&
              MiniCardLayout.NormalizeHidden(new[] { "IP ", "bogus", "ip", "selected" }).SequenceEqual(new[] { "server" }) &&
              MiniCardLayout.IsVisible("server", new[] { "usage" }) &&
              MiniCardLayout.IsVisible("ip", new[] { "usage" }) &&
              !MiniCardLayout.IsVisible("selected", new[] { "server" }) &&
              !MiniCardLayout.IsVisible("usage", new[] { "usage" }),
            "MiniCardLayout normalizes order, hidden keys, legacy aliases and visibility");
        var movedCards = MiniCardLayout.Move("server", -1, MiniCardLayout.DefaultOrder);
        Check(movedCards.IndexOf("server") == 0 && movedCards[1] == "protection" &&
              MiniCardLayout.Move("server", 1, MiniCardLayout.DefaultOrder).IndexOf("server") == 2 &&
              MiniCardLayout.Move("ip", 1, normalizedCards).IndexOf("server") == normalizedCards.IndexOf("server") + 1 &&
              MiniCardLayout.Move("usage", -1, normalizedCards).SequenceEqual(normalizedCards) &&
              MiniCardLayout.Move("unknown", 1, normalizedCards).SequenceEqual(normalizedCards),
            "MiniCardLayout moves cards with bounds and ignores unknown keys");
        var reducedCardsSpec = MiniHomeLayout.Compute(
            true, false, 1920, 1080, MiniCardLayout.ComputeCardsHeight(new[] { "usage" }));
        var smallScreenReducedSpec = MiniHomeLayout.Compute(
            true, false, 1280, 600, MiniCardLayout.ComputeCardsHeight(new[] { "usage" }));
        var reducedPanelSpec = MiniHomeLayout.Compute(
            false, true, 1920, 1080, MiniCardLayout.ComputeCardsHeight(new[] { "usage" }));
        Check(reducedCardsSpec.Height == 807 && smallScreenReducedSpec.Height == 584 &&
              reducedPanelSpec.Height == 926,
            "MiniHomeLayout uses dynamic card height, clamps to the screen and keeps panel height");
        var smallSpec = MiniHomeLayout.Compute(false, true, 1920, 1080, 926, "small");
        var largeSpec = MiniHomeLayout.Compute(false, true, 1920, 1080, 926, "large");
        var largeCards = MiniHomeLayout.Compute(true, false, 1920, 1080, 926, "large");
        Check(smallSpec.Width == 1076 && largeSpec.Width == 1076 &&
              largeCards.Width == 436 && largeCards.Height == 926 &&
              MiniHomeLayout.CardsWidthFor("small") == 436 &&
              MiniHomeLayout.CardsWidthFor("large") == 436,
            "MiniHomeLayout ignores saved window size presets and keeps one fixed size");
        Check(HotkeyLogic.TryParse("Ctrl+Alt+Q", out var defaultHotkey) &&
              defaultHotkey.Modifiers == (HotkeyLogic.ModControl | HotkeyLogic.ModAlt) &&
              defaultHotkey.VirtualKey == 'Q' && defaultHotkey.NormalizedText == "Ctrl+Alt+Q" &&
              HotkeyLogic.Normalize("alt + control + f12") == "Ctrl+Alt+F12" &&
              HotkeyLogic.TryParse("Shift+Win+9", out var winHotkey) &&
              winHotkey.VirtualKey == '9' && winHotkey.NormalizedText == "Shift+Win+9",
            "HotkeyLogic parses modifiers, keys and normalizes the hotkey text");
        Check(GlobalHotkey.ModNoRepeat == 0x4000 &&
              GlobalHotkey.EffectiveModifiers(defaultHotkey) == (defaultHotkey.Modifiers | GlobalHotkey.ModNoRepeat),
            "Global hotkey registration disables key repeat");
        Check(!HotkeyLogic.TryParse("", out _) && !HotkeyLogic.TryParse("Q", out _) &&
              !HotkeyLogic.TryParse("Ctrl", out _) && !HotkeyLogic.TryParse("Ctrl+Alt", out _) &&
              !HotkeyLogic.TryParse("Ctrl+Alt+Q+W", out _) && !HotkeyLogic.TryParse("Ctrl+Alt+!", out _) &&
              HotkeyLogic.Normalize("bad") == "",
            "HotkeyLogic rejects malformed hotkeys");
        var taskbarOff = TaskbarProgressLogic.Compute(false, true, 40, false, 0);
        var taskbarHealth = TaskbarProgressLogic.Compute(true, true, 40, false, 0);
        var taskbarSpeed = TaskbarProgressLogic.Compute(true, false, 0, true, 120);
        var taskbarIdle = TaskbarProgressLogic.Compute(true, false, 0, false, 0);
        Check(!taskbarOff.Visible && taskbarOff.Value == 0 &&
              taskbarHealth.Visible && Math.Abs(taskbarHealth.Value - 0.4) < 0.001 &&
              taskbarSpeed.Visible && Math.Abs(taskbarSpeed.Value - 1.0) < 0.001 &&
              !taskbarIdle.Visible && taskbarIdle.Value == 0,
            "TaskbarProgressLogic computes taskbar progress visibility and value");

        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var (untestedText, untestedTone) = MiniHomeCardsService.DescribeLatency(null, now);
        Check(untestedText == "—" && untestedTone == StatusTone.Muted, "MiniHomeCardsService untested latency");
        var (fastText, fastTone) = MiniHomeCardsService.DescribeLatency(
            new ServerHealthRecord { Healthy = true, LatencyMs = 120, TestedAtUtc = now }, now);
        Check(fastText == MainLogic.Ltr("120 ms") && fastTone == StatusTone.Success,
            "MiniHomeCardsService green latency");
        var (midText, midTone) = MiniHomeCardsService.DescribeLatency(
            new ServerHealthRecord { Healthy = true, LatencyMs = 300, TestedAtUtc = now }, now);
        Check(midText == MainLogic.Ltr("300 ms") && midTone == StatusTone.Accent,
            "MiniHomeCardsService orange latency");
        var (fairText, fairTone) = MiniHomeCardsService.DescribeLatency(
            new ServerHealthRecord { Healthy = true, LatencyMs = 500, TestedAtUtc = now }, now);
        Check(fairText == MainLogic.Ltr("500 ms") && fairTone == StatusTone.Accent &&
              MiniHomeCardsService.LatencyGoodMaxMs == 300 && MiniHomeCardsService.LatencyFairMaxMs == 600,
            "MiniHomeCardsService realistic orange latency range 300-600 ms");
        var (slowText, slowTone) = MiniHomeCardsService.DescribeLatency(
            new ServerHealthRecord { Healthy = true, LatencyMs = 650, TestedAtUtc = now }, now);
        Check(slowText == MainLogic.Ltr("650 ms") && slowTone == StatusTone.Error,
            "MiniHomeCardsService red latency above 600 ms");
        var failedRecord = new ServerHealthRecord { Healthy = false, LatencyMs = 0, TestedAtUtc = now };
        var (failedText, failedTone) = MiniHomeCardsService.DescribeLatency(failedRecord, now);
        Check(failedText == "ناموفق" && failedTone == StatusTone.Error,
            "MiniHomeCardsService failed latency");
        var (expiredText, expiredTone) = MiniHomeCardsService.DescribeLatency(failedRecord, now.AddMinutes(31));
        Check(expiredText == "—" && expiredTone == StatusTone.Muted,
            "MiniHomeCardsService failed latency returns to untested after cooldown");

        var target = new ServerTarget
        {
            Region = new RegionInfo { Id = "us_california", Name = "US California", Country = "US" },
            Server = new ServerEntry("147.90.21.29", "Server-1", 1338),
        };
        var streamingTarget = new ServerTarget
        {
            Region = new RegionInfo { Id = "tr-streaming", Name = "Turkey Streaming Optimized", Country = "TR" },
            Server = new ServerEntry("5.6.7.8", "Server-3", 1338),
        };
        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [target.Key] = new ServerHealthRecord { ServerKey = target.Key, Healthy = true, LatencyMs = 120, TestedAtUtc = now },
        };
        var tile = MiniHomeCardsService.BuildTile(target, "United States - Los Angeles 1", records, now, target.Key);
        Check(tile.Name == MainLogic.Ltr("United States - Los Angeles 1") &&
              tile.City == MainLogic.Ltr("Los Angeles") &&
              tile.CountryCode == "US" &&
              tile.LatencyText == MainLogic.Ltr("120 ms") &&
              tile.LatencyTone == StatusTone.Success &&
              tile.IsSelected && tile.RegionId == "us_california" && tile.ServerIp == "147.90.21.29" &&
              tile.ToolTip.Contains(MainLogic.Ltr("United States - Los Angeles 1")),
            "MiniHomeCardsService builds formatted selected server tile");
        var unselectedTile = MiniHomeCardsService.BuildTile(target, "United States - Los Angeles 1", records, now, "other");
        Check(!unselectedTile.IsSelected, "MiniHomeCardsService tile selection flag");
        var settings = new UiSettings { Favorites = new List<string> { MainLogic.FavoriteKey(streamingTarget) } };
        var selected = MiniHomeCardsService.BuildSelected(streamingTarget, "Turkey - Istanbul 1 - Stream+", records, now, settings);
        Check(selected.Available && selected.Name == MainLogic.Ltr("Turkey - Istanbul 1") &&
              selected.CountryCode == "TR" && selected.LatencyText == "—" &&
              selected.IsFavorite && selected.IsStreamPlus &&
              selected.ToolTip == "هنوز تست نشده",
            "MiniHomeCardsService builds selected server with favorite and Stream+ flags without duplicating the suffix");
        var selectedTested = MiniHomeCardsService.BuildSelected(target, "United States - Los Angeles 1", records, now, settings);
        Check(selectedTested.Name == MainLogic.Ltr("United States - Los Angeles 1") &&
              selectedTested.ToolTip == "آخرین تست: " + MainLogic.FormatTestTime(now) &&
              !selectedTested.ToolTip.Contains("United States"),
            "MiniHomeCardsService selected server tooltip shows only the last test time");
        var fallbackName = MiniHomeCardsService.BuildSelected(streamingTarget, " - Stream+", records, now, settings);
        Check(fallbackName.Available && fallbackName.Name.Length > 0,
            "MiniHomeCardsService falls back to the original name when stripping leaves it empty");
        var nonStreamSelected = MiniHomeCardsService.BuildSelected(target, "United States - Los Angeles 1", records, now, settings);
        Check(nonStreamSelected.Name == MainLogic.Ltr("United States - Los Angeles 1") &&
              !nonStreamSelected.IsStreamPlus,
            "MiniHomeCardsService keeps non-streaming selected server names unchanged");
        var missingSelected = MiniHomeCardsService.BuildSelected(null, "", records, now, settings);
        Check(!missingSelected.Available && missingSelected.LatencyText == "—" &&
              missingSelected.ToolTip.Contains("سروری برای اتصال موجود نیست"),
            "MiniHomeCardsService selected server empty state");
        string protectionTip = MiniHomeCardsService.BuildProtectionToolTip();
        Check(protectionTip.Contains(MainLogic.Ltr("Kill-switch")) &&
              protectionTip.Contains(MainLogic.Ltr("IPv6")) &&
              protectionTip.Contains(MainLogic.Ltr("DNS")) &&
              !protectionTip.Contains('\u200c') && !protectionTip.Contains('\u064a') && !protectionTip.Contains('\u0643'),
            "MiniHomeCardsService protection tooltip");
        Check(MainLogic.CountryCodeForRegionId("greenland") == "GL" &&
              MainLogic.CountryCodeForRegionId("us_california") == "US" &&
              MainLogic.CountryCodeForRegionId("nl_amsterdam") == "NL" &&
              MainLogic.CountryCodeForRegionId("tr") == "TR" &&
              MainLogic.CountryCodeForRegionId("") == "",
            "CountryCodeForRegionId derives flags for unavailable favorite slots");

        Func<ServerTarget, string> nameFor = t => t == streamingTarget
            ? "Turkey - Istanbul 1 - Stream+"
            : "United States - Los Angeles 1";
        var favoriteSlots = MiniHomeCardsService.BuildFavoriteSlots(
            new[] { target, streamingTarget },
            new[] { MainLogic.FavoriteKey(streamingTarget), "tr-missing|Old-CN", "" },
            nameFor,
            records,
            now,
            target.Key);
        Check(favoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
              favoriteSlots[0].Key == MainLogic.FavoriteKey(streamingTarget) &&
              favoriteSlots[0].IsAvailable && !favoriteSlots[0].IsDimmed &&
              favoriteSlots[0].LatencyShortText == "—" &&
              favoriteSlots[1].Key == "tr-missing|Old-CN" &&
              !favoriteSlots[1].IsAvailable && favoriteSlots[1].IsDimmed &&
              favoriteSlots[1].LatencyShortText == "—" &&
              favoriteSlots[1].ToolTip.Contains("موجود نیست") &&
              favoriteSlots[1].ToolTip.Contains("راست کلیک") &&
              favoriteSlots[2].IsEmpty && favoriteSlots[2].LatencyShortText == "+" &&
              favoriteSlots[2].ToolTip.Contains("جایگاه خالی") &&
              favoriteSlots.Skip(3).All(s => s.IsEmpty),
            "MiniHomeCardsService builds twelve ordered favorite slots with plus placeholders and dimmed unavailable entries");

        var choiceFavorites = new List<string>
        {
            MainLogic.FavoriteKey(streamingTarget),
            "tr-missing|Old-CN",
            MainLogic.FavoriteKey(target),
        };
        var choices = MiniHomeCardsService.BuildFavoriteChoices(
            new[] { target, streamingTarget }, choiceFavorites, nameFor, records, now);
        Check(choices.Count == 3 && choices[0].IsAvailable &&
              choices[0].Key == MainLogic.FavoriteKey(streamingTarget) &&
              !choices[1].IsAvailable && choices[1].LatencyText == "—" &&
              choices[2].IsAvailable && choices[2].DisplayName.Contains("Los Angeles"),
            "MiniHomeCardsService builds favorite choices for the slot picker");
        Check(MiniHomeCardsService.FilterFavoriteChoices(choices, "Los Angeles").Single().Key == MainLogic.FavoriteKey(target) &&
              MiniHomeCardsService.FilterFavoriteChoices(choices, "old-cn").Single().Key == "tr-missing|Old-CN" &&
              MiniHomeCardsService.FilterFavoriteChoices(choices, "آمریکا").Single().Key == MainLogic.FavoriteKey(target) &&
              MiniHomeCardsService.FilterFavoriteChoices(choices, "zzz").Count == 0 &&
              MiniHomeCardsService.FilterFavoriteChoices(choices, "  ").Count == 3,
            "Favorite slot picker search filters favorites by name, country and key");

        var recentSettings = new UiSettings();
        foreach (var key in new[] { "a|1", "b|2", "c|3", "d|4", "e|5", "f|6" })
        {
            MiniHomeCardsService.RecordRecentServer(recentSettings, key);
        }
        Check(recentSettings.RecentServers.SequenceEqual(new[] { "f|6", "e|5", "d|4", "c|3", "b|2", "a|1" }) &&
              MiniHomeCardsService.MaxRecentServers == 6,
            "MiniHomeCardsService keeps the six most recent servers newest first");
        Check(MiniHomeCardsService.RecordRecentServer(recentSettings, "C|3") &&
              recentSettings.RecentServers.SequenceEqual(new[] { "C|3", "f|6", "e|5", "d|4", "b|2", "a|1" }),
            "MiniHomeCardsService moves an existing recent server to the front");
        Check(!MiniHomeCardsService.RecordRecentServer(recentSettings, "c|3"),
            "MiniHomeCardsService reports no change when the server is already newest");
        Check(!MiniHomeCardsService.RecordRecentServer(recentSettings, "  "),
            "MiniHomeCardsService ignores empty recent server keys");

        var samples = MiniHomeCardsService.AppendTrafficSample(null, 2.5);
        Check(samples.Count == MiniHomeCardsService.TrafficSampleCount &&
              samples[^1] == 2.5 && samples[0] == 0,
            "MiniHomeCardsService pads sparkline samples with zeros");
        samples = MiniHomeCardsService.AppendTrafficSample(samples, 4.0);
        Check(samples.Count == MiniHomeCardsService.TrafficSampleCount &&
              samples[^1] == 4.0 && samples[^2] == 2.5,
            "MiniHomeCardsService appends sparkline samples and trims the oldest");
        Check(Math.Abs(MiniHomeCardsService.ComputeTrafficSpeedMbps(0, 1024 * 1024, TimeSpan.FromSeconds(1)) - 1.0) < 0.0001 &&
              MiniHomeCardsService.ComputeTrafficSpeedMbps(100, 50, TimeSpan.FromSeconds(1)) == 0 &&
              MiniHomeCardsService.ComputeTrafficSpeedMbps(0, 100, TimeSpan.Zero) == 0,
            "MiniHomeCardsService computes live traffic speed safely");

        var vm = new MiniHomeViewModel("0.9.8");
        var cards = new MiniCardsUpdate(
            new MiniSelectedServer(true, MainLogic.Ltr("United States - Los Angeles 1"), "US",
                MainLogic.Ltr("120 ms"), StatusTone.Success, true, true, "selected tooltip"),
            new[]
            {
                new MiniServerTile(MainLogic.Ltr("A"), MainLogic.Ltr("Dallas"), "US", MainLogic.Ltr("80 ms"),
                    StatusTone.Success, "r1", "1.1.1.1", "cn1", true, "tile tooltip"),
            },
            new[]
            {
                new MiniServerTile(MainLogic.Ltr("B"), MainLogic.Ltr("Amsterdam"), "NL", MainLogic.Ltr("220 ms"),
                    StatusTone.Accent, "r2", "2.2.2.2", "cn2", false, "tile tooltip 2"),
            },
            "203.0.113.5", true, 2 * 1024 * 1024, 1024 * 1024, 1.25, 0.5,
            new[] { 0.0, 1.5, 2.25 }, true, true, protectionTip);
        vm.UpdateCards(cards);
        Check(vm.SelectedServer == cards.Selected && vm.SelectedServerAvailable &&
              vm.SelectedServer.IsFavorite && vm.SelectedServer.IsStreamPlus &&
              vm.SelectedFavoriteToolTip == "حذف از علاقه مندی ها" &&
              vm.StreamPlusText == MainLogic.Ltr("Stream+"),
            "MiniHomeViewModel selected server card state");
        Check(vm.RecentServers.Count == 1 && vm.FavoriteServers.Count == 1 &&
              vm.HasRecentServers && vm.HasFavoriteServers && vm.RecentServers[0].IsSelected,
            "MiniHomeViewModel server tile lists");
        Check(vm.FavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
              !vm.FavoriteSlots[0].IsEmpty && vm.FavoriteSlots[0].Key == "r2|cn2" &&
              vm.FavoriteSlots[0].IsAvailable &&
              vm.FavoriteSlots.Skip(1).All(s => s.IsEmpty && s.LatencyShortText == "+"),
            "MiniHomeViewModel exposes twelve favorite slots for the home card");
        vm.UpdateCards(cards with { FavoriteSlots = favoriteSlots });
        Check(vm.FavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
              vm.FavoriteSlots[0].IsAvailable && vm.FavoriteSlots[1].IsDimmed &&
              vm.FavoriteSlots[2].IsEmpty && vm.FavoriteSlots[2].LatencyShortText == "+",
            "MiniHomeViewModel applies explicit favorite slots including dimmed unavailable entries");
        int unchangedNotifications = 0;
        PropertyChangedEventHandler unchangedHandler = (_, _) => unchangedNotifications++;
        vm.PropertyChanged += unchangedHandler;
        vm.UpdateCards(cards with { FavoriteSlots = favoriteSlots });
        bool quietOnSameCards = unchangedNotifications == 0;
        vm.UpdateCards(cards with { FavoriteSlots = favoriteSlots, PublicIp = "203.0.113.9" });
        bool changedOnNewCards = unchangedNotifications > 0;
        vm.UpdateCards(cards with { FavoriteSlots = favoriteSlots });
        vm.PropertyChanged -= unchangedHandler;
        Check(quietOnSameCards && changedOnNewCards,
            "MiniHomeViewModel UpdateCards raises PropertyChanged only when card data really changes");
        Check(vm.PublicIpText == MainLogic.Ltr("203.0.113.5") &&
              vm.VpnIpText == "—" &&
              vm.DownloadText == MainLogic.Ltr(MainLogic.FormatBytes(2 * 1024 * 1024)) &&
              vm.UploadText == MainLogic.Ltr(MainLogic.FormatBytes(1024 * 1024)) &&
              vm.DownloadSpeedText == MainLogic.Ltr("1.25") &&
              vm.UploadSpeedText == MainLogic.Ltr("0.50") &&
              vm.SpeedSummaryText == MainLogic.Ltr("↓ 1.25 · ↑ 0.50 MB/s") &&
              vm.TrafficSamples.Count == 3,
            "MiniHomeViewModel IP and traffic cards");
        Check(vm.Ipv6Blocked && vm.DnsFromTunnel && vm.Ipv6Text == "مسدود" && vm.DnsText == "از تونل" &&
              vm.KillSwitchText == "خاموش" && vm.BypassText == "به زودی" &&
              vm.KillSwitchLabel == MainLogic.Ltr("Kill-switch") &&
              vm.Ipv6Label == MainLogic.Ltr("IPv6") &&
              vm.DnsLabel == MainLogic.Ltr("DNS") &&
              vm.BypassLabel == MainLogic.Ltr("Bypass") &&
              vm.ProtectionToolTip == protectionTip,
            "MiniHomeViewModel protection card state");
        var emptyCards = new MiniCardsUpdate(
            missingSelected, Array.Empty<MiniServerTile>(), Array.Empty<MiniServerTile>(),
            "", false, 0, 0, 0, 0, Array.Empty<double>(), false, false, protectionTip);
        vm.UpdateCards(emptyCards);
        Check(!vm.HasRecentServers && !vm.HasFavoriteServers && !vm.SelectedServerAvailable &&
              vm.PublicIpText == "—" && vm.DownloadText == "—" && vm.UploadText == "—" &&
              vm.Ipv6Text == "—" && vm.DnsText == "—" &&
              vm.TrafficSamples.Count == MiniHomeCardsService.TrafficSampleCount &&
              vm.SelectedFavoriteToolTip == "افزودن به علاقه مندی ها",
            "MiniHomeViewModel empty cards state");
        Check(vm.FavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
              vm.FavoriteSlots.All(s => s.IsEmpty && s.LatencyShortText == "+"),
            "MiniHomeViewModel shows twelve plus placeholder slots when there are no favorites");

        var cardTexts = new List<string>
        {
            vm.SelectedServer.Name, vm.SelectedServer.LatencyText, vm.SelectedServer.ToolTip,
            vm.PublicIpText, vm.DownloadText, vm.UploadText, vm.SpeedSummaryText,
            vm.Ipv6Text, vm.DnsText, vm.KillSwitchText, vm.BypassText,
            vm.KillSwitchLabel, vm.Ipv6Label, vm.DnsLabel, vm.BypassLabel,
            vm.StreamPlusText, vm.SelectedFavoriteToolTip, vm.ProtectionToolTip,
        };
        Check(cardTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
            "MiniHomeViewModel card texts contain no ZWNJ or Arabic letter forms");
    }

    private static ServerTarget MakeServerPanelTarget(
        string regionId, string regionName, string country, string ip, string cn)
    {
        return new ServerTarget
        {
            Region = new RegionInfo { Id = regionId, Name = regionName, Country = country },
            Server = new ServerEntry(ip, cn, 1338),
        };
    }

    private static (
        List<ServerTarget> Targets,
        Dictionary<string, string> Names,
        Dictionary<string, ServerNaming.NameInfo> Infos,
        Dictionary<string, ServerHealthRecord> Records) BuildServerPanelSample(DateTimeOffset now)
    {
        var targets = new List<ServerTarget>
        {
            MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.1", "Server-1"),
            MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.2", "Server-2"),
            MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "10.0.0.3", "Server-3"),
            MakeServerPanelTarget("de_frankfurt", "DE Frankfurt", "DE", "10.0.0.4", "Server-4"),
            MakeServerPanelTarget("tr_so", "TR Istanbul Streaming Optimized", "TR", "10.0.0.5", "Server-5"),
        };
        var infos = ServerNaming.Describe(targets);
        var names = infos.ToDictionary(kv => kv.Key, kv => kv.Value.DisplayName, StringComparer.OrdinalIgnoreCase);
        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targets[0].Key] = new ServerHealthRecord
            {
                ServerKey = targets[0].Key, Healthy = true, LatencyMs = 180,
                TestedAtUtc = now.AddMinutes(-5),
            },
            [targets[1].Key] = new ServerHealthRecord
            {
                ServerKey = targets[1].Key, Healthy = true, LatencyMs = 90,
                TestedAtUtc = now.AddMinutes(-5),
            },
            [targets[2].Key] = new ServerHealthRecord
            {
                ServerKey = targets[2].Key, Healthy = true, LatencyMs = 400,
                TestedAtUtc = now.AddMinutes(-5),
            },
            [targets[3].Key] = new ServerHealthRecord
            {
                ServerKey = targets[3].Key, Healthy = false, LatencyMs = 0,
                TestedAtUtc = now.AddMinutes(-5), Error = "PC-6003: failed",
            },
        };
        return (targets, names, infos, records);
    }

    private static bool BrushHasColor(object? brush, object? resource)
    {
        return brush is System.Windows.Media.SolidColorBrush b &&
               resource is System.Windows.Media.SolidColorBrush r &&
               b.Color == r.Color;
    }

    private static System.Windows.Rect BoundsInWindow(System.Windows.FrameworkElement element, System.Windows.Window window)
    {
        return element.TransformToAncestor(window)
            .TransformBounds(new System.Windows.Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }

    private static bool IsInsideCard(System.Windows.DependencyObject? element, System.Windows.DependencyObject card)
    {
        var current = element;
        while (current is not null)
        {
            if (ReferenceEquals(current, card)) return true;
            current = System.Windows.Media.VisualTreeHelper.GetParent(current)
                ?? System.Windows.LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private static void TestServerCard()
    {
        var now = DateTimeOffset.UtcNow;
        var targetA = MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.1", "Server-1");
        var targetB = MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "10.0.0.3", "Server-3");
        var targetC = MakeServerPanelTarget("tr_so", "TR Istanbul Streaming Optimized", "TR", "10.0.0.5", "Server-5");
        var targets = new List<ServerTarget> { targetA, targetB, targetC };
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = "United States - Los Angeles 1",
            [targetB.Key] = "Netherlands - Amsterdam 1",
            [targetC.Key] = "Turkey - Istanbul 1 - Stream+",
        };
        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = new ServerHealthRecord { ServerKey = targetA.Key, Healthy = true, LatencyMs = 180, TestedAtUtc = now },
            [targetB.Key] = new ServerHealthRecord { ServerKey = targetB.Key, Healthy = true, LatencyMs = 90, TestedAtUtc = now },
            [targetC.Key] = new ServerHealthRecord { ServerKey = targetC.Key, Healthy = true, LatencyMs = 300, TestedAtUtc = now },
        };
        var settings = new UiSettings
        {
            LastServerRegion = "us_california",
            LastServerIp = "10.0.0.1",
            LastServerCn = "Server-1",
        };
        bool HeaderIs((string Title, StatusTone Tone) header, string title, StatusTone tone) =>
            header.Title == title && header.Tone == tone;
        Check(HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Connected, true), "متصل به", StatusTone.Success) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Connecting, true), "در حال اتصال به", StatusTone.Accent) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Reconnecting, true), "اتصال مجدد به", StatusTone.Accent) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Disconnected, true), "آخرین سرور", StatusTone.Muted) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Error, true), "اتصال ناموفق به", StatusTone.Error) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Disconnecting, true), "متصل به", StatusTone.Success) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Disconnected, false), "سروری انتخاب نشده", StatusTone.Muted) &&
              HeaderIs(MiniHomeCardsService.ServerCardHeader(MiniConnectionState.Connected, false), "سروری انتخاب نشده", StatusTone.Muted),
            "server card header titles and tones cover every connection state and the no-server state");

        var quick = MiniHomeService.SelectQuickTarget(targets, records, settings, names);
        var disconnectedSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Disconnected, new QuickStatus(), targets, records, settings, names);
        Check(quick.Available && quick.RegionId == targetA.RegionId && quick.DisplayName == names[targetA.Key] &&
              quick.Source == "last" &&
              disconnectedSelection.Target?.Key == targetA.Key &&
              disconnectedSelection.Title == "آخرین سرور" && disconnectedSelection.TitleTone == StatusTone.Muted &&
              disconnectedSelection.DisplayName == names[targetA.Key],
            "server card follows the last connected server (Power server) when disconnected");
        var fastestQuick = MiniHomeService.SelectQuickTarget(targets, records, new UiSettings(), names);
        var fastestSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Disconnected, new QuickStatus(), targets, records, new UiSettings(), names);
        Check(fastestQuick.Available && fastestQuick.RegionId == targetB.RegionId &&
              fastestQuick.Source == "fastest" && fastestSelection.Target?.Key == targetB.Key,
            "server card follows the fastest healthy server when no last server is saved");
        var connectedSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Connected,
            new QuickStatus { Connected = true, Region = targetA.RegionId, ServerIp = targetA.Server.Ip, ServerCn = targetA.Server.Cn },
            targets, records, settings, names);
        Check(connectedSelection.Target?.Key == targetA.Key &&
              connectedSelection.Title == "متصل به" && connectedSelection.TitleTone == StatusTone.Success,
            "server card follows the connected server while connected even when quick target differs");
        var connectingSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Connecting, new QuickStatus(), targets, records, settings, names,
            lastAttempt: null, previous: null, connectingRegion: targetA.RegionId, connectingIp: targetA.Server.Ip);
        Check(connectingSelection.Target?.Key == targetA.Key &&
              connectingSelection.Title == "در حال اتصال به" && connectingSelection.TitleTone == StatusTone.Accent,
            "server card shows the server being connected to");
        var reconnectingSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Reconnecting, new QuickStatus(), targets, records, settings, names,
            lastAttempt: targetA, previous: null, connectingRegion: targetC.RegionId, connectingIp: targetC.Server.Ip);
        Check(reconnectingSelection.Target?.Key == targetC.Key &&
              reconnectingSelection.Title == "اتصال مجدد به" && reconnectingSelection.TitleTone == StatusTone.Accent,
            "server card shows the reconnect target");
        var errorSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Error, new QuickStatus(), targets, records, settings, names, lastAttempt: targetA);
        Check(errorSelection.Target?.Key == targetA.Key &&
              errorSelection.Title == "اتصال ناموفق به" && errorSelection.TitleTone == StatusTone.Error,
            "server card shows the failed attempt server in error state");
        var errorQuickSelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Error, new QuickStatus(), targets, records, new UiSettings(), names);
        Check(errorQuickSelection.Target?.Key == targetB.Key &&
              errorQuickSelection.Title == "اتصال ناموفق به",
            "server card falls back to the quick target when no failed attempt server is known");
        var emptySelection = MiniHomeService.SelectServerCard(
            MiniConnectionState.Disconnected, new QuickStatus(), Array.Empty<ServerTarget>(), null, new UiSettings(), null);
        Check(emptySelection.Target is null && emptySelection.DisplayName == "" &&
              emptySelection.Title == "سروری انتخاب نشده" && emptySelection.TitleTone == StatusTone.Muted,
            "server card shows the no-server title when no server is available");
        var powerDisconnected = MiniHomeService.SelectPowerTarget(MiniConnectionState.Disconnected, quick, targetA);
        var powerErrorLast = MiniHomeService.SelectPowerTarget(MiniConnectionState.Error, quick, targetA);
        var powerErrorQuick = MiniHomeService.SelectPowerTarget(MiniConnectionState.Error, quick, null);
        Check(powerDisconnected == (targetA.RegionId, targetA.Server.Ip) &&
              powerErrorLast == (targetA.RegionId, targetA.Server.Ip) &&
              powerErrorQuick == (targetA.RegionId, targetA.Server.Ip) &&
              MiniHomeService.SelectPowerTarget(MiniConnectionState.Disconnected, null, null) == ("", ""),
            "Power target helper matches the card server for disconnected, retry and quick states");
        var built = MiniHomeCardsService.BuildSelected(
            targetA, names[targetA.Key], records, now, settings, "متصل به", StatusTone.Success);
        Check(built.Available && built.Title == "متصل به" && built.TitleTone == StatusTone.Success &&
              built.RegionId == targetA.RegionId && built.ServerIp == targetA.Server.Ip &&
              built.ServerCn == targetA.Server.Cn && built.IsStreamPlus == false,
            "selected card model carries title, tone and target identity fields");
        var builtMissing = MiniHomeCardsService.BuildSelected(null, "", records, now, settings, "سروری انتخاب نشده", StatusTone.Muted);
        Check(!builtMissing.Available && builtMissing.Title == "سروری انتخاب نشده" &&
              builtMissing.TitleTone == StatusTone.Muted,
            "selected card model keeps the no-server title when target is missing");

        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.WindowSize = "standard";
            baseSettings.Favorites = new List<string>();
            baseSettings.RecentServers = new List<string>();
            baseSettings.SearchText = "";
            baseSettings.FavoritesOnly = false;
            baseSettings.SelectedCountryCode = "";
            SettingsStore.Save(baseSettings);

            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();

            var card = window.FindName("SelectedCard") as System.Windows.Controls.Border;
            var titleText = window.FindName("ServerCardTitleText") as System.Windows.Controls.TextBlock;
            var statusDot = window.FindName("ServerCardStatusDot") as System.Windows.Controls.Border;
            var flag = window.FindName("ServerCardFlag") as FlagIcon;
            var nameText = window.FindName("ServerCardNameText") as System.Windows.Controls.TextBlock;
            var streamBadge = window.FindName("ServerCardStreamBadge") as System.Windows.Controls.Border;
            var pingText = window.FindName("ServerCardPingText") as System.Windows.Controls.TextBlock;
            var serverRow = window.FindName("ServerCardServerRow") as System.Windows.Controls.Grid;
            var actionsRow = window.FindName("ServerCardActionsRow") as System.Windows.Controls.Grid;
            var allServersButton = window.FindName("ServerCardAllServersButton") as System.Windows.Controls.Button;
            var favoriteButton = window.FindName("ServerCardFavoriteButton") as System.Windows.Controls.Button;
            var speedButton = window.FindName("ServerCardSpeedButton") as System.Windows.Controls.Button;
            var separator = window.FindName("ServerCardSeparator") as System.Windows.Controls.Border;
            var ipRow = window.FindName("ServerCardIpRow") as System.Windows.Controls.Grid;
            var ipLabel = window.FindName("ServerCardIpLabel") as System.Windows.Controls.TextBlock;
            var vpnLabel = window.FindName("ServerCardVpnIpLabel") as System.Windows.Controls.TextBlock;
            var ipValue = window.FindName("ServerCardIpValue") as System.Windows.Controls.TextBlock;
            var vpnValue = window.FindName("ServerCardVpnIpValue") as System.Windows.Controls.TextBlock;
            var serverText = window.FindName("ServerText") as System.Windows.Controls.TextBlock;
            var statusText = window.FindName("StatusText") as System.Windows.Controls.TextBlock;
            var timerText = window.FindName("TimerText") as System.Windows.Controls.TextBlock;
            var mutedBrush = window.FindResource("UiMutedBrush");
            var successBrush = window.FindResource("UiSuccessBrush");
            var warningBrush = window.FindResource("UiWarningBrush");
            var errorBrush = window.FindResource("UiErrorBrush");
            Check(card is not null && titleText is not null && statusDot is not null && flag is not null &&
                  nameText is not null && streamBadge is not null && pingText is not null &&
                  serverRow is not null && actionsRow is not null && allServersButton is not null &&
                  favoriteButton is not null && speedButton is not null && separator is not null &&
                  ipRow is not null && ipLabel is not null && vpnLabel is not null &&
                  ipValue is not null && vpnValue is not null && serverText is not null &&
                  statusText is not null && timerText is not null &&
                  new System.Windows.DependencyObject?[]
                  {
                      titleText, statusDot, flag, nameText, streamBadge, pingText, serverRow, actionsRow,
                      allServersButton, favoriteButton, speedButton, separator, ipRow, ipLabel, vpnLabel,
                      ipValue, vpnValue,
                  }.All(e => IsInsideCard(e, card!)) &&
                  window.FindName("IpCard") is null &&
                  !FindVisualChildren<System.Windows.Controls.Button>(card!)
                      .Any(b => (b.Content?.ToString() ?? "") == "جزئیات"),
                "server card contains the merged server and IP layout without the old IpCard or details button");

            // No server state.
            window.SetTestTargetsForCard(Array.Empty<ServerTarget>(), null, null);
            window.SetTestState(null);
            var emptySnapshot = new TrayUiSnapshot(new QuickStatus(), false, false, false, false, false, 0, "", "", false);
            var unavailableQuick = new MiniQuickTarget(false, "", "", "", "سروری پیدا نشد.", "none");
            window.SetTestView(emptySnapshot, unavailableQuick, loggedIn: true, publicIp: "");
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.SelectedServer.Title == "سروری انتخاب نشده" &&
                  !window.ViewModel.SelectedServerAvailable &&
                  titleText is not null && titleText.Text == "سروری انتخاب نشده" &&
                  statusDot is not null && BrushHasColor(statusDot.Background, mutedBrush) &&
                  allServersButton is not null && allServersButton.Visibility == System.Windows.Visibility.Visible &&
                  allServersButton.IsEnabled &&
                  favoriteButton is not null && !favoriteButton.IsEnabled &&
                  nameText is not null && serverRow is not null && serverRow.Visibility == System.Windows.Visibility.Collapsed,
                "server card no-server state shows the title, colored dot, all-servers button and hides the server row");

            // Disconnected state follows the quick target and shows cached public IP.
            window.SetTestTargetsForCard(targets, names, records);
            window.SetTestState(new PiaState { BaselinePublicIp = "172.16.0.10", ExitPublicIp = "147.90.21.111" });
            var disconnectedSnapshot = new TrayUiSnapshot(new QuickStatus(), false, false, false, false, false, 0, "", "", false);
            window.SetTestView(disconnectedSnapshot,
                new MiniQuickTarget(true, names[targetB.Key], targetB.RegionId, targetB.Server.Ip, "", "fastest"),
                loggedIn: true, publicIp: "198.51.100.7");
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.State == MiniConnectionState.Disconnected &&
                  window.ServerCardTargetForTest?.Key == targetB.Key &&
                  window.ViewModel.SelectedServer.Title == "آخرین سرور" &&
                  window.ViewModel.SelectedServer.Name == MainLogic.Ltr(names[targetB.Key]) &&
                  titleText is not null && titleText.Text == "آخرین سرور" &&
                  nameText is not null && nameText.Text == MainLogic.Ltr(names[targetB.Key]) &&
                  pingText is not null && pingText.Text == MainLogic.Ltr("90 ms") &&
                  statusDot is not null && BrushHasColor(statusDot.Background, mutedBrush) &&
                  window.ViewModel.PublicIpText == MainLogic.Ltr("198.51.100.7") &&
                  window.ViewModel.VpnIpText == "—" &&
                  ipValue is not null && ipValue.Text == MainLogic.Ltr("198.51.100.7") &&
                  vpnValue is not null && vpnValue.Text == "—",
                "server card disconnected state shows the last/quick server, muted title dot and current public IP without old state IP");

            // Clicking a row while disconnected must not change the card.
            window.ServerPanel.SelectTarget(targetA.Key);
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ServerPanel.SelectedTargetKey == targetA.Key &&
                  window.ServerCardTargetForTest?.Key == targetB.Key &&
                  nameText is not null && nameText.Text == MainLogic.Ltr(names[targetB.Key]) &&
                  titleText is not null && titleText.Text == "آخرین سرور",
                "selecting a server row while disconnected does not change the server card");

            // Connected state follows the connected server and state IP values.
            var connectedSnapshot = new TrayUiSnapshot(
                new QuickStatus
                {
                    Connected = true,
                    Region = targetC.RegionId,
                    ServerIp = targetC.Server.Ip,
                    ServerCn = targetC.Server.Cn,
                    StartedAtUtc = now.AddMinutes(-5),
                },
                false, false, false, false, false, 0, "", "", false);
            window.SetTestState(new PiaState { BaselinePublicIp = "172.16.0.10", ExitPublicIp = "147.90.21.111" });
            window.SetTestView(connectedSnapshot,
                new MiniQuickTarget(true, names[targetB.Key], targetB.RegionId, targetB.Server.Ip, "", "fastest"),
                loggedIn: true, publicIp: "198.51.100.7");
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.State == MiniConnectionState.Connected &&
                  window.ServerCardTargetForTest?.Key == targetC.Key &&
                  window.ViewModel.SelectedServer.Title == "متصل به" &&
                  window.ViewModel.SelectedServer.Name == MainLogic.Ltr("Turkey - Istanbul 1") &&
                  window.ViewModel.SelectedServer.IsStreamPlus &&
                  titleText is not null && titleText.Text == "متصل به" &&
                  statusDot is not null && BrushHasColor(statusDot.Background, successBrush) &&
                  window.ViewModel.PublicIpText == MainLogic.Ltr("172.16.0.10") &&
                  window.ViewModel.VpnIpText == MainLogic.Ltr("147.90.21.111") &&
                  window.LastAttemptTargetForTest is null,
                "server card connected state shows the connected server, success dot and baseline/exit IP from state");

            // Disconnect transition keeps the last public IP visible and requests a fresh query.
            window.SetTestState(null);
            window.SetTestView(new TrayUiSnapshot(new QuickStatus(), false, false, false, false, false, 0, "", "", false),
                new MiniQuickTarget(true, names[targetB.Key], targetB.RegionId, targetB.Server.Ip, "", "fastest"),
                loggedIn: true);
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.State == MiniConnectionState.Disconnected &&
                  window.ViewModel.PublicIpText == MainLogic.Ltr("198.51.100.7") &&
                  window.ViewModel.VpnIpText == "—" &&
                  window.PublicIpRefreshPendingForTest,
                "server card disconnect transition keeps the last public IP and requests a fresh query instead of showing a dash");
            window.SetTestState(new PiaState { BaselinePublicIp = "172.16.0.10", ExitPublicIp = "147.90.21.111" });
            window.SetTestView(connectedSnapshot,
                new MiniQuickTarget(true, names[targetB.Key], targetB.RegionId, targetB.Server.Ip, "", "fastest"),
                loggedIn: true, publicIp: "198.51.100.7");
            window.RefreshForTest();
            window.UpdateLayout();

            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var cardRect = card is not null ? BoundsInWindow(card, window) : default;
            var titleRect = titleText is not null ? BoundsInWindow(titleText, window) : default;
            var dotRect = statusDot is not null ? BoundsInWindow(statusDot, window) : default;
            var rowRect = serverRow is not null ? BoundsInWindow(serverRow, window) : default;
            var flagRect = flag is not null ? BoundsInWindow(flag, window) : default;
            var nameRect = nameText is not null ? BoundsInWindow(nameText, window) : default;
            var pingRect = pingText is not null ? BoundsInWindow(pingText, window) : default;
            var actionsRect = actionsRow is not null ? BoundsInWindow(actionsRow, window) : default;
            var allRect = allServersButton is not null ? BoundsInWindow(allServersButton, window) : default;
            var favRect = favoriteButton is not null ? BoundsInWindow(favoriteButton, window) : default;
            var speedRect = speedButton is not null ? BoundsInWindow(speedButton, window) : default;
            var sepRect = separator is not null ? BoundsInWindow(separator, window) : default;
            var ipRect = ipRow is not null ? BoundsInWindow(ipRow, window) : default;
            var ipValueRect = ipValue is not null ? BoundsInWindow(ipValue, window) : default;
            var vpnValueRect = vpnValue is not null ? BoundsInWindow(vpnValue, window) : default;
            double cardMidX = cardRect.Left + cardRect.Width / 2;
            var streamTexts = card is null
                ? new List<System.Windows.Controls.TextBlock>()
                : FindVisualChildren<System.Windows.Controls.TextBlock>(card)
                    .Where(t => t.Text == window.ViewModel.StreamPlusText &&
                                t.Visibility == System.Windows.Visibility.Visible)
                    .ToList();
            Check(cardRect.Width > 300 && titleRect.Width > 0 &&
                  Math.Abs((cardRect.Right - 8) - titleRect.Right) <= 3 &&
                  titleRect.Left + titleRect.Width / 2 > cardMidX &&
                  titleRect.Top < rowRect.Top &&
                  statusDot is not null && Math.Abs(statusDot.ActualWidth - 8) <= 0.01 &&
                  Math.Abs(statusDot.ActualHeight - 8) <= 0.01 &&
                  Math.Abs((dotRect.Top + dotRect.Height / 2) - (titleRect.Top + titleRect.Height / 2)) <= 2 &&
                  dotRect.Left < titleRect.Left &&
                  flag is not null && Math.Abs(flag.ActualWidth - 36) <= 0.5 && Math.Abs(flag.ActualHeight - 27) <= 0.5 &&
                  flagRect.Left > nameRect.Left && nameRect.Left >= pingRect.Right - 0.5 &&
                  pingRect.Left + pingRect.Width / 2 < cardMidX &&
                  streamBadge is not null && streamBadge.Visibility == System.Windows.Visibility.Visible &&
                  streamTexts.Count == 1,
                "server card rendered layout places the title and dot at the right, flag/name right of ping and one Stream+ badge");
            Check(allRect.Width > 0 && favRect.Width > 0 && speedRect.Width > 0 &&
                  allRect.Left > favRect.Right && allRect.Left > speedRect.Right &&
                  allRect.Left + allRect.Width / 2 > cardMidX &&
                  favRect.Left + favRect.Width / 2 < cardMidX &&
                  speedRect.Left + speedRect.Width / 2 < cardMidX &&
                  allRect.Top >= rowRect.Bottom - 0.5 &&
                  favRect.Top >= pingRect.Bottom - 0.5 && speedRect.Top >= pingRect.Bottom - 0.5 &&
                  actionsRect.Bottom <= sepRect.Top + 0.5 &&
                  Math.Abs(separator!.ActualHeight - 1) <= 0.5 &&
                  sepRect.Bottom <= ipRect.Top + 0.5,
                "server card rendered actions place all-servers right, favorite and speed left below ping, and the separator above IP");
            Check(ipLabel is not null && vpnLabel is not null && ipValue is not null && vpnValue is not null &&
                  ReferenceEquals(ipLabel.Style, vpnLabel.Style) &&
                  ReferenceEquals(ipValue.Style, vpnValue.Style) &&
                  ipValue.FontSize == 13 && vpnValue.FontSize == 13 &&
                  ipValue.FontWeight == System.Windows.FontWeights.SemiBold &&
                  vpnValue.FontWeight == System.Windows.FontWeights.SemiBold &&
                  ipValue.FlowDirection == System.Windows.FlowDirection.LeftToRight &&
                  vpnValue.FlowDirection == System.Windows.FlowDirection.LeftToRight &&
                  ipValueRect.Left + ipValueRect.Width / 2 > cardMidX &&
                  vpnValueRect.Left + vpnValueRect.Width / 2 < cardMidX,
                "server card IP row keeps IP and VPN IP labels/values in the same style and sides as the old IP card");

            // Connected actions row click does not change card; hero server name is hidden while cards show the server card.
            window.ServerPanel.SelectTarget(targetB.Key);
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ServerPanel.SelectedTargetKey == targetB.Key &&
                  window.ServerCardTargetForTest?.Key == targetC.Key &&
                  window.ViewModel.SelectedServer.Title == "متصل به" &&
                  titleText is not null && titleText.Text == "متصل به" &&
                  nameText is not null && nameText.Text == MainLogic.Ltr("Turkey - Istanbul 1"),
                "selecting a server row while connected does not change the server card");
            Check(!window.ViewModel.ShowHeroServerName &&
                  serverText is not null && serverText.Visibility == System.Windows.Visibility.Collapsed &&
                  statusText is not null && statusText.Visibility == System.Windows.Visibility.Visible &&
                  timerText is not null && timerText.Visibility == System.Windows.Visibility.Visible,
                "hero shows only status and timer while the cards server card is visible");
            window.SettingsPanel.SetCardVisible("server", false);
            window.UpdateLayout();
            Check(window.ViewModel.ShowHeroServerName && card is not null &&
                  card.Visibility == System.Windows.Visibility.Collapsed &&
                  serverText is not null && serverText.Visibility == System.Windows.Visibility.Visible,
                "hero shows the server name when the server card is hidden in layout settings");
            window.SettingsPanel.SetCardVisible("server", true);
            window.UpdateLayout();
            Check(!window.ViewModel.ShowHeroServerName &&
                  serverText is not null && serverText.Visibility == System.Windows.Visibility.Collapsed,
                "hero hides the server name again when the server card is restored");
            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            Check(!window.ViewModel.ShowCards && window.ViewModel.ShowHeroServerName &&
                  serverText is not null && serverText.Visibility == System.Windows.Visibility.Visible,
                "hero shows the server name when cards are closed");
            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();

            // Connecting, reconnecting and error states rendered on the card.
            var connectingSnapshot = new TrayUiSnapshot(
                new QuickStatus(), false, true, true, false, false, 0, "", names[targetA.Key], false,
                targetA.RegionId, targetA.Server.Ip);
            window.SetTestView(connectingSnapshot,
                new MiniQuickTarget(true, names[targetB.Key], targetB.RegionId, targetB.Server.Ip, "", "fastest"),
                loggedIn: true, publicIp: "198.51.100.7");
            window.SetTestLastAttempt(targetB);
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.State == MiniConnectionState.Connecting &&
                  window.ViewModel.SelectedServer.Title == "در حال اتصال به" &&
                  titleText is not null && titleText.Text == "در حال اتصال به" &&
                  statusDot is not null && BrushHasColor(statusDot.Background, warningBrush) &&
                  nameText is not null && nameText.Text == MainLogic.Ltr(names[targetA.Key]) &&
                  window.ServerCardTargetForTest?.Key == targetA.Key,
                "server card connecting state follows the connecting target with accent title dot");
            var reconnectingSnapshot = new TrayUiSnapshot(
                new QuickStatus(), false, true, true, true, false, 0, "", names[targetA.Key], false,
                targetA.RegionId, targetA.Server.Ip);
            window.SetTestView(reconnectingSnapshot, null, loggedIn: true, publicIp: "198.51.100.7");
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.State == MiniConnectionState.Reconnecting &&
                  window.ViewModel.SelectedServer.Title == "اتصال مجدد به" &&
                  titleText is not null && titleText.Text == "اتصال مجدد به" &&
                  statusDot is not null && BrushHasColor(statusDot.Background, warningBrush) &&
                  window.ServerCardTargetForTest?.Key == targetA.Key,
                "server card reconnecting state shows the reconnect target with accent title dot");
            var errorSnapshot = new TrayUiSnapshot(
                new QuickStatus(), false, false, false, false, false, 1, "PC-3006: timeout", "", false);
            window.SetTestView(errorSnapshot, null, loggedIn: true, publicIp: "198.51.100.7");
            window.SetTestLastAttempt(targetA);
            window.RefreshForTest();
            window.UpdateLayout();
            Check(window.ViewModel.State == MiniConnectionState.Error &&
                  window.ViewModel.SelectedServer.Title == "اتصال ناموفق به" &&
                  titleText is not null && titleText.Text == "اتصال ناموفق به" &&
                  statusDot is not null && BrushHasColor(statusDot.Background, errorBrush) &&
                  nameText is not null && nameText.Text == MainLogic.Ltr(names[targetA.Key]) &&
                  window.ServerCardTargetForTest?.Key == targetA.Key,
                "server card error state shows the failed attempt server with error title dot");
        }
        catch (Exception ex)
        {
            Check(false, "server card test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestIpCardValues()
    {
        var distinct = MiniHomeCardsService.SelectIpAddresses(new PiaState
        {
            BaselinePublicIp = "172.16.0.10",
            ExitPublicIp = "147.90.21.111",
        }, connected: true, currentPublicIp: "198.51.100.7");
        Check(distinct.PublicIp == "172.16.0.10" && distinct.VpnIp == "147.90.21.111",
            "server card shows baseline public IP and VPN exit IP from state while connected");
        var same = MiniHomeCardsService.SelectIpAddresses(new PiaState
        {
            BaselinePublicIp = "147.90.21.111",
            ExitPublicIp = "147.90.21.111",
        }, connected: true, currentPublicIp: "198.51.100.7");
        Check(same.PublicIp == "147.90.21.111" && same.VpnIp == "",
            "server card never shows the same address for both IP and VPN IP");
        var baselineOnly = MiniHomeCardsService.SelectIpAddresses(new PiaState
        {
            BaselinePublicIp = " 172.16.0.10 ",
            ExitPublicIp = "",
        }, connected: true, currentPublicIp: "");
        Check(baselineOnly.PublicIp == "172.16.0.10" && baselineOnly.VpnIp == "",
            "server card trims baseline and leaves unknown VPN IP empty");
        var exitOnly = MiniHomeCardsService.SelectIpAddresses(new PiaState
        {
            BaselinePublicIp = "",
            ExitPublicIp = " 147.90.21.111 ",
        }, connected: true, currentPublicIp: "");
        Check(exitOnly.PublicIp == "" && exitOnly.VpnIp == "147.90.21.111",
            "server card leaves an unknown baseline IP empty");
        var none = MiniHomeCardsService.SelectIpAddresses(null, connected: true, currentPublicIp: "198.51.100.7");
        Check(none.PublicIp == "" && none.VpnIp == "",
            "server card connected without state shows unknown addresses even when a public query exists");
        var disconnected = MiniHomeCardsService.SelectIpAddresses(new PiaState
        {
            BaselinePublicIp = "172.16.0.10",
            ExitPublicIp = "147.90.21.111",
        }, connected: false, currentPublicIp: " 198.51.100.7 ");
        Check(disconnected.PublicIp == "198.51.100.7" && disconnected.VpnIp == "",
            "server card disconnected shows the current public IP query and hides VPN IP instead of old state values");
        var disconnectedNoQuery = MiniHomeCardsService.SelectIpAddresses(new PiaState
        {
            BaselinePublicIp = "172.16.0.10",
            ExitPublicIp = "147.90.21.111",
        }, connected: false, currentPublicIp: "   ");
        Check(disconnectedNoQuery.PublicIp == "" && disconnectedNoQuery.VpnIp == "",
            "server card disconnected never falls back to old baseline or tunnel IP");
        var vm = new MiniHomeViewModel("0.9.8");
        var selected = new MiniSelectedServer(false, "", "", "—", StatusTone.Muted, false, false, "");
        vm.UpdateCards(new MiniCardsUpdate(selected, Array.Empty<MiniServerTile>(), Array.Empty<MiniServerTile>(),
            "172.16.0.10", true, 0, 0, 0, 0, Array.Empty<double>(), false, false, "", "147.90.21.111"));
        Check(vm.PublicIpText == MainLogic.Ltr("172.16.0.10") && vm.VpnIpText == MainLogic.Ltr("147.90.21.111"),
            "server card view model binds IP and VPN IP separately");
        vm.UpdateCards(new MiniCardsUpdate(selected, Array.Empty<MiniServerTile>(), Array.Empty<MiniServerTile>(),
            "198.51.100.7", false, 0, 0, 0, 0, Array.Empty<double>(), false, false, "", ""));
        Check(vm.PublicIpText == MainLogic.Ltr("198.51.100.7") && vm.VpnIpText == "—",
            "server card view model shows the disconnected public IP and VPN IP dash");
        vm.UpdateCards(new MiniCardsUpdate(selected, Array.Empty<MiniServerTile>(), Array.Empty<MiniServerTile>(),
            "", false, 0, 0, 0, 0, Array.Empty<double>(), false, false, "", ""));
        Check(vm.PublicIpText == "—" && vm.VpnIpText == "—",
            "server card view model shows dash when values are unknown");
    }

    private static void TestServerPanel()
    {
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var sample = BuildServerPanelSample(now);
        var targets = sample.Targets;
        var names = sample.Names;
        var infos = sample.Infos;
        var records = sample.Records;
        var us1 = targets[0];
        var us2 = targets[1];
        var nl1 = targets[2];
        var de1 = targets[3];
        var trStream = targets[4];

        var emptyFav = Array.Empty<string>();
        var noRecent = Array.Empty<string>();
        Check(ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.All, false, false, false, false,
                emptyFav, noRecent, records, now).Count == 5,
            "ServerPanelService keeps every server with no filters");
        Check(ServerPanelService.FilterTargets(
                targets, "Amsterdam", null, ServerPanelStatusFilter.All, false, false, false, false,
                emptyFav, noRecent, records, now).Single().Key == nl1.Key &&
              ServerPanelService.FilterTargets(
                targets, "10.0.0.4", null, ServerPanelStatusFilter.All, false, false, false, false,
                emptyFav, noRecent, records, now).Single().Key == de1.Key &&
              ServerPanelService.FilterTargets(
                targets, MainLogic.CountryDisplayName("DE"), null, ServerPanelStatusFilter.All, false, false, false, false,
                emptyFav, noRecent, records, now).Single().Key == de1.Key,
            "ServerPanelService search matches city, IP and Persian country");
        Check(ServerPanelService.FilterTargets(
                targets, null, "NL", ServerPanelStatusFilter.All, false, false, false, false,
                emptyFav, noRecent, records, now).Single().Key == nl1.Key &&
              ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.Healthy, false, false, false, false,
                emptyFav, noRecent, records, now).Count == 3 &&
              ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.Failed, false, false, false, false,
                emptyFav, noRecent, records, now).Single().Key == de1.Key &&
              ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.Untested, false, false, false, false,
                emptyFav, noRecent, records, now).Single().Key == trStream.Key,
            "ServerPanelService country and status filters");
        Check(ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.All, true, false, false, false,
                new[] { MainLogic.FavoriteKey(us1) }, noRecent, records, now).Single().Key == us1.Key &&
              ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.All, false, true, false, false,
                emptyFav, noRecent, records, now).Select(t => t.Key).OrderBy(k => k).SequenceEqual(
                    new[] { us1.Key, us2.Key }.OrderBy(k => k)) &&
              ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.All, false, false, true, false,
                emptyFav, noRecent, records, now).Single().Key == trStream.Key &&
              ServerPanelService.FilterTargets(
                targets, null, null, ServerPanelStatusFilter.All, false, false, false, true,
                emptyFav, new[] { MainLogic.FavoriteKey(nl1) }, records, now).Single().Key == nl1.Key,
            "ServerPanelService favorite, fast, stream and recent filters");

        var sortedName = ServerPanelService.SortTargets(
            targets, records, infos, names, ServerPanelSortMode.Name, false, false, now);
        Check(sortedName.Select(t => t.Key).SequenceEqual(new[] { de1.Key, nl1.Key, trStream.Key, us1.Key, us2.Key }),
            "ServerPanelService name sort orders by English country alphabetically");
        var sortedNameDesc = ServerPanelService.SortTargets(
            targets, records, infos, names, ServerPanelSortMode.Name, true, false, now);
        Check(sortedNameDesc.Select(t => t.Key).SequenceEqual(new[] { us2.Key, us1.Key, trStream.Key, nl1.Key, de1.Key }),
            "ServerPanelService name sort supports descending");
        var numericA = MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.11", "A");
        var numericB = MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.12", "B");
        var numericInfos = new Dictionary<string, ServerNaming.NameInfo>(StringComparer.OrdinalIgnoreCase)
        {
            [numericA.Key] = new("United States", "Los Angeles", 2, false, "United States - Los Angeles 2", "city|US|los angeles"),
            [numericB.Key] = new("United States", "Los Angeles", 10, false, "United States - Los Angeles 10", "city|US|los angeles"),
        };
        var numericNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [numericA.Key] = "United States - Los Angeles 2",
            [numericB.Key] = "United States - Los Angeles 10",
        };
        var numericOrder = ServerPanelService.SortTargets(
            new[] { numericB, numericA }, null, numericInfos, numericNames, ServerPanelSortMode.Name, false, false, now);
        Check(numericOrder[0].Key == numericA.Key && numericOrder[1].Key == numericB.Key,
            "ServerPanelService name sort uses numeric server numbers");

        var latencyAsc = ServerPanelService.SortTargets(
            targets, records, infos, names, ServerPanelSortMode.Latency, false, false, now);
        Check(latencyAsc.Select(t => t.Key).Take(3).SequenceEqual(new[] { us2.Key, us1.Key, nl1.Key }) &&
              latencyAsc[3].Key == de1.Key && latencyAsc[4].Key == trStream.Key,
            "ServerPanelService latency sort puts healthy low latency first and untested/failed alphabetically last");
        var latencyDesc = ServerPanelService.SortTargets(
            targets, records, infos, names, ServerPanelSortMode.Latency, true, false, now);
        Check(latencyDesc.Select(t => t.Key).Take(3).SequenceEqual(new[] { nl1.Key, us1.Key, us2.Key }) &&
              latencyDesc[3].Key == de1.Key && latencyDesc[4].Key == trStream.Key,
            "ServerPanelService latency sort descending keeps untested and failed at the end");

        var speedRecords = new Dictionary<string, ServerHealthRecord>(records, StringComparer.OrdinalIgnoreCase);
        speedRecords[us1.Key] = new ServerHealthRecord { ServerKey = us1.Key, Healthy = true, LatencyMs = 180, DownloadMbps = 20, TestedAtUtc = now.AddMinutes(-5) };
        speedRecords[us2.Key] = new ServerHealthRecord { ServerKey = us2.Key, Healthy = true, LatencyMs = 90, DownloadMbps = 50, TestedAtUtc = now.AddMinutes(-5) };
        var speedAsc = ServerPanelService.SortTargets(
            targets, speedRecords, infos, names, ServerPanelSortMode.Speed, false, false, now);
        Check(speedAsc.Take(2).Select(t => t.Key).SequenceEqual(new[] { us1.Key, us2.Key }) &&
              speedAsc[2].Key == de1.Key && speedAsc[3].Key == nl1.Key && speedAsc[4].Key == trStream.Key,
            "ServerPanelService speed sort ascending keeps untested servers alphabetical");
        var speedDesc = ServerPanelService.SortTargets(
            targets, speedRecords, infos, names, ServerPanelSortMode.Speed, true, false, now);
        Check(speedDesc.Take(2).Select(t => t.Key).SequenceEqual(new[] { us2.Key, us1.Key }) &&
              speedDesc[2].Key == de1.Key,
            "ServerPanelService speed sort descending lists fastest first");
        Check(!ServerPanelService.DefaultSortDescending(ServerPanelSortMode.Name) &&
              !ServerPanelService.DefaultSortDescending(ServerPanelSortMode.Latency) &&
              ServerPanelService.DefaultSortDescending(ServerPanelSortMode.Speed),
            "ServerPanelService default sort direction matches the design");
        Check(ServerPanelService.BuildSortHeader("سرور", false, false) == "سرور" &&
              ServerPanelService.BuildSortHeader("سرور", true, false).Contains("↑") &&
              ServerPanelService.BuildSortHeader("Mbps", true, true).Contains("↓"),
            "ServerPanelService sort headers show the direction arrow only when active");

        var manyTargets = new List<ServerTarget>();
        var manyRecords = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i <= 25; i++)
        {
            var item = MakeServerPanelTarget("us_california", "US California", "US", "10.1.0." + i, "T-" + i);
            manyTargets.Add(item);
            manyRecords[item.Key] = new ServerHealthRecord { ServerKey = item.Key, Healthy = true, LatencyMs = i, TestedAtUtc = now.AddMinutes(-5) };
        }
        var untestedMany = MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "10.1.0.99", "T-99");
        manyTargets.Add(untestedMany);
        var manyInfos = ServerNaming.Describe(manyTargets);
        var top20 = ServerPanelService.SortTargets(
            manyTargets, manyRecords, manyInfos, null, ServerPanelSortMode.Name, false, true, now);
        Check(top20.Count == 20 && top20[0].Key == manyTargets[0].Key && top20[19].Key == manyTargets[19].Key &&
              top20.All(t => records.ContainsKey(t.Key) || manyRecords.ContainsKey(t.Key)),
            "ServerPanelService top 20 low latency picks the 20 fastest healthy servers");
        Check(ServerPanelService.FilterTargets(
                manyTargets, null, null, ServerPanelStatusFilter.Healthy, false, false, false, false,
                emptyFav, noRecent, manyRecords, now).Count == 25,
            "ServerPanelService filters very large healthy lists without losing entries");

        var counts = ServerPanelService.CountHealth(targets, records, now);
        string summary = ServerPanelService.BuildHealthSummaryText(counts, false);
        Check(counts.Healthy == 3 && counts.Failed == 1 && counts.Tested == 4 && counts.Total == 5 &&
              summary.Contains("3") && summary.Contains("1") && summary.Contains("5") &&
              ServerPanelService.BuildHealthSummaryText(counts, true).Contains("در حال تست"),
            "ServerPanelService health summary counts and running text");
        Check(ServerPanelService.FormatSpeedValue(null) == "—" &&
              ServerPanelService.FormatSpeedValue(new ServerHealthRecord { DownloadMbps = 42.54 }) == MainLogic.Ltr("42.5"),
            "ServerPanelService formats measured speed values");
        double progressPercent = ServerPanelService.ComputeSpeedProgressPercent(0, 10_000_000, 20_000_000, 40_000_000);
        string downloadText = ServerPanelService.BuildSpeedProgressText("NL Amsterdam", 0, 2, new SpeedTestProgress
        {
            Phase = "download", SourceHost = "speed.example", BytesRead = 10_000_000, TotalBytes = 20_000_000, Mbps = 42.5,
        });
        string connectText = ServerPanelService.BuildSpeedProgressText("NL Amsterdam", 1, 2, new SpeedTestProgress { Phase = "connect" });
        Check(Math.Abs(progressPercent - 25) < 0.001 &&
              downloadText.Contains("دانلود") && downloadText.Contains("Mbps") &&
              connectText.Contains("در حال اتصال"),
            "ServerPanelService builds speed test progress text and percent");

        var countryOptions = ServerPanelService.BuildCountryOptions(targets);
        Check(countryOptions[0].Code == "" && countryOptions[0].DisplayText == "همه کشورها" &&
              countryOptions.Count == 5 &&
              countryOptions.Skip(1).Select(o => o.EnglishName).SequenceEqual(
                  new[] { "Germany", "Netherlands", "Turkey", "United States" },
                  StringComparer.OrdinalIgnoreCase),
            "ServerPanelService country picker starts with all countries and sorts by English name");
        Check(ServerPanelService.FilterCountryOptions(countryOptions, "Nether").Single().Code == "NL" &&
              ServerPanelService.FilterCountryOptions(countryOptions, MainLogic.CountryDisplayName("TR")).Any(o => o.Code == "TR") &&
              countryOptions.Single(o => o.Code == "TR").DisplayText == MainLogic.Ltr("Turkey (ترکیه)"),
            "ServerPanelService country picker rows show English (Persian) and search both names");

        int defaultTests = 0, allTests = 0, filteredTests = 0, cancelTests = 0, groupSpeeds = 0, cancelSpeeds = 0, refreshes = 0;
        var initialSettings = new UiSettings
        {
            SortMode = "Latency",
            SpeedTestSizeBytes = 50_000_000,
            Favorites = new List<string> { MainLogic.FavoriteKey(us1) },
        };
        var vm = new ServerPanelViewModel(
            initialSettings,
            refreshList: () => { refreshes++; return Task.CompletedTask; },
            runHealthDefault: () => defaultTests++,
            runHealthAll: () => allTests++,
            cancelHealth: () => cancelTests++,
            runGroupSpeed: () => groupSpeeds++,
            cancelSpeed: () => cancelSpeeds++,
            runHealthFiltered: () => filteredTests++);
        int selectionEvents = 0;
        vm.TargetSelected += _ => selectionEvents++;
        vm.UpdateSource(targets, names, infos, records, now);
        Check(vm.SortMode == ServerPanelSortMode.Latency && !vm.SortDescending && vm.IsSpeedSize25 &&
              vm.SpeedDownloadBytes == 25_000_000 && vm.Rows.Count == 5 && vm.Rows[0].TargetKey == us2.Key &&
              vm.TotalCount == 5 && vm.HealthTotalCount == 5 && vm.HealthyCount == 3 && vm.FailedCount == 1 &&
              vm.FilteredTargets.Count == 5 && vm.FilteredTargets[0].Key == us2.Key,
            "ServerPanelViewModel restores settings and starts with latency-sorted rows and health counts");
        Check(vm.FooterSummaryText.Contains("5") && vm.ShowFlatHeader && !vm.IsTreeView &&
              vm.GroupSpeedVisible && vm.GroupSpeedEnabled,
            "ServerPanelViewModel flat footer and header state");

        vm.SearchText = "Amsterdam";
        Check(vm.Rows.Count == 1 && vm.Rows[0].TargetKey == nl1.Key && !vm.SearchPlaceholderVisible &&
              vm.SearchClearVisible && vm.HasActiveFilters &&
              vm.FilteredTargets.Count == 1 && vm.FilteredTargets[0].Key == nl1.Key &&
              vm.HealthFilteredVisible && vm.HealthFilteredEnabled &&
              vm.HealthFilteredToolTip.Contains("1") && vm.HealthFilteredToolTip.Contains("فیلترشده"),
            "ServerPanelViewModel search filters rows and exposes filtered targets and filtered health test");
        vm.HealthFilteredCommand.Execute(null);
        Check(filteredTests == 1, "ServerPanelViewModel filtered health command invokes the window callback");
        vm.ClearSearchCommand.Execute(null);
        Check(vm.Rows.Count == 5 && vm.SearchPlaceholderVisible && !vm.SearchClearVisible &&
              !vm.HealthFilteredVisible && !vm.HealthFilteredEnabled,
            "ServerPanelViewModel clear search restores rows and hides the filtered health button");
        vm.SetCountry("NL");
        Check(vm.Rows.Count == 1 && vm.Rows[0].TargetKey == nl1.Key &&
              vm.CountryButtonText == MainLogic.CountryDisplayName("NL") &&
              vm.CountryButtonText == "هلند" && !vm.CountryButtonText.Contains("Netherlands") &&
              vm.CountryClearVisible && vm.HasActiveFilters && vm.HealthFilteredVisible,
            "ServerPanelViewModel country filter updates rows and shows only the Persian name on the button");
        vm.ClearCountryCommand.Execute(null);
        Check(vm.CountryCode == "" && vm.Rows.Count == 5 && vm.CountryButtonText == "همه کشورها" &&
              !vm.CountryClearVisible && vm.ClearCountryCommand.CanExecute(null) && !vm.HealthFilteredVisible,
            "ServerPanelViewModel clears the country filter back to all countries");
        vm.SetCountry("NL");
        vm.SetCountry("ZZ");
        Check(vm.CountryCode == "" && vm.Rows.Count == 5 && vm.CountryButtonText == "همه کشورها" &&
              !vm.CountryClearVisible,
            "ServerPanelViewModel resets an unknown country code to all countries");
        vm.ToggleCountryPickerCommand.Execute(null);
        Check(vm.CountryPickerOpen && vm.CountryOptions.Count == 5, "ServerPanelViewModel opens the country picker");
        vm.CountrySearchText = "Nether";
        Check(vm.CountryOptions.Count == 1 && vm.CountryOptions.Any(o => o.Code == "NL"),
            "ServerPanelViewModel filters country options by search");
        vm.ToggleCountryPickerCommand.Execute(null);
        Check(!vm.CountryPickerOpen, "ServerPanelViewModel closes the country picker");

        vm.StatusHealthyCommand.Execute(null);
        Check(vm.IsStatusHealthy && vm.Rows.Count == 3 && vm.IsFilterMenuActive && vm.FilterButtonText == "فیلتر فعال",
            "ServerPanelViewModel healthy status filter");
        vm.StatusFailedCommand.Execute(null);
        Check(vm.IsStatusFailed && vm.Rows.Count == 1 && vm.Rows[0].TargetKey == de1.Key,
            "ServerPanelViewModel failed status filter");
        vm.StatusUntestedCommand.Execute(null);
        Check(vm.IsStatusUntested && vm.Rows.Count == 1 && vm.Rows[0].TargetKey == trStream.Key,
            "ServerPanelViewModel untested status filter");
        vm.StatusAllCommand.Execute(null);
        Check(vm.Rows.Count == 5, "ServerPanelViewModel all status filter restores rows");
        vm.ToggleFilterMenuCommand.Execute(null);
        Check(vm.FilterMenuOpen, "ServerPanelViewModel opens the filter menu");
        vm.ToggleFilterMenuCommand.Execute(null);
        Check(!vm.FilterMenuOpen, "ServerPanelViewModel closes the filter menu");

        var rowUs1 = vm.Rows.First(r => r.TargetKey == us1.Key);
        Check(rowUs1.IsFavorite && rowUs1.FavoriteGlyph == "★" &&
              rowUs1.FavoriteToolTip == "حذف از علاقه مندی ها" &&
              rowUs1.DisplayName.Contains("Los Angeles 1") && rowUs1.LatencyText.Contains("180") &&
              rowUs1.LatencyTone == StatusTone.Success &&
              rowUs1.ToolTip == "IP: " + MainLogic.Ltr("10.0.0.1") + " — آخرین تست: " + MainLogic.FormatTestTime(now.AddMinutes(-5)) &&
              !rowUs1.ToolTip.Contains("Los Angeles") &&
              rowUs1.SpeedToolTip == "هنوز تست سرعت انجام نشده است." &&
              vm.Rows.First(r => r.TargetKey == trStream.Key).ToolTip ==
                  "IP: " + MainLogic.Ltr("10.0.0.5") + " — هنوز تست نشده",
            "ServerPanelViewModel builds server row names, favorite state, latency tone and non-duplicated tooltips");
        vm.ToggleFavoritesOnlyCommand.Execute(null);
        Check(vm.IsFavoritesOnly && vm.Rows.Count == 1 && vm.Rows[0].TargetKey == us1.Key,
            "ServerPanelViewModel favorites-only filter");
        vm.ToggleFastCommand.Execute(null);
        Check(!vm.IsTop20Active && vm.IsFastOnly && vm.IsFavoritesOnly && vm.Rows.Count == 1 &&
              vm.Rows[0].TargetKey == us1.Key,
            "ServerPanelViewModel fast filter combines with favorites");
        vm.ClearFiltersCommand.Execute(null);
        Check(!vm.IsFavoritesOnly && !vm.IsFastOnly && !vm.IsStreamOnly && !vm.IsRecentOnly &&
              !vm.IsTop20Active && vm.IsAllChipActive && vm.Rows.Count == 5,
            "ServerPanelViewModel clear filters restores all chips and rows");
        vm.ToggleFastCommand.Execute(null);
        Check(vm.Rows.Count == 2 && vm.Rows.Any(r => r.TargetKey == us1.Key) && vm.Rows.Any(r => r.TargetKey == us2.Key),
            "ServerPanelViewModel fast filter keeps healthy servers under 250 ms");
        vm.ClearFiltersCommand.Execute(null);
        vm.ToggleStreamCommand.Execute(null);
        Check(vm.IsStreamOnly && vm.Rows.Count == 1 && vm.Rows[0].TargetKey == trStream.Key &&
              vm.Rows[0].IsStreamPlus &&
              vm.Rows[0].DisplayName.Contains("Istanbul") &&
              !vm.Rows[0].DisplayName.Contains("Stream+"),
            "ServerPanelViewModel stream filter keeps Stream+ servers with the badge shown only once");
        vm.ClearFiltersCommand.Execute(null);
        vm.SetRecent(new[] { MainLogic.FavoriteKey(nl1) });
        vm.ToggleRecentCommand.Execute(null);
        Check(vm.IsRecentOnly && vm.Rows.Count == 1 && vm.Rows[0].TargetKey == nl1.Key,
            "ServerPanelViewModel recent filter uses recorded recent servers");
        vm.SetRecent(Array.Empty<string>());
        vm.ToggleTop20Command.Execute(null);
        Check(vm.IsTop20Active && !vm.IsFastOnly && !vm.IsStreamOnly && !vm.IsRecentOnly &&
              vm.Rows.Count == 3 && vm.Rows[0].TargetKey == us2.Key,
            "ServerPanelViewModel top 20 low latency chip sorts healthy servers by latency");
        vm.ToggleAllCommand.Execute(null);
        Check(vm.IsAllChipActive && !vm.IsTop20Active && vm.Rows.Count == 5,
            "ServerPanelViewModel all chip clears view and extra filters");
        Check(typeof(ServerPanelViewModel).GetProperty("PresetGameCommand") is null &&
              typeof(ServerPanelViewModel).GetProperty("PresetDownloadCommand") is null,
            "ServerPanelViewModel removes the game and download preset commands");
        vm.SortNameCommand.Execute(null);
        Check(vm.SortMode == ServerPanelSortMode.Name && !vm.SortDescending, "ServerPanelViewModel name sort starts ascending");
        vm.SortNameCommand.Execute(null);
        Check(vm.SortDescending && vm.SortNameHeader.Contains("↓"), "ServerPanelViewModel name sort toggles descending");

        vm.ClearFiltersCommand.Execute(null);
        vm.SyncSelection(us1.Key);
        Check(vm.Rows.First(r => r.TargetKey == us1.Key).IsSelected &&
              !vm.Rows.First(r => r.TargetKey == us2.Key).IsSelected,
            "ServerPanelViewModel sync selection highlights the selected row");
        vm.SyncSelection(us2.Key);
        Check(!vm.Rows.First(r => r.TargetKey == us1.Key).IsSelected &&
              vm.Rows.First(r => r.TargetKey == us2.Key).IsSelected,
            "ServerPanelViewModel moves the selection highlight");
        vm.SelectTarget(us1.Key);
        Check(selectionEvents == 1 && vm.SelectedTargetKey == us1.Key &&
              vm.Rows.First(r => r.TargetKey == us1.Key).IsSelected,
            "ServerPanelViewModel selecting a row raises the selection event");
        vm.SyncLive(us1.Key, busy: false, loggedIn: true);
        Check(vm.ConnectedTargetKey == us1.Key && vm.Rows.First(r => r.TargetKey == us1.Key).IsConnected &&
              vm.Rows.All(r => r.ActionsEnabled) && vm.CanRunRowActions && vm.IsLoggedIn,
            "ServerPanelViewModel marks the connected row and enabled actions");
        vm.SyncLive(us1.Key, busy: true, loggedIn: true);
        Check(vm.Rows.All(r => !r.ActionsEnabled) && !vm.CanStartHealthTest && !vm.CanStartSpeedTest &&
              !vm.HealthDefaultEnabled,
            "ServerPanelViewModel disables row and test actions while busy");
        vm.SyncLive(us1.Key, busy: false, loggedIn: true);
        vm.ToggleSpeedSelection(nl1.Key);
        vm.ToggleSpeedSelection(de1.Key);
        Check(vm.HasSpeedSelection && vm.SpeedSelectionKeys.Count == 2 &&
              vm.Rows.First(r => r.TargetKey == nl1.Key).IsSpeedSelected &&
              vm.Rows.First(r => r.TargetKey == de1.Key).IsSpeedSelected,
            "ServerPanelViewModel Ctrl speed selection marks multiple rows");
        vm.SelectTarget(us1.Key);
        Check(!vm.HasSpeedSelection && vm.Rows.All(r => !r.IsSpeedSelected),
            "ServerPanelViewModel normal selection clears speed selection");
        vm.SyncSelection("");
        vm.ClearSpeedSelection();
        vm.SetSelectionAnchor("");
        vm.SelectRangeTo(nl1.Key, addToExisting: false);
        Check(vm.SelectedTargetKey == nl1.Key && vm.SelectionAnchorKey == nl1.Key &&
              vm.SpeedSelectionKeys.SequenceEqual(new[] { nl1.Key }),
            "ServerPanelViewModel shift selection without an anchor selects only the clicked row");
        vm.SetSelectionAnchor(us1.Key);
        vm.SelectRangeTo(nl1.Key, addToExisting: false);
        var visibleOrder = vm.Rows.Where(r => r.IsServer).Select(r => r.TargetKey).ToList();
        int us1Index = visibleOrder.FindIndex(k => string.Equals(k, us1.Key, StringComparison.OrdinalIgnoreCase));
        int nl1Index = visibleOrder.FindIndex(k => string.Equals(k, nl1.Key, StringComparison.OrdinalIgnoreCase));
        int rangeStart = Math.Min(us1Index, nl1Index);
        int rangeEnd = Math.Max(us1Index, nl1Index);
        var expectedRange = visibleOrder.GetRange(rangeStart, rangeEnd - rangeStart + 1);
        Check(vm.SelectedTargetKey == nl1.Key && vm.SelectionAnchorKey == us1.Key &&
              vm.SpeedSelectionKeys.SequenceEqual(expectedRange) &&
              vm.Rows.Where(r => r.IsServer && expectedRange.Contains(r.TargetKey)).All(r => r.IsSpeedSelected) &&
              vm.Rows.Where(r => r.IsServer && !expectedRange.Contains(r.TargetKey)).All(r => !r.IsSpeedSelected),
            "ServerPanelViewModel shift selection picks the inclusive range from the anchor and keeps the clicked row active");
        vm.SetSelectionAnchor(us2.Key);
        vm.SelectRangeTo(us1.Key, addToExisting: true);
        Check(vm.SpeedSelectionKeys.Contains(nl1.Key) && vm.SpeedSelectionKeys.Contains(us1.Key) &&
              vm.SpeedSelectionKeys.Contains(us2.Key) && vm.SelectedTargetKey == us1.Key,
            "ServerPanelViewModel ctrl-shift selection adds the range to the existing multi selection");
        vm.SyncSelection(us2.Key);
        vm.SelectAllFiltered();
        Check(vm.SpeedSelectionKeys.Count == 5 && vm.SelectedTargetKey == us2.Key &&
              vm.Rows.Where(r => r.IsServer).All(r => r.IsSpeedSelected),
            "ServerPanelViewModel ctrl-a selects every filtered server and keeps the active row");
        vm.SearchText = "Amsterdam";
        vm.SelectAllFiltered();
        Check(vm.SpeedSelectionKeys.SequenceEqual(new[] { nl1.Key }) && vm.SelectedTargetKey == nl1.Key,
            "ServerPanelViewModel ctrl-a selects only filtered targets and moves the active row when needed");
        vm.ClearSearchCommand.Execute(null);
        if (vm.SortMode != ServerPanelSortMode.Name || vm.SortDescending) vm.SortNameCommand.Execute(null);
        vm.SyncSelection(de1.Key);
        vm.ClearSpeedSelection();
        vm.MoveActiveBy(1);
        Check(vm.SelectedTargetKey == nl1.Key && !vm.HasSpeedSelection && vm.SelectionAnchorKey == nl1.Key,
            "ServerPanelViewModel down arrow moves the active row with single selection");
        vm.MoveActiveBy(1, extendRange: true);
        Check(vm.SelectedTargetKey == trStream.Key && vm.SelectionAnchorKey == nl1.Key &&
              vm.SpeedSelectionKeys.SequenceEqual(new[] { nl1.Key, trStream.Key }),
            "ServerPanelViewModel shift-down extends the range from the anchor");
        vm.MoveActiveBy(1, keepMultiSelection: true);
        Check(vm.SelectedTargetKey == us1.Key && vm.SpeedSelectionKeys.SequenceEqual(new[] { nl1.Key, trStream.Key }),
            "ServerPanelViewModel ctrl-down moves only the active row without changing multi selection");
        vm.ToggleActiveSpeedSelection();
        Check(vm.SelectedTargetKey == us1.Key && vm.SpeedSelectionKeys.Contains(us1.Key) &&
              vm.Rows.First(r => r.TargetKey == us1.Key).IsSelected &&
              vm.Rows.First(r => r.TargetKey == us1.Key).IsSpeedSelected,
            "ServerPanelViewModel space toggles speed selection on the active row");
        vm.ClearSpeedSelection();
        Check(!vm.HasSpeedSelection && vm.SelectedTargetKey == us1.Key &&
              vm.Rows.First(r => r.TargetKey == us1.Key).IsSelected,
            "ServerPanelViewModel escape clears multi selection and keeps the active row");
        vm.MoveActiveToEdge(toEnd: false);
        Check(vm.SelectedTargetKey == de1.Key, "ServerPanelViewModel home moves to the first server row");
        vm.MoveActiveToEdge(toEnd: true);
        Check(vm.SelectedTargetKey == us2.Key, "ServerPanelViewModel end moves to the last server row");
        vm.MoveActiveByPage(-1, extendRange: false, pageSize: 2);
        Check(vm.SelectedTargetKey == trStream.Key, "ServerPanelViewModel page up/down moves by a page");
        vm.BeginSpeedTest(20_000_000);
        vm.SelectAllFiltered();
        vm.ToggleActiveSpeedSelection();
        Check(!vm.HasSpeedSelection, "ServerPanelViewModel speed test keeps multi selection unchanged");
        vm.EndSpeedTest("");
        vm.SyncSelection(us1.Key);
        vm.ClearSpeedSelection();

        vm.SetTreeView(true);
        var groupCodes = vm.Rows.Where(r => r.IsGroup).Select(r => r.CountryCode).ToList();
        Check(vm.IsTreeView && !vm.ShowFlatHeader && !vm.GroupSpeedVisible && vm.ShowCloseAllCountries &&
              groupCodes.SequenceEqual(new[] { "DE", "NL", "TR", "US" }) &&
              vm.VisibleCountryCount == 4 && vm.FooterSummaryText.Contains("4") && vm.FooterSummaryText.Contains("5") &&
              vm.Rows.Count == 6 &&
              vm.Rows.Any(r => r.IsTreeServer && r.TargetKey == us1.Key) &&
              vm.Rows.Any(r => r.IsTreeServer && r.TargetKey == us2.Key) &&
              vm.Rows.First(r => r.IsTreeServer && r.TargetKey == us1.Key).ToolTip ==
                  "آخرین تست: " + MainLogic.FormatTestTime(now.AddMinutes(-5)) &&
              !vm.Rows.First(r => r.IsTreeServer && r.TargetKey == us1.Key).ToolTip.Contains("IP:"),
            "ServerPanelViewModel tree view sorts countries by English name and opens the selected country");
        var usGroup = vm.Rows.First(r => r.IsGroup && r.CountryCode == "US");
        Check(usGroup.GroupServerCount == 2 && usGroup.GroupHealthyCount == 2 &&
              usGroup.GroupServerText.Contains("2") && usGroup.GroupHealthyText.Contains("2") &&
              usGroup.IsExpanded && usGroup.GroupChevron == "▾" &&
              vm.Rows.Any(r => r.IsTreeServer && r.TargetKey == us1.Key && r.CountryPersianName.Length > 0),
            "ServerPanelViewModel tree group rows show counts and expanded state");
        vm.ToggleCountry("DE");
        Check(vm.Rows.Any(r => r.IsTreeServer && r.TargetKey == de1.Key) && vm.Rows.Count == 7,
            "ServerPanelViewModel expands another country group");
        vm.CloseAllCountriesCommand.Execute(null);
        Check(vm.Rows.Count == 4 && !vm.ShowCloseAllCountries, "ServerPanelViewModel closes all country groups");
        vm.SelectAllFiltered();
        Check(vm.SpeedSelectionKeys.Count == 5 && vm.SelectedTargetKey == us1.Key,
            "ServerPanelViewModel ctrl-a in tree view selects filtered servers inside closed groups");
        vm.ClearSpeedSelection();
        vm.FlatViewCommand.Execute(null);
        Check(!vm.IsTreeView && vm.Rows.Count == 5 && vm.ShowFlatHeader, "ServerPanelViewModel switches back to flat list");

        Check(vm.HealthSummaryText.Contains("4") && vm.HealthSummaryText.Contains("5") &&
              vm.HealthTestedText.Contains("4") && vm.HealthTestedText.Contains("5") &&
              vm.HealthHealthyText.Contains("3") && vm.HealthFailedText.Contains("1") &&
              vm.HealthDefaultCommand.CanExecute(null) && vm.HealthAllButtonText == "تست همه",
            "ServerPanelViewModel health card summary, colored counts and button text");
        vm.HealthDefaultCommand.Execute(null);
        vm.HealthAllOrCancelCommand.Execute(null);
        Check(defaultTests == 1 && allTests == 1, "ServerPanelViewModel health commands invoke the window callbacks");
        vm.BeginHealthTest("تست همه", 2);
        Check(vm.IsHealthTesting && vm.HealthAllButtonText == "توقف" && !vm.HealthDefaultEnabled &&
              vm.HealthAllEnabled && !vm.CanStartHealthTest && vm.HealthSummaryText.Contains("در حال تست") &&
              vm.Rows.All(r => !r.ActionsEnabled),
            "ServerPanelViewModel begins a health test with cancel state");
        vm.UpdateHealthProgress("تست همه", new HealthProgress
        {
            Completed = 1, Total = 2, HealthyCount = 1, FailedCount = 0,
        });
        Check(Math.Abs(vm.HealthProgressPercent - 50) < 0.001 && vm.HealthStatusText.Contains("1") &&
              vm.HealthStatusText.Contains("2") && vm.HasHealthStatus,
            "ServerPanelViewModel health progress updates text and percent");
        vm.HealthAllOrCancelCommand.Execute(null);
        Check(cancelTests == 1, "ServerPanelViewModel health all button cancels while testing");
        vm.EndHealthTest("تست همه پایان یافت");
        Check(!vm.IsHealthTesting && vm.HealthAllButtonText == "تست همه" && vm.HealthDefaultEnabled &&
              vm.HealthStatusText == "تست همه پایان یافت" && vm.Rows.All(r => r.ActionsEnabled),
            "ServerPanelViewModel ends a health test and restores actions");

        vm.GroupSpeedCommand.Execute(null);
        Check(groupSpeeds == 1, "ServerPanelViewModel group speed command invokes the window callback");
        vm.BeginSpeedTest(20_000_000);
        Check(vm.IsSpeedTesting && vm.SpeedProgressVisible && !vm.SpeedSizeEnabled &&
              !vm.GroupSpeedEnabled && vm.HasSpeedStatus && vm.Rows.All(r => !r.ActionsEnabled),
            "ServerPanelViewModel begins a speed test and disables row actions");
        vm.SetSpeedBusyTarget(nl1.Key);
        Check(vm.Rows.First(r => r.TargetKey == nl1.Key).SpeedText == "…",
            "ServerPanelViewModel marks the busy speed row with an ellipsis");
        vm.UpdateSpeedProgress("Amsterdam", 0, 2, 20_000_000, new SpeedTestProgress
        {
            Phase = "download", SourceHost = "speed.example", BytesRead = 10_000_000, TotalBytes = 20_000_000, Mbps = 42.5,
        });
        Check(Math.Abs(vm.SpeedProgressPercent - 25) < 0.001 && vm.SpeedStatusText.Contains("دانلود") &&
              vm.SpeedStatusText.Contains("Mbps"),
            "ServerPanelViewModel speed progress updates text and percent");
        vm.SpeedCancelCommand.Execute(null);
        Check(cancelSpeeds == 1, "ServerPanelViewModel speed cancel button invokes the window callback");
        vm.EndSpeedTest("موفق");
        Check(!vm.IsSpeedTesting && !vm.SpeedProgressVisible && vm.SpeedStatusText == "موفق" &&
              vm.HasSpeedStatus && vm.Rows.First(r => r.TargetKey == nl1.Key).SpeedText != "…" &&
              vm.Rows.All(r => r.ActionsEnabled) && vm.SpeedSizeEnabled,
            "ServerPanelViewModel ends a speed test and restores the busy row");

        vm.SetSpeedSizeMb(5);
        Check(vm.IsSpeedSize5 && !vm.IsSpeedSize10 && !vm.IsSpeedSize15 && !vm.IsSpeedSize25 &&
              vm.SpeedDownloadBytes == 5_000_000,
            "ServerPanelViewModel speed size chip selects 5 MB");
        vm.SetSpeedSizeMb(10);
        Check(vm.IsSpeedSize10 && vm.SpeedDownloadBytes == 10_000_000,
            "ServerPanelViewModel speed size chip selects 10 MB");
        vm.SetSpeedSizeMb(15);
        Check(vm.IsSpeedSize15 && vm.SpeedDownloadBytes == 15_000_000,
            "ServerPanelViewModel speed size chip selects 15 MB");
        vm.SetSpeedSizeMb(25);
        Check(vm.IsSpeedSize25 && vm.SpeedDownloadBytes == 25_000_000,
            "ServerPanelViewModel speed size chip selects 25 MB");
        vm.SetSpeedSizeMb(100);
        Check(vm.IsSpeedSize25 && vm.SpeedDownloadBytes == 25_000_000,
            "ServerPanelViewModel maps legacy 100 MB speed size to 25 MB");
        vm.SearchText = "Los Angeles";
        vm.SetCountry("US");
        vm.ToggleFavoritesOnlyCommand.Execute(null);
        vm.SortSpeedCommand.Execute(null);
        var saved = new UiSettings();
        vm.SaveTo(saved);
        Check(saved.SearchText == "Los Angeles" && saved.SelectedCountryCode == "US" && saved.FavoritesOnly &&
              saved.SortMode == "Speed" && saved.SortDescending && saved.SpeedTestSizeBytes == 25_000_000,
            "ServerPanelViewModel saves search, country, favorite filter, sort and speed size");
        var restored = new ServerPanelViewModel(saved);
        Check(restored.SearchText == "Los Angeles" && restored.CountryCode == "US" && restored.IsFavoritesOnly &&
              restored.SortMode == ServerPanelSortMode.Speed && restored.SortDescending &&
              restored.IsSpeedSize25,
            "ServerPanelViewModel restores saved panel state");
        vm.ClearFiltersCommand.Execute(null);
        vm.SortLatencyCommand.Execute(null);
        vm.SetListMeta(now, fromCache: true, note: "فهرست از کش خوانده شد.");
        Check(vm.HasListNote && vm.ListNoteText == "فهرست از کش خوانده شد." &&
              vm.LastUpdatedText.Contains("ذخیره شده") && !string.IsNullOrWhiteSpace(vm.LastUpdatedToolTip),
            "ServerPanelViewModel shows list refresh note and cached last update");
        vm.SetRefreshing(true);
        Check(vm.IsRefreshing && !vm.RefreshEnabled && vm.RefreshButtonText == "در حال بروزرسانی…",
            "ServerPanelViewModel refreshing state disables the refresh button");
        vm.SetRefreshing(false);
        Check(vm.RefreshEnabled && vm.RefreshButtonText == "بروزرسانی",
            "ServerPanelViewModel refresh state restores the button");
        vm.RefreshCommand.Execute(null);
        Check(refreshes == 1, "ServerPanelViewModel refresh command invokes the window callback");
        vm.UpdateHealth(new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [us1.Key] = new ServerHealthRecord { ServerKey = us1.Key, Healthy = true, LatencyMs = 100, DownloadMbps = 12.5, TestedAtUtc = now },
        }, now);
        Check(vm.Rows.First(r => r.TargetKey == us1.Key).SpeedText == MainLogic.Ltr("12.5") &&
              vm.Rows.First(r => r.TargetKey == us1.Key).HasSpeed &&
              vm.Rows.First(r => r.TargetKey == us1.Key).SpeedToolTip == "",
            "ServerPanelViewModel shows saved speed values on rows without a duplicated speed tooltip");
        vm.UpdateHealth(new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [us1.Key] = new ServerHealthRecord
            {
                ServerKey = us1.Key, Healthy = true, LatencyMs = 100, DownloadMbps = 12.5,
                TestedAtUtc = now, SpeedTestedAtUtc = now.AddMinutes(-9),
            },
        }, now);
        Check(vm.Rows.First(r => r.TargetKey == us1.Key).SpeedToolTip ==
              "آخرین تست سرعت: " + MainLogic.Ltr(now.AddMinutes(-9).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
            "ServerPanelViewModel speed tooltip shows only the last speed test time");
        vm.EndHealthTest("");
        var noTexts = new List<string>
        {
            vm.HealthSummaryText, vm.HealthTestedText, vm.HealthHealthyText, vm.HealthFailedText,
            vm.HealthStatusText, vm.SpeedStatusText, vm.EmptyStateText,
            vm.FooterSummaryText, vm.LastUpdatedText, vm.ListNoteText, vm.CountryButtonText,
            vm.FilterButtonText, vm.RefreshButtonText, vm.Top20Label, vm.FastFilterLabel,
            vm.SpeedSize5Label, vm.SpeedSize10Label, vm.SpeedSize15Label, vm.SpeedSize25Label,
            vm.SpeedUnitLabel, vm.HealthFilteredToolTip, vm.HealthFilteredButtonText,
        };
        foreach (var row in vm.Rows)
        {
            noTexts.Add(row.DisplayName);
            noTexts.Add(row.LatencyText);
            noTexts.Add(row.SpeedText);
            noTexts.Add(row.ToolTip);
            noTexts.Add(row.FavoriteToolTip);
            noTexts.Add(row.CountryPersianName);
            noTexts.Add(row.CityText);
            noTexts.Add(row.GroupEnglishName);
            noTexts.Add(row.GroupPersianName);
            noTexts.Add(row.GroupHealthyText);
            noTexts.Add(row.GroupServerText);
        }
        Check(noTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
            "ServerPanelViewModel UI texts contain no ZWNJ or Arabic letter forms");
    }

    private static void TestServerComparison()
    {
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var targetA = MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.1", "Server-1");
        var targetB = MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "10.0.0.3", "Server-3");
        var targetC = MakeServerPanelTarget("tr_so", "TR Istanbul Streaming Optimized", "TR", "10.0.0.5", "Server-5");
        var targetD = MakeServerPanelTarget("de_frankfurt", "DE Frankfurt", "DE", "10.0.0.4", "Server-4");
        var targets = new List<ServerTarget> { targetA, targetB, targetC, targetD };
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = "United States - Los Angeles 1",
            [targetB.Key] = "Netherlands - Amsterdam 1",
            [targetC.Key] = "Turkey - Istanbul 1 - Stream+",
            [targetD.Key] = "Germany - Frankfurt 1",
        };
        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targetA.Key] = new ServerHealthRecord { ServerKey = targetA.Key, Healthy = true, LatencyMs = 180, DownloadMbps = 32.5, TestedAtUtc = now },
            [targetB.Key] = new ServerHealthRecord { ServerKey = targetB.Key, Healthy = true, LatencyMs = 90, TestedAtUtc = now },
            [targetC.Key] = new ServerHealthRecord { ServerKey = targetC.Key, Healthy = false, TestedAtUtc = now, Error = "timeout" },
            [targetD.Key] = new ServerHealthRecord { ServerKey = targetD.Key, Healthy = true, LatencyMs = 300, TestedAtUtc = DateTimeOffset.MinValue },
        };
        var rows = ServerComparisonLogic.BuildRows(targets, records, t => names[t.Key]);
        Check(rows.Count == 3 &&
              rows[0].Key == targetB.Key && rows[0].DisplayName == names[targetB.Key] &&
              rows[0].LatencyMs == 90 && rows[0].SpeedText == "—" &&
              rows[1].Key == targetA.Key && rows[1].SpeedText.Contains("32.5") &&
              rows[2].Key == targetC.Key && !rows[2].Healthy && rows[2].LatencyText == "خطا",
            "ServerComparisonLogic builds tested servers sorted by latency with failed rows last");
        Check(!rows.Any(r => r.Key == targetD.Key) &&
              rows[0].CountryCode == "NL" && rows[0].ServerIp == "10.0.0.3",
            "ServerComparisonLogic skips untested records and keeps server identity fields");
        var limited = ServerComparisonLogic.BuildRows(targets, records, t => names[t.Key], maxRows: 2);
        Check(limited.Count == 2 && limited[0].Key == targetB.Key && limited[1].Key == targetA.Key &&
              ServerComparisonLogic.BuildRows(Array.Empty<ServerTarget>(), records, t => names[t.Key]).Count == 0,
            "ServerComparisonLogic limits comparison rows to the best results");
        Check(ServerComparisonLogic.HasConnectableBest(rows) &&
              ServerComparisonLogic.Best(rows)?.Key == targetB.Key &&
              ServerComparisonLogic.BestSummary(rows).Contains("Netherlands - Amsterdam 1"),
            "ServerComparisonLogic picks the lowest-latency healthy server as the best");
        var failedOnly = rows.Where(r => !r.Healthy).ToList();
        Check(!ServerComparisonLogic.HasConnectableBest(failedOnly) &&
              ServerComparisonLogic.Best(failedOnly) is null &&
              ServerComparisonLogic.BestSummary(failedOnly) == ServerComparisonLogic.NoBestText &&
              ServerComparisonLogic.BestSummary(Array.Empty<ServerComparisonRow>()) == ServerComparisonLogic.NoBestText,
            "ServerComparisonLogic reports no best server when all results failed");
        Check(ServerComparisonLogic.DialogTitle == "مقایسه سرورها" &&
              ServerComparisonLogic.EmptyMessage.Contains("تست سلامت") &&
              ServerComparisonLogic.ConnectBestText == "اتصال به بهترین" &&
              ServerComparisonLogic.RunDefaultTestText == "تست پیش فرض",
            "ServerComparisonLogic exposes the dialog labels from the design");
    }

    private static void TestPanelPages()
    {
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        string expiryText = AccountPanelService.BuildSessionExpiryText(now.AddHours(-4), now);
        Check(expiryText.Contains("ساعت دیگر") &&
              AccountPanelService.BuildSessionExpiryText(now.AddMinutes(30).AddHours(-20), now).Contains("دقیقه دیگر") &&
              AccountPanelService.BuildSessionExpiryText(null, now) == "نامشخص" &&
              AccountPanelService.BuildSessionExpiryText(now.AddHours(-25), now) == "منقضی شده" &&
              AccountPanelService.HasCredentials("user", "pass") &&
              !AccountPanelService.HasCredentials(" ", "pass") &&
              !AccountPanelService.HasCredentials("user", ""),
            "AccountPanelService builds session expiry text and validates credentials");

        var account = new AccountPanelViewModel();
        account.SyncLogin("user1", now.AddHours(-2), now);
        Check(account.IsLoggedIn && !account.IsLoggedOut && account.LoggedInText.Contains("user1") &&
              account.UsernameInput == "user1" && account.SessionExpiryText.Contains("ساعت دیگر") &&
              account.CanLogout && account.CanRenew && !account.IsSessionExpired &&
              account.RenewButtonText == "بروزرسانی اعتبار" &&
              account.RenewButtonToolTip == AccountPanelService.RenewButtonToolTip,
            "AccountPanelViewModel logged-in state, session expiry and renew button text");
        account.SetBusy(true);
        Check(account.IsBusy && !account.CanLogin && !account.CanLogout && !account.CanRenew &&
              account.LoginButtonText == "در حال بررسی…",
            "AccountPanelViewModel busy state disables account actions");
        account.SetBusy(false);
        account.SyncLogin("user1", now.AddHours(-25), now);
        Check(account.IsSessionExpired && account.SessionExpiryText == "منقضی شده" && account.CanRenew,
            "AccountPanelViewModel shows the expired session state while keeping renew enabled");
        account.SetMessage("پیام", StatusTone.Error);
        Check(account.HasMessage && account.MessageText == "پیام" && account.MessageTone == StatusTone.Error,
            "AccountPanelViewModel shows login messages");
        account.ShowSubscriptionLinkFailed();
        Check(account.MessageText == AccountPanelService.SubscriptionOpenFailureMessage &&
              account.MessageTone == StatusTone.Error &&
              AccountPanelService.SubscriptionUrl == "https://www.privateinternetaccess.com/account/client-sign-in" &&
              AccountPanelService.IsOfficialSubscriptionUrl(AccountPanelService.SubscriptionUrl) &&
              !AccountPanelService.IsOfficialSubscriptionUrl("http://www.privateinternetaccess.com/account/client-sign-in") &&
              !AccountPanelService.IsOfficialSubscriptionUrl("https://example.com/account") &&
              !AccountPanelService.IsOfficialSubscriptionUrl("not a url") &&
              AccountPanelService.SubscriptionToolTip.Contains("مرورگر") &&
              AccountPanelService.SubscriptionBadge == "صفحه رسمی" &&
              account.SubscriptionBadge == AccountPanelService.SubscriptionBadge,
            "AccountPanelService links to the official PIA account page and reports open failures");
        account.SyncLogin("", null, now);
        Check(account.IsLoggedOut && account.SessionExpiryText.Length == 0 && account.CanLogin && !account.CanLogout &&
              !account.IsSessionExpired,
            "AccountPanelViewModel returns to logged-out state");
        Check(!AccountPanelService.IsSessionExpired(null, now) &&
              !AccountPanelService.IsSessionExpired(now.AddHours(-19), now) &&
              AccountPanelService.IsSessionExpired(now.AddHours(-25), now),
            "AccountPanelService detects expired and valid sessions");
        var clientSession = new PiaClientSession.SessionInfo("User1", "token-1");
        Check(AccountPanelService.PlanRenewal("user1", "pass", null) == AccountPanelService.AccountRenewalPlan.Password &&
              AccountPanelService.PlanRenewal("user1", "", null) == AccountPanelService.AccountRenewalPlan.NoPasswordNoClientSession &&
              AccountPanelService.PlanRenewal("user1", "", new PiaClientSession.SessionInfo("other", "token-2")) ==
                  AccountPanelService.AccountRenewalPlan.ClientSessionMismatch &&
              AccountPanelService.PlanRenewal("user1", "", clientSession) == AccountPanelService.AccountRenewalPlan.ClientSession &&
              AccountPanelService.RenewNoPasswordMessage.Contains("رمز عبور") &&
              AccountPanelService.RenewNoPasswordMessage.Contains("کلاینت") &&
              AccountPanelService.RenewClientMismatchMessage.Contains("حساب دیگری"),
            "AccountPanelService plans password and PIA client session renewal and explains impossible renewal");
        string renewedUser = "";
        string renewedToken = "";
        string renewedSessionUser = "";
        Check(AccountPanelService.ApplyClientSessionRenewal(
                "user1", clientSession,
                (u, t) => { renewedUser = u; renewedToken = t; },
                u => renewedSessionUser = u) &&
              renewedUser == "User1" && renewedToken == "token-1" && renewedSessionUser == "User1" &&
              !AccountPanelService.ApplyClientSessionRenewal(
                  "user1", new PiaClientSession.SessionInfo("other", "token-2"),
                  (_, _) => { }, _ => { }),
            "AccountPanelService applies a matching PIA client session renewal");

        string dir = Path.Combine(Path.GetTempPath(), "PiaConfigPanelTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string logPath = Path.Combine(dir, "events.log");
            File.WriteAllLines(logPath, new[]
            {
                "2026-01-02T03:00:00.000Z [INFO] [PC-3100] connected exit_ip=203.0.113.5",
                "2026-01-02T03:01:00.000Z [INFO] [PC-9999] noisy non-important line",
                "2026-01-02T03:02:00.000Z [ERR] [PC-3006] tunnel verification timed out",
                "2026-01-01T10:00:00.000Z [WARN] [PC-3101] ipv6 leak",
            }, new UTF8Encoding(false));
            var loaded = ImportantEvents.LoadRecent(logPath, 50);
            Check(loaded.Count == 3, "ImportantEvents loads the sample important events");
            int deleted = ImportantEvents.Delete(logPath, new[] { loaded.Single(e => e.Code == "PC-3006") });
            var afterDelete = File.ReadAllLines(logPath);
            Check(deleted == 1 && afterDelete.Length == 3 && afterDelete.Any(l => l.Contains("PC-9999")) &&
                  afterDelete.Any(l => l.Contains("PC-3100")) && !afterDelete.Any(l => l.Contains("PC-3006")),
                "ImportantEvents.Delete removes one event and keeps diagnostic lines");
            int cleaned = ImportantEvents.CleanOlderThan(logPath, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
            var afterClean = File.ReadAllLines(logPath);
            Check(cleaned == 1 && !afterClean.Any(l => l.Contains("PC-3101")) &&
                  afterClean.Any(l => l.Contains("PC-3100")) && afterClean.Any(l => l.Contains("PC-9999")),
                "ImportantEvents.CleanOlderThan removes only old important events");
            int cleared = ImportantEvents.Clear(logPath);
            var afterClear = File.ReadAllLines(logPath);
            Check(cleared == 1 && afterClear.Length == 1 && afterClear[0].Contains("PC-9999"),
                "ImportantEvents.Clear removes all important events and keeps diagnostic lines");
            Check(ImportantEvents.Delete(Path.Combine(dir, "missing.log"), loaded) == 0 &&
                  ImportantEvents.Clear(Path.Combine(dir, "missing.log")) == 0,
                "ImportantEvents delete helpers tolerate a missing log file");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        var eventsVm = new EventsPanelViewModel();
        int eventNotifications = 0;
        eventsVm.PropertyChanged += (_, _) => eventNotifications++;
        var sampleEvents = Enumerable.Range(0, 10)
            .Select(i => new ImportantEvent(now.AddMinutes(-i),
                i % 3 == 0 ? "ERR" : (i % 3 == 1 ? "WARN" : "INFO"),
                "PC-" + (3000 + i).ToString(CultureInfo.InvariantCulture),
                "رویداد " + i.ToString(CultureInfo.InvariantCulture)))
            .ToList();
        eventsVm.UpdateEvents(sampleEvents);
        Check(eventsVm.TotalCount == 10 && eventsVm.Rows.Count == 10 &&
              eventsVm.CountText.Contains("10") && eventsVm.ShowList && !eventsVm.ShowEmpty &&
              eventNotifications > 0,
            "EventsPanelViewModel lists all events newest first without paging");
        var fullTime = eventsVm.Rows[0].Event.TimeUtc.ToLocalTime()
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        Check(eventsVm.Rows[0].LevelText == "خطا" && eventsVm.Rows[0].LevelTone == StatusTone.Error &&
              eventsVm.Rows[0].CodeText.Contains("PC-3000") && eventsVm.Rows[0].TimeText.Length > 0 &&
              eventsVm.Rows[0].ToolTip == MainLogic.Ltr(fullTime) &&
              !eventsVm.Rows[0].ToolTip.Contains("PC-3000") &&
              !eventsVm.Rows[0].ToolTip.Contains("خطا") &&
              !eventsVm.Rows[0].ToolTip.Contains("رویداد"),
            "EventsPanelViewModel formats event row time, level, code and full-date tooltip only");
        string copyText = eventsVm.BuildCopyText();
        Check(copyText.Split(Environment.NewLine).Length == 10 && copyText.Contains("PC-3000") &&
              copyText.Contains("خطا") && copyText.Contains("رویداد 0"),
            "EventsPanelViewModel builds the copy-all report text");
        eventsVm.SetNote("پیام", StatusTone.Muted);
        Check(eventsVm.HasNote && eventsVm.NoteText == "پیام",
            "EventsPanelViewModel shows action messages");
        int notificationsBeforeSame = eventNotifications;
        eventsVm.UpdateEvents(sampleEvents.ToList());
        Check(eventNotifications == notificationsBeforeSame,
            "EventsPanelViewModel UpdateEvents does not notify when events are unchanged");
        var withNewEvent = sampleEvents.Concat(new[]
        {
            new ImportantEvent(now.AddMinutes(2), "INFO", "PC-3100", "رویداد تازه"),
        }).ToList();
        eventsVm.UpdateEvents(withNewEvent);
        Check(eventsVm.Rows.Count == 11 && eventsVm.Rows[0].Text == "رویداد تازه" &&
              eventNotifications > notificationsBeforeSame,
            "EventsPanelViewModel UpdateEvents notifies and puts the newest event first when events change");
        eventsVm.UpdateEvents(Array.Empty<ImportantEvent>(), resetPage: true);
        Check(eventsVm.ShowEmpty && !eventsVm.ShowList && eventsVm.TotalCount == 0 &&
              eventsVm.BuildCopyText().Length > 0,
            "EventsPanelViewModel empty state");
        Check(EventsPanelViewModel.LevelLabel("INFO") == "اطلاع" &&
              EventsPanelViewModel.LevelLabel("WARN") == "هشدار" &&
              EventsPanelViewModel.LevelLabel("ERR") == "خطا" &&
              EventsPanelViewModel.LevelToneFor("WARN") == StatusTone.Accent,
            "EventsPanelViewModel maps event levels to Persian labels and tones");

        string? themeValue = null;
        long speedCallback = 0;
        var initial = new UiSettings { ThemeMode = "light", SpeedTestSizeBytes = 20_000_000 };
        var settingsVm = new SettingsPanelViewModel(initial,
            theme => themeValue = theme,
            bytes => speedCallback = bytes);
        Check(settingsVm.IsAppearanceTab && settingsVm.IsThemeLight && !settingsVm.IsThemeAuto &&
              settingsVm.IsSpeedSize15 && settingsVm.SpeedUsageText.Contains("15"),
            "SettingsPanelViewModel restores theme and maps legacy 20 MB speed size to 15 MB");
        settingsVm.SetThemeMode("dark");
        Check(settingsVm.IsThemeDark && !settingsVm.IsThemeLight && themeValue == "dark",
            "SettingsPanelViewModel theme selection notifies the window");
        settingsVm.SetThemeMode("invalid");
        Check(settingsVm.ThemeMode == "auto" && settingsVm.IsThemeAuto && themeValue == "auto",
            "SettingsPanelViewModel normalizes unknown theme modes");
        settingsVm.SetSpeedSizeMb(25);
        Check(settingsVm.IsSpeedSize25 && settingsVm.SpeedDownloadBytes == 25_000_000 &&
              speedCallback == 25_000_000 && settingsVm.SpeedUsageText.Contains("25"),
            "SettingsPanelViewModel speed test size selection notifies the window");
        settingsVm.SyncSpeedDownloadBytes(5_000_000);
        Check(settingsVm.IsSpeedSize5 && speedCallback == 25_000_000,
            "SettingsPanelViewModel syncs speed size without firing the callback");
        settingsVm.SetSpeedSizeMb(100);
        Check(settingsVm.IsSpeedSize25 && speedCallback == 25_000_000,
            "SettingsPanelViewModel speed size legacy 100 MB maps to 25 MB callback");
        foreach (var tab in Enum.GetValues<SettingsPageTab>())
        {
            settingsVm.SelectTab(tab);
            bool active = tab switch
            {
                SettingsPageTab.Appearance => settingsVm.IsAppearanceTab,
                SettingsPageTab.Connection => settingsVm.IsConnectionTab,
                SettingsPageTab.Bypass => settingsVm.IsBypassTab,
                SettingsPageTab.General => settingsVm.IsGeneralTab,
                SettingsPageTab.Usage => settingsVm.IsUsageTab,
                SettingsPageTab.Data => settingsVm.IsDataTab,
                _ => settingsVm.IsAboutTab,
            };
            Check(active && settingsVm.ActiveTab == tab, "SettingsPanelViewModel selects " + tab + " tab");
        }
        string[] expectedFlags =
        {
            "killSwitch", "autoConnectOnLaunch", "reconnectPolicy", "liveLatency",
            "snooze", "customDns", "latencyDetails", "trustedNetworks", "windowsNotifications",
            "splitTunnelApps", "bypassRoutes", "uploadTest", "portForwardFilter", "awgExport", "scheduledRefresh",
            "protocolSelect", "mace", "portForwarding", "dedicatedIp", "multiHop", "piaProxy", "planInfo",
        };
        var exposedFlags = settingsVm.AllFeatureRows
            .Where(r => r.FlagKey.Length > 0)
            .Select(r => r.FlagKey)
            .Concat(SettingsPanelViewModel.AutomationFlagKeys)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Check(expectedFlags.All(exposedFlags.Contains) && exposedFlags.Count == expectedFlags.Length &&
              settingsVm.AllFeatureRows.Count(r => r.FlagKey is "autoConnectOnLaunch" or "snooze" or "scheduledRefresh") == 0,
            "SettingsPanelViewModel exposes all 22 feature flags as 19 placeholder rows and 3 automation toggles");
        Check(settingsVm.AllFeatureRows.All(r => !string.IsNullOrWhiteSpace(r.Title) &&
                                                 !string.IsNullOrWhiteSpace(r.Badge) &&
                                                 !string.IsNullOrWhiteSpace(r.ToolTip)) &&
              settingsVm.AllFeatureRows.Where(r => r.FlagKey.Length > 0)
                  .All(r => r.Badge is "به زودی" or "نیازمند هسته" or "در حال تحقیق"),
            "SettingsPanelViewModel feature rows have badges and reasons");
        Check(settingsVm.GeneralFeatureRows.Count == 1 &&
              settingsVm.GeneralFeatureRows[0].FlagKey == "windowsNotifications" &&
              settingsVm.GeneralFeatureRows.All(r => !r.Title.Contains("زبان") && !r.Title.Contains("English") &&
                                                     !r.Description.Contains("زبان") && !r.ToolTip.Contains("زبان")),
            "SettingsPanelViewModel general rows keep Windows notification and remove the English language option");
        settingsVm.ShowFeatureUnavailable(settingsVm.AllFeatureRows[0]);
        Check(settingsVm.HasNote && settingsVm.NoteText == PanelFeatureText.NotImplemented &&
              settingsVm.NoteTone == StatusTone.Accent,
            "SettingsPanelViewModel feature click shows the unavailable message");
        settingsVm.ClearNote();
        Check(!settingsVm.HasNote, "SettingsPanelViewModel clears the note");
        int automationCallbacks = 0;
        var automationVm = new SettingsPanelViewModel(new UiSettings(),
            automationSettingsChanged: () => automationCallbacks++);
        Check(!automationVm.AutoConnectOnLaunch && !automationVm.SnoozeFeature && !automationVm.ScheduledRefresh &&
              automationVm.ScheduledListRefreshHours == AutomationLogic.DefaultScheduledListRefreshHours &&
              automationVm.ScheduledHealthTestHours == AutomationLogic.DefaultScheduledHealthHours &&
              automationVm.IsScheduledList6 && automationVm.IsScheduledHealth6 &&
              !automationVm.IsScheduledList12 && !automationVm.IsScheduledHealth1,
            "SettingsPanelViewModel automation toggles default off with default schedule intervals");
        automationVm.SetAutoConnectOnLaunch(true);
        automationVm.SetSnoozeFeature(true);
        automationVm.SetScheduledRefresh(true);
        automationVm.SetScheduledListRefreshHours(24);
        automationVm.SetScheduledHealthTestHours(1);
        automationVm.SetScheduledListRefreshHours(7);
        Check(automationCallbacks == 6 && automationVm.AutoConnectOnLaunch && automationVm.SnoozeFeature &&
              automationVm.ScheduledRefresh && automationVm.IsScheduledList6 && automationVm.IsScheduledHealth1 &&
              automationVm.ScheduledListRefreshHours == 6 && automationVm.ScheduledHealthTestHours == 1,
            "SettingsPanelViewModel toggles automation flags, updates intervals and notifies once per change");
        var automationSaved = new UiSettings();
        automationVm.SaveTo(automationSaved);
        Check(automationSaved.FeatureFlags.AutoConnectOnLaunch && automationSaved.FeatureFlags.Snooze &&
              automationSaved.FeatureFlags.ScheduledRefresh &&
              automationSaved.ScheduledListRefreshHours == 6 && automationSaved.ScheduledHealthTestHours == 1,
            "SettingsPanelViewModel saves automation flags and schedule intervals");
        var automationReloaded = new SettingsPanelViewModel(automationSaved);
        Check(automationReloaded.AutoConnectOnLaunch && automationReloaded.SnoozeFeature &&
              automationReloaded.ScheduledRefresh && automationReloaded.IsScheduledList6 &&
              automationReloaded.IsScheduledHealth1,
            "SettingsPanelViewModel restores automation flags and schedule intervals");
        var automationTexts = new List<string>
        {
            automationVm.AutoConnectOnLaunchLabel, automationVm.AutoConnectOnLaunchNote,
            automationVm.SnoozeFeatureLabel, automationVm.SnoozeFeatureNote,
            automationVm.ScheduledRefreshLabel, automationVm.ScheduledRefreshNote,
            automationVm.ScheduledListRefreshLabel, automationVm.ScheduledHealthTestLabel,
            automationVm.ScheduledList6Label, automationVm.ScheduledList12Label, automationVm.ScheduledList24Label,
            automationVm.ScheduledHealth1Label, automationVm.ScheduledHealth6Label, automationVm.ScheduledHealth24Label,
        };
        Check(automationTexts.All(t => t.Length > 0 && !t.Contains('\u200c') &&
                                       !t.Contains('\u064a') && !t.Contains('\u0643')),
            "Automation settings texts contain no ZWNJ or Arabic letter forms");
        settingsVm.SetThemeMode("dark");
        var saved = new UiSettings();
        settingsVm.SaveTo(saved);
        Check(saved.ThemeMode == "dark" && saved.SpeedTestSizeBytes == 25_000_000,
            "SettingsPanelViewModel saves theme and speed test size");
        var restoredVm = new SettingsPanelViewModel(saved);
        Check(restoredVm.IsThemeDark && restoredVm.IsSpeedSize25,
            "SettingsPanelViewModel restores saved theme and speed test size");
        int closeTrayCalls = 0, startInTrayCalls = 0, notifCalls = 0, soundCalls = 0;
        string? trayClickValue = null;
        var trayVm = new SettingsPanelViewModel(
            new UiSettings(),
            closeToTrayChanged: value => { if (value) closeTrayCalls++; },
            startInTrayChanged: value => { if (value) startInTrayCalls++; },
            trayClickChanged: value => trayClickValue = value,
            notificationsChanged: value => { if (!value) notifCalls++; },
            notificationSoundChanged: value => { if (value) soundCalls++; });
        Check(!trayVm.CloseToTray && !trayVm.StartInTray && trayVm.IsTrayClickWindow && !trayVm.IsTrayClickToggle &&
              trayVm.NotificationsEnabled && !trayVm.NotificationSound,
            "SettingsPanelViewModel defaults for tray and notifications");
        trayVm.SetCloseToTray(true);
        trayVm.SetStartInTray(true);
        trayVm.SetTrayClickAction("toggle");
        trayVm.SetNotificationsEnabled(false);
        trayVm.SetNotificationSound(true);
        Check(trayVm.CloseToTray && closeTrayCalls == 1 && trayVm.StartInTray && startInTrayCalls == 1 &&
              trayVm.IsTrayClickToggle && !trayVm.IsTrayClickWindow && trayClickValue == "toggle" &&
              !trayVm.NotificationsEnabled && notifCalls == 1 && trayVm.NotificationSound && soundCalls == 1 &&
              trayVm.WindowSizeFixedLabel == "ثابت",
            "SettingsPanelViewModel toggles tray behavior and notification settings");
        var traySaved = new UiSettings();
        trayVm.SaveTo(traySaved);
        Check(traySaved.CloseToTray && traySaved.StartInTray && traySaved.TrayClickAction == "toggle" &&
              !traySaved.NotificationsEnabled && traySaved.NotificationSound,
            "SettingsPanelViewModel saves tray behavior and notification settings");
        var trayReloaded = new SettingsPanelViewModel(traySaved);
        Check(trayReloaded.CloseToTray && trayReloaded.StartInTray && trayReloaded.IsTrayClickToggle &&
              !trayReloaded.NotificationsEnabled && trayReloaded.NotificationSound,
            "SettingsPanelViewModel restores tray behavior and notification settings");
        var trayTexts = new List<string>
        {
            trayVm.StartInTrayLabel, trayVm.StartInTrayNote, trayVm.CloseToTrayLabel, trayVm.CloseToTrayNote,
            trayVm.TrayClickLabel, trayVm.TrayClickWindowLabel, trayVm.TrayClickToggleLabel, trayVm.TrayClickNote,
            trayVm.NotificationsLabel, trayVm.NotificationsNote, trayVm.NotificationSoundLabel, trayVm.NotificationSoundNote,
        };
        Check(trayTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
            "Tray and notification settings texts contain no ZWNJ or Arabic letter forms");
        bool topCallback = true;
        int cardsCallbackCount = 0;
        var layoutVm = new SettingsPanelViewModel(
            new UiSettings { AlwaysOnTop = true },
            alwaysOnTopChanged: value => topCallback = value,
            cardsChanged: () => cardsCallbackCount++);
        Check(layoutVm.AlwaysOnTop && layoutVm.CardRows.Count == 5 &&
              layoutVm.CardRows[0].Key == "protection" && layoutVm.CardRows[0].Title == "محافظت و نشت" &&
              layoutVm.CardRows[1].Key == "server" && layoutVm.CardRows[1].Title == "سرور و IP" &&
              layoutVm.CardRows.All(r => r.IsVisible) &&
              !layoutVm.CardRows[0].CanMoveUp && layoutVm.CardRows[0].CanMoveDown &&
              layoutVm.CardRows[4].CanMoveUp && !layoutVm.CardRows[4].CanMoveDown,
            "SettingsPanelViewModel exposes card order rows and always-on-top");
        layoutVm.SetAlwaysOnTop(false);
        Check(!layoutVm.AlwaysOnTop && !topCallback && cardsCallbackCount == 0,
            "SettingsPanelViewModel always-on-top notifies the window");
        layoutVm.MoveCard("usage", -1);
        Check(layoutVm.CardRows[2].Key == "usage" && cardsCallbackCount == 1 &&
              layoutVm.CardRows[2].CanMoveUp && layoutVm.CardRows[2].CanMoveDown,
            "SettingsPanelViewModel moves cards up and down");
        layoutVm.SetCardVisible("ip", false);
        Check(!layoutVm.CardRows.Single(r => r.Key == "server").IsVisible && cardsCallbackCount == 2,
            "SettingsPanelViewModel hides a card and maps legacy ip alias to the merged server card");
        layoutVm.SetCardVisible("server", true);
        Check(layoutVm.CardRows.Single(r => r.Key == "server").IsVisible && cardsCallbackCount == 3,
            "SettingsPanelViewModel shows a hidden card");
        layoutVm.MoveCard("usage", -1);
        Check(layoutVm.CardRows[1].Key == "usage" && cardsCallbackCount == 4,
            "SettingsPanelViewModel moves a card toward the top");
        layoutVm.SetCardVisible("favorites", false);
        var layoutSaved = new UiSettings();
        layoutVm.SaveTo(layoutSaved);
        Check(layoutSaved.AlwaysOnTop == false && layoutSaved.HiddenCards.SequenceEqual(new[] { "favorites" }) &&
              layoutSaved.CardOrder[1] == "usage",
            "SettingsPanelViewModel saves card order and hidden cards");
        layoutVm.ResetCards();
        Check(layoutVm.CardRows.Select(r => r.Key).SequenceEqual(MiniCardLayout.DefaultOrder) &&
              layoutVm.CardRows.All(r => r.IsVisible) && cardsCallbackCount == 6,
            "SettingsPanelViewModel resets card order and visibility to defaults");

        var usageNow = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
        long oneGiB = 1024L * 1024L * 1024L;
        var usageFile = new UsageStatsFile();
        UsageStatsLogic.RecordBytes(usageFile, usageNow, 2 * oneGiB, 0);
        UsageStatsLogic.RecordBytes(usageFile, usageNow.AddDays(-1), oneGiB, 0);
        UsageStatsLogic.RecordBytes(usageFile, usageNow.AddDays(-500), oneGiB, 0);
        Check(usageFile.Days.ContainsKey(UsageStatsLogic.DayKey(usageNow)) &&
              usageFile.Days.ContainsKey(UsageStatsLogic.DayKey(usageNow.AddDays(-1))) &&
              !usageFile.Days.ContainsKey(UsageStatsLogic.DayKey(usageNow.AddDays(-500))),
            "UsageStatsLogic records daily traffic and prunes old days");
        var usageDayReport = UsageStatsLogic.BuildReport(usageFile, usageNow, UsageReportRange.Day);
        Check(usageDayReport.Rows.Count == 7 &&
              usageDayReport.TodayText == MainLogic.Ltr("2.0 GB") &&
              usageDayReport.WeekText == MainLogic.Ltr("2.0 GB") &&
              usageDayReport.MonthText == MainLogic.Ltr("3.0 GB") &&
              usageDayReport.Rows[0].Label == "امروز" && usageDayReport.Rows[0].Bytes == 2 * oneGiB &&
              usageDayReport.Rows[0].Percent == 100 && usageDayReport.Rows[0].ShareText == MainLogic.Ltr("67%") &&
              usageDayReport.Rows[1].Label == "دیروز" && usageDayReport.Rows[1].Bytes == oneGiB &&
              usageDayReport.Rows[1].Percent == 50 && usageDayReport.Rows[1].ShareText == MainLogic.Ltr("33%") &&
              usageDayReport.TotalText == MainLogic.Ltr("3.0 GB") &&
              usageDayReport.PeakLabel == "امروز" && usageDayReport.PeakText == MainLogic.Ltr("2.0 GB"),
            "UsageStatsLogic builds the daily report with totals, shares and peak");
        var usageWeekReport = UsageStatsLogic.BuildReport(usageFile, usageNow, UsageReportRange.Week);
        var usageMonthReport = UsageStatsLogic.BuildReport(usageFile, usageNow, UsageReportRange.Month);
        Check(usageWeekReport.Range == UsageReportRange.Week && usageWeekReport.Rows.Count == 7 &&
              usageWeekReport.Rows[0].Label == "هفته جاری" && usageWeekReport.Rows[0].Bytes == 2 * oneGiB &&
              usageWeekReport.Rows[1].Label == "هفته قبل" && usageWeekReport.Rows[1].Bytes == oneGiB &&
              usageMonthReport.Range == UsageReportRange.Month && usageMonthReport.Rows.Count == 6 &&
              usageMonthReport.Rows[0].Label == "این ماه" && usageMonthReport.Rows[0].Bytes == 3 * oneGiB &&
              usageMonthReport.Rows[1].Label == "ماه قبل",
            "UsageStatsLogic builds weekly and monthly reports");
        Check(UsageStatsLogic.StartOfWeekUtc(new DateTime(2026, 1, 11, 0, 0, 0, DateTimeKind.Utc)) ==
              new DateTime(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc) &&
              UsageStatsLogic.StartOfMonthUtc(new DateTime(2026, 1, 11, 0, 0, 0, DateTimeKind.Utc)) ==
              new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            "UsageStatsLogic starts weeks on Saturday and months on the first day");

        string usageDir = Path.Combine(Path.GetTempPath(), "PiaConfigUsageTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(usageDir);
        try
        {
            string usagePath = Path.Combine(usageDir, "usage.json");
            var tracker = new UsageStatsTracker(usagePath);
            var sampleNow = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
            var sessionA = sampleNow.AddMinutes(-5);
            var sessionB = sampleNow.AddMinutes(10);
            tracker.RecordSample(new TunnelStats { Available = true, RxBytes = 1000, TxBytes = 500 }, sessionA, sampleNow, forceSave: true);
            tracker.RecordSample(new TunnelStats { Available = true, RxBytes = 1500, TxBytes = 700 }, sessionA, sampleNow.AddSeconds(10), forceSave: true);
            tracker.RecordSample(new TunnelStats { Available = true, RxBytes = 300, TxBytes = 100 }, sessionA, sampleNow.AddSeconds(20), forceSave: true);
            tracker.RecordSample(new TunnelStats { Available = true, RxBytes = 4000, TxBytes = 100 }, sessionB, sampleNow.AddSeconds(30), forceSave: true);
            tracker.Flush();
            var savedUsage = UsageStatsStore.Load(usagePath);
            Check(savedUsage.Days[UsageStatsLogic.DayKey(sampleNow)].TotalBytes == 1500 + 700 + 400 + 4100,
                "UsageStatsTracker counts deltas, counter resets and new sessions");
            var trackerReloaded = new UsageStatsTracker(usagePath);
            trackerReloaded.RecordSample(new TunnelStats { Available = true, RxBytes = 4500, TxBytes = 250 }, sessionB, sampleNow.AddSeconds(40), forceSave: true);
            trackerReloaded.Flush();
            var afterReload = UsageStatsStore.Load(usagePath);
            Check(afterReload.Days[UsageStatsLogic.DayKey(sampleNow)].TotalBytes == 6700 + 650,
                "UsageStatsTracker restores its baseline from usage.json without double counting");
            trackerReloaded.RecordSample(new TunnelStats { Available = false, RxBytes = 9999, TxBytes = 9999 }, sessionB, sampleNow.AddSeconds(50));
            Check(UsageStatsStore.Load(usagePath).Days[UsageStatsLogic.DayKey(sampleNow)].TotalBytes == 7350,
                "UsageStatsTracker ignores unavailable tunnel stats");

            string vmUsagePath = Path.Combine(usageDir, "vm-usage.json");
            UsageStatsStore.Save(usageFile, vmUsagePath);
            var usageVm = new SettingsPanelViewModel(new UiSettings(), usagePath: vmUsagePath);
            usageVm.RefreshUsage(usageNow);
            Check(usageVm.IsUsageDay && usageVm.UsageTodayText == MainLogic.Ltr("2.0 GB") &&
                  usageVm.UsageWeekText == MainLogic.Ltr("2.0 GB") &&
                  usageVm.UsageMonthText == MainLogic.Ltr("3.0 GB") &&
                  usageVm.UsageRows.Count == 7 && usageVm.UsageTotalText == MainLogic.Ltr("3.0 GB") &&
                  usageVm.UsagePeakText.Contains("امروز") && usageVm.UsageFilePathText.Contains("vm-usage.json"),
                "SettingsPanelViewModel loads the real usage report from usage.json");
            usageVm.SetUsageRange(UsageReportRange.Week, usageNow);
            Check(usageVm.IsUsageWeek && !usageVm.IsUsageDay && usageVm.IsUsageMonth == false &&
                  usageVm.UsageRows[0].Label == "هفته جاری",
                "SettingsPanelViewModel switches the usage report range");
            usageVm.SetUsageRange(UsageReportRange.Month, usageNow);
            Check(usageVm.IsUsageMonth && usageVm.UsageRows.Count == 6 && usageVm.UsageRows[0].Label == "این ماه",
                "SettingsPanelViewModel shows the monthly usage report");
            Check(usageVm.ResetUsage() && !File.Exists(vmUsagePath) && !usageVm.ResetUsage() &&
                  usageVm.UsageTodayText == MainLogic.Ltr("0 B"),
                "SettingsPanelViewModel resets stored usage data");
            var usageTexts = new List<string>
            {
                usageVm.UsageNoteText, usageVm.UsageTimeRangeNote, usageVm.UsageTodayLabel,
                usageVm.UsageWeekLabel, usageVm.UsageMonthLabel, usageVm.UsageTotalLabel,
                usageVm.UsageAverageLabel, usageVm.UsagePeakLabelText, usageVm.UsageRangeLabel,
                usageVm.UsageDayLabel, usageVm.UsageWeekRangeLabel, usageVm.UsageMonthRangeLabel,
                usageVm.UsageResetLabel, usageVm.UsageResetToolTip,
                SettingsPanelViewModel.UsageResetConfirmMessage,
                SettingsPanelViewModel.UsageResetDoneMessage,
                SettingsPanelViewModel.UsageResetEmptyMessage,
                usageDayReport.Rows[0].Label, usageDayReport.Rows[1].Label,
                usageWeekReport.Rows[0].Label, usageWeekReport.Rows[1].Label,
                usageMonthReport.Rows[0].Label, usageMonthReport.Rows[1].Label,
            };
            Check(usageTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
                "Usage report texts contain no ZWNJ or Arabic letter forms");
        }
        finally
        {
            try { Directory.Delete(usageDir, true); } catch { }
        }

        string dataDir = Path.Combine(Path.GetTempPath(), "PiaConfigDataTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        try
        {
            var backupSource = new UiSettings
            {
                LastRegion = "tr",
                Favorites = new List<string> { "tr|Server-A" },
                RecentServers = new List<string> { "tr|Server-A" },
                CardOrder = new List<string> { "usage", "protection" },
                HiddenCards = new List<string> { "ip" },
                AlwaysOnTop = true,
                ThemeMode = "dark",
                SpeedTestSizeBytes = 50_000_000,
                FeatureFlags = new FeatureFlags { ScheduledRefresh = true },
            };
            string backupJson = DataMaintenanceService.BuildBackupJson(backupSource);
            var backupParsed = DataMaintenanceService.TryParseBackup(backupJson);
            Check(backupParsed.Ok && backupParsed.Settings is not null &&
                  backupParsed.Settings.LastRegion == "tr" &&
                  backupParsed.Settings.Favorites.SequenceEqual(new[] { "tr|Server-A" }) &&
                  backupParsed.Settings.CardOrder[0] == "usage" &&
                  backupParsed.Settings.HiddenCards.SequenceEqual(new[] { "server" }) &&
                  backupParsed.Settings.AlwaysOnTop && backupParsed.Settings.ThemeMode == "dark" &&
                  backupParsed.Settings.SpeedTestSizeBytes == 25_000_000 &&
                  backupParsed.Settings.FeatureFlags.ScheduledRefresh &&
                  !backupJson.Contains("password", StringComparison.OrdinalIgnoreCase) &&
                  !backupJson.Contains("token", StringComparison.OrdinalIgnoreCase) &&
                  !backupJson.Contains("credentials", StringComparison.OrdinalIgnoreCase),
                "DataMaintenanceService backup round trip excludes credentials and token");
            Check(!DataMaintenanceService.TryParseBackup("").Ok &&
                  !DataMaintenanceService.TryParseBackup("{bad").Ok &&
                  !DataMaintenanceService.TryParseBackup("{\"kind\":\"Other\"}").Ok &&
                  !DataMaintenanceService.TryParseBackup("{\"kind\":\"PiaConfigBackup\",\"version\":2,\"settings\":{}}").Ok &&
                  !DataMaintenanceService.TryParseBackup("{\"kind\":\"PiaConfigBackup\",\"version\":1}").Ok,
                "DataMaintenanceService rejects invalid or unsupported backups");
            string backupPath = Path.Combine(dataDir, "backup.json");
            bool backupWritten = DataMaintenanceService.WriteBackupFile(backupSource, backupPath, out _);
            bool backupRead = DataMaintenanceService.TryReadBackupFile(backupPath, out var fileParsed);
            bool missingRead = DataMaintenanceService.TryReadBackupFile(Path.Combine(dataDir, "missing.json"), out var missingParsed);
            Check(backupWritten && File.Exists(backupPath) &&
                  backupRead && fileParsed.Ok && fileParsed.Settings is not null &&
                  fileParsed.Settings.LastRegion == "tr" &&
                  !missingRead && !missingParsed.Ok && missingParsed.Error.Length > 0,
                "DataMaintenanceService writes and reads backup files");

            string diagnosticsFileName = DiagnosticReportService.BuildFileName(
                new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
            Check(diagnosticsFileName == "PiaConfig-diagnostics-20260102-030405.json",
                "DiagnosticReportService builds a timestamped report file name");
            var diagnosticResult = DiagnosticReportService.CaptureAsync(outLine =>
            {
                outLine("{\"app\":\"PiaConfig\"}");
                return Task.FromResult(0);
            }).GetAwaiter().GetResult();
            Check(diagnosticResult.Ok && diagnosticResult.Text.Contains("\"app\"") &&
                  diagnosticResult.Error.Length == 0,
                "DiagnosticReportService captures DiagnosticAsync output");
            var failedDiagnostic = DiagnosticReportService.CaptureAsync(_ => Task.FromResult(1)).GetAwaiter().GetResult();
            Check(!failedDiagnostic.Ok && failedDiagnostic.Error.Length > 0,
                "DiagnosticReportService reports a failed diagnostic run");
            string diagnosticPath = Path.Combine(dataDir, "report.json");
            Check(DiagnosticReportService.Save(diagnosticResult.Text, diagnosticPath, out _) &&
                  File.Exists(diagnosticPath) && File.ReadAllText(diagnosticPath).Contains("PiaConfig"),
                "DiagnosticReportService writes the report file");

            var resetPaths = DataFilePaths.ForDataDir(dataDir);
            SettingsStore.Save(backupSource, resetPaths.Settings);
            File.WriteAllText(resetPaths.Health, "{}");
            File.WriteAllText(resetPaths.Cache, "cache-data");
            File.WriteAllText(ServerListCache.MetaPathFor(resetPaths.Cache), "{}");
            File.WriteAllText(resetPaths.Usage, "{}");
            File.WriteAllText(resetPaths.Credentials, "cred-data");
            File.WriteAllText(resetPaths.Token, "tok-data");
            Directory.CreateDirectory(Path.GetDirectoryName(resetPaths.LogFile)!);
            File.WriteAllText(resetPaths.LogFile, "log-data");
            var resetResult = DataMaintenanceService.ResetData(resetPaths);
            var resetSettings = SettingsStore.Load(resetPaths.Settings);
            Check(resetResult.Ok && resetResult.DeletedFiles.Count == 4 &&
                  !File.Exists(resetPaths.Health) && !File.Exists(resetPaths.Cache) &&
                  !File.Exists(ServerListCache.MetaPathFor(resetPaths.Cache)) && !File.Exists(resetPaths.Usage) &&
                  resetSettings.LastRegion == "" && resetSettings.Favorites.Count == 0 &&
                  resetSettings.ThemeMode == "auto" && !resetSettings.AlwaysOnTop &&
                  File.Exists(resetPaths.Credentials) && File.ReadAllText(resetPaths.Credentials) == "cred-data" &&
                  File.Exists(resetPaths.Token) && File.ReadAllText(resetPaths.Token) == "tok-data" &&
                  File.Exists(resetPaths.LogFile) && File.ReadAllText(resetPaths.LogFile) == "log-data",
                "DataMaintenanceService resets settings and data while keeping credentials, token and logs");

            var settingsLoadTarget = new SettingsPanelViewModel(backupSource);
            settingsLoadTarget.LoadFrom(new UiSettings());
            Check(settingsLoadTarget.IsThemeAuto && !settingsLoadTarget.AlwaysOnTop &&
                  settingsLoadTarget.CardRows.All(r => r.IsVisible) &&
                  settingsLoadTarget.CardRows.Select(r => r.Key).SequenceEqual(MiniCardLayout.DefaultOrder) &&
                  settingsLoadTarget.IsSpeedSize15,
                "SettingsPanelViewModel reloads defaults after restore or reset");

            var dataTexts = new List<string>
            {
                settingsLoadTarget.BackupLabel, settingsLoadTarget.RestoreLabel,
                settingsLoadTarget.ResetDataLabel, settingsLoadTarget.DiagnosticLabel,
                settingsLoadTarget.DiagnosticToolTip, settingsLoadTarget.BackupRestoreSectionTitle,
                settingsLoadTarget.BackupToolTip, settingsLoadTarget.RestoreToolTip,
                settingsLoadTarget.ResetDataToolTip, settingsLoadTarget.BackupDialogTitle,
                settingsLoadTarget.RestoreDialogTitle, settingsLoadTarget.DiagnosticDialogTitle,
                settingsLoadTarget.BackupNote, SettingsPanelViewModel.BackupSavedMessage,
                SettingsPanelViewModel.BackupFailedMessage, SettingsPanelViewModel.RestoreConfirmMessage,
                SettingsPanelViewModel.RestoreDoneMessage, SettingsPanelViewModel.RestoreFailedMessage,
                SettingsPanelViewModel.ResetConfirmMessage, SettingsPanelViewModel.ResetDoneMessage,
                SettingsPanelViewModel.ResetFailedMessage, SettingsPanelViewModel.DiagnosticBusyMessage,
                SettingsPanelViewModel.DiagnosticSavedMessage, SettingsPanelViewModel.DiagnosticFailedMessage,
                backupParsed.Error, missingParsed.Error, diagnosticResult.Text, failedDiagnostic.Error,
            };
            Check(dataTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
                "Data maintenance texts contain no ZWNJ or Arabic letter forms");

            string? hotkeyRequest = null;
            int taskbarCallbackCount = 0;
            string? startupError = null;
            var integrationVm = new SettingsPanelViewModel(
                new UiSettings { Hotkey = "Ctrl+Alt+Q", TaskbarProgress = true, StartWithWindows = false },
                hotkeyChanged: value =>
                {
                    hotkeyRequest = value;
                    return value == "Ctrl+Alt+Z" ? "خطای ثبت" : null;
                },
                startWithWindowsChanged: _ => startupError,
                taskbarProgressChanged: _ => taskbarCallbackCount++);
            Check(integrationVm.Hotkey == "Ctrl+Alt+Q" && integrationVm.TaskbarProgress &&
                  !integrationVm.StartWithWindows,
                "SettingsPanelViewModel restores hotkey, taskbar and startup settings");
            Check(integrationVm.ApplyHotkey("ctrl+shift+f5") &&
                  integrationVm.Hotkey == "Ctrl+Shift+F5" && hotkeyRequest == "Ctrl+Shift+F5" &&
                  integrationVm.NoteText == integrationVm.HotkeySavedMessage,
                "SettingsPanelViewModel applies and normalizes a global hotkey");
            Check(!integrationVm.ApplyHotkey("bad") &&
                  integrationVm.Hotkey == "Ctrl+Shift+F5" &&
                  integrationVm.NoteText == integrationVm.HotkeyInvalidMessage &&
                  integrationVm.NoteTone == StatusTone.Error,
                "SettingsPanelViewModel rejects an invalid hotkey");
            Check(!integrationVm.ApplyHotkey("Ctrl+Alt+Z") &&
                  integrationVm.Hotkey == "Ctrl+Shift+F5" && integrationVm.NoteText == "خطای ثبت",
                "SettingsPanelViewModel keeps the previous hotkey when registration fails");
            Check(integrationVm.ApplyHotkey("") && integrationVm.Hotkey == "" &&
                  integrationVm.NoteText == integrationVm.HotkeyDisabledMessage,
                "SettingsPanelViewModel disables the global hotkey when cleared");
            integrationVm.SetTaskbarProgress(false);
            Check(!integrationVm.TaskbarProgress && taskbarCallbackCount == 1,
                "SettingsPanelViewModel taskbar progress toggles and notifies");
            startupError = "خطای اجرای خودکار";
            integrationVm.SetStartWithWindows(true);
            Check(!integrationVm.StartWithWindows && integrationVm.NoteText == "خطای اجرای خودکار" &&
                  integrationVm.NoteTone == StatusTone.Error,
                "SettingsPanelViewModel reverts start with Windows on failure");
            startupError = null;
            integrationVm.SetStartWithWindows(true);
            Check(integrationVm.StartWithWindows,
                "SettingsPanelViewModel enables start with Windows on success");
            var integrationSaved = new UiSettings();
            integrationVm.SaveTo(integrationSaved);
            Check(integrationSaved.Hotkey == "" && !integrationSaved.TaskbarProgress &&
                  integrationSaved.StartWithWindows,
                "SettingsPanelViewModel saves hotkey, taskbar and startup settings");
            var integrationTexts = new List<string>
            {
                integrationVm.HotkeyLabel, integrationVm.HotkeyNote, integrationVm.HotkeyApplyLabel,
                integrationVm.HotkeyInvalidMessage, integrationVm.HotkeySavedMessage,
                integrationVm.HotkeyDisabledMessage, integrationVm.StartWithWindowsLabel,
                integrationVm.StartWithWindowsNote, integrationVm.TaskbarProgressLabel,
                integrationVm.TaskbarProgressNote,
            };
            Check(integrationTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
                "Window integration texts contain no ZWNJ or Arabic letter forms");
            UiSettings? persistedHotkeySettings = null;
            SettingsPanelViewModel? persistenceVm = null;
            persistenceVm = new SettingsPanelViewModel(
                new UiSettings(),
                hotkeyChanged: value =>
                {
                    persistedHotkeySettings = new UiSettings();
                    persistenceVm!.SaveTo(persistedHotkeySettings);
                    return null;
                });
            Check(persistenceVm.ApplyHotkey("ctrl+alt+w") &&
                  persistedHotkeySettings is not null &&
                  persistedHotkeySettings.Hotkey == "Ctrl+Alt+W",
                "SettingsPanelViewModel updates the hotkey before saving it in the callback");

            Check(UpdateChecker.LatestReleaseUrl == "https://api.github.com/repositories/1509933922/releases/latest" &&
                  !UpdateChecker.LatestReleaseUrl.Contains("mohsensalar", StringComparison.OrdinalIgnoreCase),
                "UpdateChecker uses the numeric repository release endpoint without account name");
            Check(UpdateChecker.NormalizeVersion("v0.9.8") == "0.9.8" &&
                  UpdateChecker.NormalizeVersion(" 1.2.3-beta+abc ") == "1.2.3" &&
                  UpdateChecker.NormalizeVersion("bad") == "" &&
                  UpdateChecker.CompareVersions("0.9.8", "0.9.7") == 1 &&
                  UpdateChecker.CompareVersions("0.9.10", "0.9.9") == 1 &&
                  UpdateChecker.CompareVersions("v1.0.0", "1.0") == 0 &&
                  UpdateChecker.CompareVersions("0.9.6", "0.9.7") == -1,
                "UpdateChecker normalizes and compares versions");
            var updateAvailable = UpdateChecker.Evaluate("0.9.7", "v0.9.8", "https://example.test/release");
            var updateUpToDate = UpdateChecker.Evaluate("0.9.8", "v0.9.8", "https://example.test/release");
            var updateNoRelease = UpdateChecker.CheckAsync(
                "0.9.7", _ => Task.FromResult<UpdateReleaseInfo?>(null)).GetAwaiter().GetResult();
            var updateOffline = UpdateChecker.CheckAsync(
                "0.9.7", _ => throw new InvalidOperationException("offline")).GetAwaiter().GetResult();
            var updateInjected = UpdateChecker.CheckAsync(
                "0.9.7",
                _ => Task.FromResult<UpdateReleaseInfo?>(
                    new UpdateReleaseInfo("v0.9.8", "0.9.8", "https://example.test/release")))
                .GetAwaiter().GetResult();
            using var canceledUpdateCts = new CancellationTokenSource();
            canceledUpdateCts.Cancel();
            var updateCanceled = UpdateChecker.CheckAsync(
                "0.9.7",
                ct => Task.FromCanceled<UpdateReleaseInfo?>(canceledUpdateCts.Token),
                canceledUpdateCts.Token).GetAwaiter().GetResult();
            var updateInvalid = UpdateChecker.Evaluate("0.9.7", "not-a-version", null);
            Check(updateAvailable.Status == UpdateCheckStatus.UpdateAvailable &&
                  updateAvailable.CurrentVersion == "0.9.7" && updateAvailable.LatestVersion == "0.9.8" &&
                  updateAvailable.HtmlUrl == "https://example.test/release" &&
                  updateAvailable.Message.Contains(MainLogic.Ltr("v0.9.8")) &&
                  updateUpToDate.Status == UpdateCheckStatus.UpToDate &&
                  updateUpToDate.Message.Contains(MainLogic.Ltr("v0.9.8")) &&
                  updateNoRelease.Status == UpdateCheckStatus.NoRelease &&
                  updateNoRelease.Message.Length > 0 &&
                  updateOffline.Status == UpdateCheckStatus.Failed &&
                  updateOffline.Message.Contains("InvalidOperationException") &&
                  updateInjected.Status == UpdateCheckStatus.UpdateAvailable &&
                  updateCanceled.Status == UpdateCheckStatus.Failed &&
                  updateCanceled.Message.Contains("لغو") &&
                  updateInvalid.Status == UpdateCheckStatus.Failed,
                "UpdateChecker evaluates update, up-to-date, no-release and failure results");
            var updateVm = new SettingsPanelViewModel(new UiSettings());
            updateVm.BeginUpdateCheck();
            Check(updateVm.IsCheckingUpdate && !updateVm.CanCheckUpdate && updateVm.HasUpdateStatus &&
                  updateVm.UpdateStatusText == SettingsPanelViewModel.UpdateCheckingMessage &&
                  updateVm.UpdateStatusTone == StatusTone.Muted && !updateVm.HasUpdateReleaseUrl,
                "SettingsPanelViewModel shows update checking state");
            updateVm.ApplyUpdateResult(updateAvailable);
            Check(!updateVm.IsCheckingUpdate && updateVm.CanCheckUpdate &&
                  updateVm.HasUpdateReleaseUrl && updateVm.UpdateReleaseUrl == "https://example.test/release" &&
                  updateVm.UpdateStatusTone == StatusTone.Accent &&
                  updateVm.UpdateStatusText == updateAvailable.Message,
                "SettingsPanelViewModel shows an available update with its release link");
            updateVm.ApplyUpdateResult(updateUpToDate);
            Check(updateVm.UpdateStatusTone == StatusTone.Success && !updateVm.HasUpdateReleaseUrl &&
                  updateVm.UpdateStatusText == updateUpToDate.Message,
                "SettingsPanelViewModel shows the up-to-date result");
            updateVm.ApplyUpdateResult(updateOffline);
            Check(updateVm.UpdateStatusTone == StatusTone.Error &&
                  updateVm.UpdateStatusText == updateOffline.Message,
                "SettingsPanelViewModel shows an update check failure");
            updateVm.BeginUpdateCheck();
            updateVm.LoadFrom(new UiSettings());
            Check(!updateVm.IsCheckingUpdate && updateVm.CanCheckUpdate && !updateVm.HasUpdateStatus &&
                  !updateVm.HasUpdateReleaseUrl,
                "SettingsPanelViewModel clears the update result after restore or reset");
            var updateTexts = new List<string>
            {
                updateVm.CheckUpdateLabel, updateVm.UpdateOpenLabel,
                SettingsPanelViewModel.UpdateCheckingMessage,
                updateAvailable.Message, updateUpToDate.Message, updateNoRelease.Message,
                updateOffline.Message, updateInvalid.Message,
            };
            Check(updateTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
                "Update check texts contain no ZWNJ or Arabic letter forms");
        }
        finally
        {
            try { Directory.Delete(dataDir, true); } catch { }
        }
        Check(settingsVm.DataFolderText.Contains(AppPaths.DataDir) &&
              settingsVm.LogFileText.Contains("pia-config.log") &&
              settingsVm.VersionText.Contains(AppPaths.Version) &&
              settingsVm.ThirdPartyItems.Count >= 4,
            "SettingsPanelViewModel exposes data paths, app version and third-party items");
        Check(settingsVm.ThirdPartyItems.Any(i => i.Contains(MainLogic.Ltr("(GPL-2.0)"))) &&
              settingsVm.ThirdPartyItems.Any(i => i.Contains(MainLogic.Ltr("(SIL OFL)"))) &&
              settingsVm.ThirdPartyItems.Any(i => i.Contains(MainLogic.Ltr("(MIT)"))) &&
              settingsVm.ThirdPartyItems.All(i => i.Contains('\u200E')),
            "About third-party rows isolate Latin names and parentheses for RTL");

        var uiTexts = new List<string>
        {
            expiryText, AccountPanelService.MissingCredentialsMessage, AccountPanelService.LoggingInMessage,
            AccountPanelService.LoginSuccessMessage, AccountPanelService.SessionSuccessMessage,
            AccountPanelService.LogoutSuccessMessage, AccountPanelService.RenewBusyMessage,
            AccountPanelService.RenewSuccessMessage, AccountPanelService.RenewNoPasswordMessage,
            AccountPanelService.RenewClientMismatchMessage,
            AccountPanelService.RenewFailureMessage, AccountPanelService.RenewButtonText,
            AccountPanelService.RenewButtonToolTip, AccountPanelService.SessionExpiredMessage,
            AccountPanelService.DpapiNote,
            AccountPanelService.LoggedOutNote, AccountPanelService.SubscriptionNote,
            AccountPanelService.SubscriptionToolTip, AccountPanelService.SubscriptionBadge,
            AccountPanelService.SubscriptionOpenedMessage, AccountPanelService.SubscriptionOpenFailureMessage,
            PanelFeatureText.NotImplemented,
            eventsVm.EmptyStateText, EventsPanelViewModel.CopyEmptyText, EventsPanelViewModel.CopiedMessage,
            EventsPanelViewModel.CopyFailedMessage, EventsPanelViewModel.RefreshMessage,
            EventsPanelViewModel.DeleteOneMessage, EventsPanelViewModel.NothingToDeleteMessage,
            EventsPanelViewModel.NothingOldMessage, EventsPanelViewModel.AllDeletedMessage,
            EventsPanelViewModel.ClearConfirmMessage, eventsVm.CountText,
            settingsVm.ThemeNote, settingsVm.ScaleNote, settingsVm.CardsNote, settingsVm.SpeedUsageText,
            settingsVm.SpeedNote, settingsVm.DataNote, settingsVm.BackupNote, settingsVm.UsageNoteText,
            settingsVm.UsageTimeRangeNote, settingsVm.BypassNoteText, settingsVm.BypassBannerTitle,
            settingsVm.BypassBannerText, settingsVm.AboutNote, settingsVm.ThirdPartyTitle,
            settingsVm.ResetCardsLabel, settingsVm.AlwaysOnTopLabel, settingsVm.AlwaysOnTopNote,
        };
        uiTexts.AddRange(settingsVm.CardRows.Select(r => r.Title));
        uiTexts.AddRange(settingsVm.ThirdPartyItems);
        uiTexts.AddRange(settingsVm.AllFeatureRows.SelectMany(r => new[] { r.Title, r.Description, r.Badge, r.ToolTip, r.TrailingText }));
        uiTexts.AddRange(accountSubscriptionsForTest(account));
        Check(uiTexts.All(t => !t.Contains('\u200c') && !t.Contains('\u064a') && !t.Contains('\u0643')),
            "Account, events and settings UI texts contain no ZWNJ or Arabic letter forms");
    }

    private static IEnumerable<string> accountSubscriptionsForTest(AccountPanelViewModel account)
    {
        return new[]
        {
            account.LoggedInText, account.SessionExpiryText, account.MessageText, account.LoginButtonText,
            account.SessionButtonText, account.RenewButtonText, account.RenewButtonToolTip,
            account.UsernamePlaceholder, account.PasswordPlaceholder,
            account.DpapiNote, account.LoggedOutNote, account.SubscriptionNote, account.SubscriptionToolTip,
            account.SubscriptionBadge,
        };
    }

    private static MiniCardsUpdate MiniTestCardsUpdate(DateTimeOffset now, int favoriteCount = 1, bool highPing = false)
    {
        string latencyA = highPing ? MainLogic.Ltr("720 ms") : MainLogic.Ltr("120 ms");
        string latencyB = highPing ? MainLogic.Ltr("430 ms") : MainLogic.Ltr("220 ms");
        StatusTone toneA = highPing ? StatusTone.Error : StatusTone.Success;
        StatusTone toneB = highPing ? StatusTone.Accent : StatusTone.Accent;
        string nameA = "United States - Los Angeles 1";
        string nameB = "Netherlands - Amsterdam 1";
        var selected = new MiniSelectedServer(true, MainLogic.Ltr(nameA), "US",
            latencyA, toneA, true, false, MainLogic.Ltr(nameA), "متصل به", StatusTone.Success);
        var recent = new[]
        {
            new MiniServerTile(MainLogic.Ltr(nameA), MainLogic.Ltr("Los Angeles"), "US",
                latencyA, toneA, "us_california", "147.90.21.29", "Server-1", true,
                MainLogic.Ltr(nameA)),
            new MiniServerTile(MainLogic.Ltr(nameB), MainLogic.Ltr("Amsterdam"), "NL",
                latencyB, toneB, "nl_amsterdam", "1.2.3.4", "Server-2", false,
                MainLogic.Ltr(nameB)),
        };
        string[] favCountries = { "US", "NL", "DE", "TR", "GB", "CA", "FR", "JP", "SE", "CH", "IT", "ES" };
        string[] favRegions = { "us_california", "nl_amsterdam", "de_berlin", "tr", "uk_london", "ca_toronto", "fr_paris", "jp_tokyo", "se_stockholm", "ch_zurich", "it_rome", "es_madrid" };
        string[] favNames = { "United States - Los Angeles 1", "Netherlands - Amsterdam 1", "Germany - Berlin 1", "Turkey - Istanbul 1", "United Kingdom - London 1", "Canada - Toronto 1", "France - Paris 1", "Japan - Tokyo 1", "Sweden - Stockholm 1", "Switzerland - Zurich 1", "Italy - Rome 1", "Spain - Madrid 1" };
        var favorites = new List<MiniServerTile>();
        int count = Math.Clamp(favoriteCount, 1, 12);
        for (int i = 0; i < count; i++)
        {
            string name = favNames[i];
            string latency = highPing ? MainLogic.Ltr((680 + i * 45) + " ms") : MainLogic.Ltr((110 + i * 35) + " ms");
            StatusTone tone = highPing ? (i < 3 ? StatusTone.Accent : StatusTone.Error) : (i < 3 ? StatusTone.Success : StatusTone.Accent);
            favorites.Add(new MiniServerTile(MainLogic.Ltr(name), MainLogic.Ltr("City"), favCountries[i],
                latency, tone, favRegions[i], "203.0.113." + (i + 10), "Server-" + (i + 1), i == 0,
                MainLogic.Ltr(name)));
        }
        return new MiniCardsUpdate(
            selected,
            recent,
            favorites,
            "203.0.113.5",
            true,
            2 * 1024 * 1024,
            1024 * 1024,
            1.25,
            0.50,
            new[] { 0.0, 0.2, 0.4, 0.9, 0.6, 1.1, 0.8, 1.25 },
            true,
            true,
            MiniHomeCardsService.BuildProtectionToolTip());
    }

    private static void SaveWindowContent(System.Windows.Window window, string path)
    {
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        window.UpdateLayout();
        int width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        if (window.Content is System.Windows.Media.Visual contentVisual) bitmap.Render(contentVisual);
        else bitmap.Render(window);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void TestUpstreamTunnelDetection()
    {
        static AdapterInfo A(string name, int ifIndex, string status = "Up", string description = "TUN") =>
            new() { Name = name, Description = description, IfIndex = ifIndex, Status = status };
        var ethernet = A("Ethernet", 5, description: "Intel Ethernet");
        var tun0 = A("tun0", 27, description: "TAP-Windows Adapter V9");
        var pia = A(ServiceManager.TunnelName, 15);
        var hiddify = A("Hiddify", 20);
        var singBox = A("sing-box", 21);
        var downTun = A("tun1", 30, status: "Disconnected");

        var defaultEthernet = new PhysicalDefaultRoute { IfIndex = 5, NextHop = "192.168.1.1" };
        var defaultTun0 = new PhysicalDefaultRoute { IfIndex = 27, NextHop = "0.0.0.0" };
        var defaultPia = new PhysicalDefaultRoute { IfIndex = 15, NextHop = "0.0.0.0" };
        var defaultSingBox = new PhysicalDefaultRoute { IfIndex = 21, NextHop = "0.0.0.0" };
        var defaultDown = new PhysicalDefaultRoute { IfIndex = 30, NextHop = "0.0.0.0" };

        Check(NetworkOps.ActiveUpstreamTunnel(new[] { ethernet, tun0, pia }, defaultEthernet) is null,
            "ActiveUpstreamTunnel is null when the default route is on Ethernet");
        var viaTun = NetworkOps.ActiveUpstreamTunnel(new[] { ethernet, tun0, pia }, defaultTun0);
        Check(viaTun is not null && ReferenceEquals(viaTun, tun0) && viaTun.IfIndex == 27,
            "ActiveUpstreamTunnel returns the non-PIA tun0 adapter carrying the default route");
        Check(NetworkOps.ActiveUpstreamTunnel(new[] { ethernet, tun0, pia }, defaultPia) is null,
            "ActiveUpstreamTunnel is null when the default route is on PiaConfigTunnel");
        var multiple = NetworkOps.ActiveUpstreamTunnel(new[] { ethernet, hiddify, singBox, pia }, defaultSingBox);
        Check(multiple is not null && ReferenceEquals(multiple, singBox) && multiple.IfIndex == 21,
            "ActiveUpstreamTunnel picks the active TUN carrying the default route among several");
        Check(NetworkOps.ActiveUpstreamTunnel(new[] { ethernet, tun0, downTun }, defaultDown) is null,
            "ActiveUpstreamTunnel ignores a non-Up adapter");
        Check(NetworkOps.ActiveUpstreamTunnel(new[] { ethernet, tun0 }, null) is null &&
              NetworkOps.ActiveUpstreamTunnel(null, defaultTun0) is null &&
              NetworkOps.ActiveUpstreamTunnel(Array.Empty<AdapterInfo>(), defaultTun0) is null,
            "ActiveUpstreamTunnel handles missing adapters or default route");
    }

    private static void TestSessionRenewal()
    {
        int logins = 0;
        var vm = new MiniHomeViewModel("2.3.1", openLogin: () => logins++);
        vm.Update(MiniTestUpdate(sessionExpired: true));
        Check(vm.State == MiniConnectionState.Disconnected &&
              vm.HintText == AccountPanelService.SessionExpiredMessage &&
              vm.ShowGoToAccount && vm.GoToAccountCommand.CanExecute(null) &&
              vm.GoToAccountText == "رفتن به حساب" &&
              vm.GoToAccountToolTip.Contains("حساب"),
            "MiniHomeViewModel shows the session expiry message with the go-to-account action");
        vm.GoToAccountCommand.Execute(null);
        Check(logins == 1, "MiniHomeViewModel go-to-account command opens the account page");
        vm.Update(MiniTestUpdate(lastConnectCode: 1, lastError: "PC-1002", sessionExpired: true));
        Check(vm.State == MiniConnectionState.Error &&
              vm.HintText == AccountPanelService.SessionExpiredMessage && vm.ShowGoToAccount,
            "MiniHomeViewModel shows the session expiry message in error state");
        var connectedStatus = new QuickStatus
        {
            Connected = true,
            Region = "us_california",
            ServerIp = "147.90.21.29",
            ServerCn = "Server-1",
        };
        vm.Update(MiniTestUpdate(status: connectedStatus,
            connectedDisplayName: "United States - Los Angeles 1", sessionExpired: true));
        Check(vm.State == MiniConnectionState.Connected && !vm.ShowGoToAccount,
            "MiniHomeViewModel hides the expiry action while connected");

        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.WindowSize = "standard";
            baseSettings.SearchText = "";
            baseSettings.FavoritesOnly = false;
            baseSettings.SelectedCountryCode = "";
            SettingsStore.Save(baseSettings);

            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            var now = DateTimeOffset.UtcNow;
            window.ViewModel.Update(MiniTestUpdate(sessionExpired: true, nowUtc: now));
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var goToAccountButton = window.FindName("GoToAccountButton") as System.Windows.Controls.Button;
            var hintText = window.FindName("HintText") as System.Windows.Controls.TextBlock;
            Check(goToAccountButton is not null && hintText is not null &&
                  goToAccountButton.Visibility == System.Windows.Visibility.Visible &&
                  goToAccountButton.Content?.ToString() == "رفتن به حساب" &&
                  goToAccountButton.IsEnabled &&
                  goToAccountButton.Command is not null &&
                  hintText.Text == AccountPanelService.SessionExpiredMessage,
                "MiniHomeWindow shows the expiry message and rendered go-to-account button");
            if (goToAccountButton is not null && hintText is not null)
            {
                var hintRect = BoundsInWindow(hintText, window);
                var buttonRect = BoundsInWindow(goToAccountButton, window);
                Check(buttonRect.Width >= 70 && buttonRect.Height >= 24 &&
                      buttonRect.Top >= hintRect.Bottom - 0.5 &&
                      Math.Abs((buttonRect.Left + buttonRect.Width / 2) -
                               (hintRect.Left + hintRect.Width / 2)) <= 2,
                    "go-to-account button is centered below the expiry message with a real hit area");
            }
            else
            {
                Check(false, "go-to-account button is centered below the expiry message with a real hit area");
            }
            goToAccountButton?.Command?.Execute(null);
            window.UpdateLayout();
            Check(window.ViewModel.PanelOpen && window.ViewModel.IsAccountTab,
                "go-to-account button opens the account tab");

            window.AccountPanel.SyncLogin("tester", now.AddHours(-25), now);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var renewButton = window.FindName("AccountRenewButton") as System.Windows.Controls.Button;
            var logoutButton = window.FindName("AccountLogoutButton") as System.Windows.Controls.Button;
            var expiryText = window.FindName("AccountSessionExpiryText") as System.Windows.Controls.TextBlock;
            var subscriptionButton = window.FindName("AccountSubscriptionButton") as System.Windows.Controls.Button;
            Check(renewButton is not null && logoutButton is not null && expiryText is not null &&
                  renewButton.Content?.ToString() == "بروزرسانی اعتبار" &&
                  renewButton.ToolTip?.ToString() == AccountPanelService.RenewButtonToolTip &&
                  renewButton.IsEnabled &&
                  logoutButton.Content?.ToString() == "خروج از حساب" &&
                  expiryText.Text == "منقضی شده" &&
                  subscriptionButton is not null &&
                  subscriptionButton.Content?.ToString() == "باز کردن صفحه حساب PIA" &&
                  subscriptionButton.ToolTip?.ToString() == AccountPanelService.SubscriptionToolTip,
                "Account page shows the renew-credit button, keeps logout and renders the expired state");
            if (renewButton is not null && logoutButton is not null && expiryText is not null)
            {
                var expiryRect = BoundsInWindow(expiryText, window);
                var renewRect = BoundsInWindow(renewButton, window);
                var logoutRect = BoundsInWindow(logoutButton, window);
                Check(renewRect.Width >= 80 && renewRect.Height >= 24 &&
                      logoutRect.Width >= 80 && logoutRect.Height >= 24 &&
                      renewRect.Top >= expiryRect.Bottom - 0.5 &&
                      logoutRect.Top >= expiryRect.Bottom - 0.5 &&
                      Math.Abs(renewRect.Top - logoutRect.Top) <= 2,
                    "renew-credit and logout buttons sit below the expiry row on the same line");
            }
            else
            {
                Check(false, "renew-credit and logout buttons sit below the expiry row on the same line");
            }
        }
        catch (Exception ex)
        {
            Check(false, "session renewal test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestAutoTokenRenewal()
    {
        var now = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);
        Check(TokenRenewalPolicy.NeedsAutoRenew(null, now) &&
              TokenRenewalPolicy.NeedsAutoRenew(now.AddHours(-18).AddSeconds(-1), now) &&
              !TokenRenewalPolicy.NeedsAutoRenew(now.AddHours(-18), now) &&
              !TokenRenewalPolicy.NeedsAutoRenew(now.AddHours(-17), now) &&
              !TokenRenewalPolicy.NeedsAutoRenew(now.AddHours(1), now) &&
              TokenRenewalPolicy.AutoRenewAge == TimeSpan.FromHours(18),
            "TokenRenewalPolicy renews only a missing token or one older than 18 hours");

        Check(TokenRenewalPolicy.NextInterval(false, 5) == TimeSpan.FromHours(1) &&
              TokenRenewalPolicy.NextInterval(true, 1) == TimeSpan.FromMinutes(5) &&
              TokenRenewalPolicy.NextInterval(true, 2) == TimeSpan.FromMinutes(10) &&
              TokenRenewalPolicy.NextInterval(true, 3) == TimeSpan.FromMinutes(20) &&
              TokenRenewalPolicy.NextInterval(true, 4) == TimeSpan.FromMinutes(40) &&
              TokenRenewalPolicy.NextInterval(true, 5) == TimeSpan.FromMinutes(60) &&
              TokenRenewalPolicy.NextInterval(true, 0) == TimeSpan.FromMinutes(5) &&
              TokenRenewalPolicy.NextInterval(true, 12) == TimeSpan.FromMinutes(60),
            "TokenRenewalPolicy backs off exponentially on 429 up to 60 minutes");

        var skipped = SessionRenewalService.RenewAsync(
            null, _ => null, (_, _) => true, _ => true,
            (_, _) => Task.FromResult("never")).GetAwaiter().GetResult();
        Check(skipped.Outcome == SessionRenewalOutcome.Skipped,
            "SessionRenewalService skips renewal without credentials");

        bool fetched = false;
        var guidance = SessionRenewalService.RenewAsync(
            new Credentials("user1", ""),
            _ => null,
            (_, _) => true, _ => true,
            (_, _) => { fetched = true; return Task.FromResult("token"); }).GetAwaiter().GetResult();
        Check(guidance.Outcome == SessionRenewalOutcome.NeedsGuidance &&
              guidance.Plan == AccountPanelService.AccountRenewalPlan.NoPasswordNoClientSession &&
              guidance.GuidanceMessage == AccountPanelService.RenewNoPasswordMessage && !fetched,
            "SessionRenewalService shows account-page guidance when no password and no PIA client session");

        var mismatch = SessionRenewalService.RenewAsync(
            new Credentials("user1", ""),
            _ => new PiaClientSession.SessionInfo("other", "client-token"),
            (_, _) => true, _ => true,
            (_, _) => Task.FromResult("token")).GetAwaiter().GetResult();
        Check(mismatch.Outcome == SessionRenewalOutcome.NeedsGuidance &&
              mismatch.Plan == AccountPanelService.AccountRenewalPlan.ClientSessionMismatch &&
              mismatch.GuidanceMessage == AccountPanelService.RenewClientMismatchMessage,
            "SessionRenewalService shows guidance when the PIA client session belongs to another account");

        string savedUser = "", savedToken = "", savedSession = "";
        bool clientFetch = false;
        var client = SessionRenewalService.RenewAsync(
            new Credentials("user1", ""),
            _ => new PiaClientSession.SessionInfo("User1", "client-token"),
            (u, t) => { savedUser = u; savedToken = t; return true; },
            u => { savedSession = u; return true; },
            (_, _) => { clientFetch = true; return Task.FromResult("token"); }).GetAwaiter().GetResult();
        Check(client.Outcome == SessionRenewalOutcome.Renewed &&
              client.Plan == AccountPanelService.AccountRenewalPlan.ClientSession &&
              savedUser == "User1" && savedToken == "client-token" && savedSession == "User1" && !clientFetch,
            "SessionRenewalService renews from the matching PIA client session without a network request");

        string fetchUser = "", fetchPass = "";
        var passwordRenew = SessionRenewalService.RenewAsync(
            new Credentials("user1", "pass1"),
            _ => new PiaClientSession.SessionInfo("user1", "client-token"),
            (_, _) => true, _ => true,
            (u, p) => { fetchUser = u; fetchPass = p; return Task.FromResult("secret-token-value"); }).GetAwaiter().GetResult();
        Check(passwordRenew.Outcome == SessionRenewalOutcome.Renewed &&
              passwordRenew.Plan == AccountPanelService.AccountRenewalPlan.Password &&
              fetchUser == "user1" && fetchPass == "pass1" &&
              !passwordRenew.ToString().Contains("secret-token-value"),
            "SessionRenewalService renews with the stored password and keeps the token out of the result");

        var rateLimited = SessionRenewalService.RenewAsync(
            new Credentials("user1", "pass1"),
            _ => null, (_, _) => true, _ => true,
            (_, _) => Task.FromException<string>(new PiaStepException("PC-2003", "token request failed: rate limited on all endpoints", null, rateLimited: true)))
            .GetAwaiter().GetResult();
        var failed = SessionRenewalService.RenewAsync(
            new Credentials("user1", "pass1"),
            _ => null, (_, _) => true, _ => true,
            (_, _) => Task.FromException<string>(new PiaStepException("PC-2003", "token request failed on all endpoints")))
            .GetAwaiter().GetResult();
        var genericFailure = SessionRenewalService.RenewAsync(
            new Credentials("user1", "pass1"),
            _ => null, (_, _) => true, _ => true,
            (_, _) => Task.FromException<string>(new InvalidOperationException("boom")))
            .GetAwaiter().GetResult();
        Check(rateLimited.Outcome == SessionRenewalOutcome.RateLimited && rateLimited.ErrorCode == "PC-2003" &&
              failed.Outcome == SessionRenewalOutcome.Failed && failed.ErrorCode == "PC-2003" &&
              genericFailure.Outcome == SessionRenewalOutcome.Failed && genericFailure.ErrorCode == "PC-8100" &&
              UserMessages.LoginFailure(new PiaStepException("PC-2003", "token request failed: rate limited on all endpoints", null, rateLimited: true)).Contains("محدود") &&
              new PiaStepException("PC-2003", "x").RateLimited == false,
            "SessionRenewalService reports rate-limited, failed and generic failures separately");

        var mutexBusy = SessionRenewalService.RenewCoordinatedAsync(
            new Credentials("user1", "pass1"),
            _ => null, (_, _) => true, _ => true,
            (_, _) => Task.FromResult("token"),
            waitForGate: false, operationMutexTimeoutMs: 100,
            acquireOperationMutex: _ => null).GetAwaiter().GetResult();
        Check(mutexBusy.Outcome == SessionRenewalOutcome.Busy,
            "SessionRenewalService reports Busy when the operation mutex is held");

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string> SlowFetch(string u, string p)
        {
            started.TrySetResult(true);
            await release.Task.ConfigureAwait(false);
            return "token";
        }
        var first = SessionRenewalService.RenewCoordinatedAsync(
            new Credentials("user1", "pass1"), _ => null, (_, _) => true, _ => true, SlowFetch,
            waitForGate: false, operationMutexTimeoutMs: 100,
            acquireOperationMutex: _ => new MemoryStream());
        started.Task.GetAwaiter().GetResult();
        var concurrentAuto = SessionRenewalService.RenewCoordinatedAsync(
            new Credentials("user1", "pass1"), _ => null, (_, _) => true, _ => true, SlowFetch,
            waitForGate: false, operationMutexTimeoutMs: 100,
            acquireOperationMutex: _ => new MemoryStream());
        var waitingManual = SessionRenewalService.RenewCoordinatedAsync(
            new Credentials("user1", "pass1"), _ => null, (_, _) => true, _ => true,
            (_, _) => Task.FromResult("token"),
            waitForGate: true, operationMutexTimeoutMs: 100,
            acquireOperationMutex: _ => new MemoryStream());
        Check(concurrentAuto.GetAwaiter().GetResult().Outcome == SessionRenewalOutcome.Busy &&
              !waitingManual.IsCompleted,
            "SessionRenewalService serializes automatic and manual renewals");
        release.TrySetResult(true);
        Check(first.GetAwaiter().GetResult().Outcome == SessionRenewalOutcome.Renewed &&
              waitingManual.GetAwaiter().GetResult().Outcome == SessionRenewalOutcome.Renewed,
            "SessionRenewalService completes the queued manual renewal after the background renewal");
    }

    private static void TestMiniHomeWindow()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.TaskbarProgress = true;
            baseSettings.StartWithWindows = false;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.TrayClickAction = "window";
            baseSettings.NotificationsEnabled = true;
            baseSettings.NotificationSound = false;
            baseSettings.WindowSize = "standard";
            baseSettings.ShowSnooze = true;
            SettingsStore.Save(baseSettings);
            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            var windowIconShapes = FindVisualChildren<IconPath>(window).ToList();
            var anyPlainPath = FindVisualChildren<System.Windows.Shapes.Path>(window).Any();
            var windowFlags = FindVisualChildren<FlagIcon>(window).ToList();
            Check(windowIconShapes.Count > 0 && !anyPlainPath &&
                  windowFlags.Count > 0 && windowFlags.All(f => f.FlowDirection == System.Windows.FlowDirection.LeftToRight),
                "Every icon and flag in MiniHomeWindow uses the central non-mirroring controls");
            Check(window.Title == "PiaConfig" && window.FlowDirection == System.Windows.FlowDirection.RightToLeft,
                "MiniHomeWindow title and RTL layout");
            Check(System.Windows.Media.TextOptions.GetTextFormattingMode(window) == System.Windows.Media.TextFormattingMode.Ideal,
                "MiniHomeWindow uses Ideal text formatting");
            Check(window.Width == MiniHomeWindow.MiniWindowWidth && window.Height == MiniHomeWindow.MiniWindowHeight &&
                  window.MinWidth == MiniHomeWindow.MiniWindowWidth && window.MaxWidth == MiniHomeWindow.MiniWindowWidth &&
                  window.MinHeight == MiniHomeWindow.MiniWindowHeight && window.MaxHeight == MiniHomeWindow.MiniWindowHeight &&
                  window.ResizeMode == System.Windows.ResizeMode.NoResize,
                "MiniHomeWindow uses the fixed 312x312 Mini Home size");
            var maximize = window.FindName("MaximizeButton") as System.Windows.Controls.Button;
            Check(maximize is not null && !maximize.IsEnabled, "MiniHomeWindow maximize button is disabled in Mini Home");
            var title = window.FindName("TitleText") as System.Windows.Controls.TextBlock;
            var status = window.FindName("StatusText") as System.Windows.Controls.TextBlock;
            Check(title is not null && status is not null && title.Text == "PiaConfig" &&
                  title.HorizontalAlignment == System.Windows.HorizontalAlignment.Center &&
                  ReferenceEquals(title.Style, status.Style) &&
                  Math.Abs(title.FontSize - 13.5) < 0.01 &&
                  title.FontWeight == System.Windows.FontWeights.Bold,
                "MiniHomeWindow centers PiaConfig at the Mini Home font size and shares the status colour style");
            if (title is not null)
            {
                var titleBounds = BoundsInWindow(title, window);
                Check(Math.Abs(titleBounds.Top + titleBounds.Height / 2 - 23) <= 1.0,
                    "MiniHomeWindow title is vertically centered in the 46px title bar");
            }
            var panelButton = window.FindName("PanelButton") as System.Windows.Controls.Button;
            var layoutButton = window.FindName("CardsLayoutButton") as System.Windows.Controls.Button;
            var themeToggleButton = window.FindName("ThemeToggleButton") as System.Windows.Controls.Button;
            Check(panelButton is not null && !string.IsNullOrEmpty(panelButton.Command?.ToString()) &&
                  panelButton.Content is System.Windows.Controls.StackPanel &&
                  System.Windows.Automation.AutomationProperties.GetName(panelButton) == "پنل" &&
                  layoutButton is not null && themeToggleButton is not null &&
                  window.WindowStyle == System.Windows.WindowStyle.None,
                "MiniHomeWindow title bar has panel, cards layout and theme buttons without native caption");
            var minimizeButton = window.FindName("MinimizeButton") as System.Windows.Controls.Button;
            var closeButton = window.FindName("CloseButton") as System.Windows.Controls.Button;
            Check(panelButton is not null && layoutButton is not null && themeToggleButton is not null &&
                  minimizeButton is not null && maximize is not null && closeButton is not null &&
                  new[] { panelButton, layoutButton, themeToggleButton, minimizeButton, maximize, closeButton }
                      .All(b => System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(b)),
                "MiniHomeWindow title bar buttons are clickable inside the window chrome");
            var leftStack = panelButton is null ? null : System.Windows.Media.VisualTreeHelper.GetParent(panelButton) as System.Windows.Controls.StackPanel;
            var rightStack = minimizeButton is null ? null : System.Windows.Media.VisualTreeHelper.GetParent(minimizeButton) as System.Windows.Controls.StackPanel;
            var rootGrid = window.FindName("Root") as System.Windows.Controls.Grid;
            Check(leftStack is not null && leftStack.FlowDirection == System.Windows.FlowDirection.LeftToRight &&
                  panelButton is not null && layoutButton is not null && themeToggleButton is not null &&
                  leftStack.Children.IndexOf(panelButton) == 0 &&
                  leftStack.Children.IndexOf(layoutButton) == 1 &&
                  leftStack.Children.IndexOf(themeToggleButton) == 2,
                "MiniHomeWindow title bar orders Panel, layout and theme buttons left to right");
            if (leftStack is not null && rightStack is not null && rootGrid is not null && title is not null)
            {
                double titleLeft = (rootGrid.ActualWidth - title.ActualWidth) / 2;
                double leftEnd = leftStack.Margin.Left + leftStack.ActualWidth;
                double rightStart = rootGrid.ActualWidth - rightStack.Margin.Right - rightStack.ActualWidth;
                Check(titleLeft >= leftEnd + 0.5 && titleLeft + title.ActualWidth <= rightStart - 0.5,
                    "Mini Home centered title stays clear of the title bar buttons");
            }
            var arrowGlyph = window.FindName("CardsArrowGlyph") as IconPath;
            var arrowRotate = arrowGlyph?.RenderTransform as System.Windows.Media.RotateTransform;
            var arrowGeometry = arrowGlyph?.Data?.GetFlattenedPathGeometry();
            bool arrowApexAtBottom = false;
            if (arrowGeometry is not null)
            {
                foreach (var figure in arrowGeometry.Figures)
                {
                    var points = new List<System.Windows.Point> { figure.StartPoint };
                    foreach (var segment in figure.Segments)
                    {
                        if (segment is System.Windows.Media.LineSegment line) points.Add(line.Point);
                        else if (segment is System.Windows.Media.PolyLineSegment poly) points.AddRange(poly.Points);
                    }
                    if (points.Any(p => Math.Abs(p.X - 9) < 0.1 && p.Y >= 10)) arrowApexAtBottom = true;
                }
            }
            Check(MiniHomeWindow.CardsArrowAngle(false) == 0 && MiniHomeWindow.CardsArrowAngle(true) == 180 &&
                  arrowGlyph is not null && arrowRotate is not null && Math.Abs(arrowRotate.Angle) < 0.01 &&
                  arrowApexAtBottom,
                "Footer cards arrow points down when closed and flips up when open");
            var originalTheme = window.SettingsPanel.ThemeMode;
            bool wasDark = UiTheme.ResolveThemeMode(originalTheme) == UiThemeMode.Dark;
            themeToggleButton?.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            window.UpdateLayout();
            string toggledTheme = wasDark ? "light" : "dark";
            Check(window.SettingsPanel.ThemeMode == toggledTheme &&
                  SettingsStore.Load().ThemeMode == toggledTheme &&
                  themeToggleButton?.ToolTip?.ToString() == (toggledTheme == "dark" ? "تم روز" : "تم شب"),
                "Theme toggle button click switches and persists the theme");
            window.SettingsPanel.SetThemeMode(originalTheme);
            window.UpdateLayout();
            var cards = window.FindName("CardsArrowButton") as System.Windows.Controls.Button;
            Check(cards is not null && cards.IsEnabled && cards.Command is not null &&
                  cards.ToolTip?.ToString() == "نمایش کارت ها",
                "MiniHomeWindow cards arrow is enabled and toggles cards");
            var snooze = window.FindName("SnoozeButton") as System.Windows.Controls.Button;
            Check(snooze is not null && !snooze.IsEnabled &&
                  snooze.ToolTip?.ToString() == "برای فعال شدن توقف موقت، آن را در تنظیمات » اتصال روشن کنید.",
                "MiniHomeWindow snooze button is disabled with a settings hint when the snooze flag is off");
            var version = window.FindName("VersionText") as System.Windows.Controls.TextBlock;
            Check(version is not null && version.Text == "نسخه " + MainLogic.Ltr(AppPaths.Version) &&
                  version.HorizontalAlignment == System.Windows.HorizontalAlignment.Left,
                "MiniHomeWindow shows the app version bottom-left");
            var cardsPanel = window.FindName("CardsPanel") as System.Windows.Controls.Panel;
            var panelHost = window.FindName("PanelHost") as System.Windows.Controls.Border;
            Check(cardsPanel is not null && cardsPanel.Visibility == System.Windows.Visibility.Collapsed &&
                  panelHost is not null && panelHost.Visibility == System.Windows.Visibility.Collapsed,
                "MiniHomeWindow starts without cards or panel");
            var protectionCard = window.FindName("ProtectionCard") as System.Windows.Controls.Border;
            var selectedCard = window.FindName("SelectedCard") as System.Windows.Controls.Border;
            var themeResources = window.Resources.MergedDictionaries[0];
            var baseStyles = themeResources.MergedDictionaries[1];
            Check(ReferenceEquals(window.TryFindResource(typeof(System.Windows.Controls.ToolTip)),
                    baseStyles[typeof(System.Windows.Controls.ToolTip)]),
                "MiniHomeWindow uses the shared ThemeBase tooltip style without a duplicate local style");
            var recentCard = window.FindName("RecentCard") as System.Windows.Controls.Border;
            var trafficCard = window.FindName("TrafficCard") as System.Windows.Controls.Border;
            var favoritesCard = window.FindName("FavoritesCard") as System.Windows.Controls.Border;
            Check(cardsPanel is not null && cardsPanel.Children.Count == 5 &&
                  ReferenceEquals(cardsPanel.Children[0], protectionCard) &&
                  ReferenceEquals(cardsPanel.Children[1], selectedCard) &&
                  ReferenceEquals(cardsPanel.Children[2], recentCard) &&
                  ReferenceEquals(cardsPanel.Children[3], trafficCard) &&
                  ReferenceEquals(cardsPanel.Children[4], favoritesCard) &&
                  new[] { protectionCard, selectedCard, recentCard, trafficCard, favoritesCard }
                      .All(c => c is not null && c.Visibility == System.Windows.Visibility.Visible) &&
                  window.FindName("IpCard") is null &&
                  !window.Topmost,
                "MiniHomeWindow merges the IP card into the server card and applies default card order");
            var favoritesList = window.FindName("FavoritesList") as System.Windows.Controls.ItemsControl;
            var favoritesTestButton = window.FindName("FavoritesTestButton") as System.Windows.Controls.Button;
            var serverCompareButton = window.FindName("ServerCompareButton") as System.Windows.Controls.Button;
            Check(favoritesList is not null &&
                  ReferenceEquals(favoritesList.ItemsSource, window.ViewModel.FavoriteSlots) &&
                  window.ViewModel.FavoriteSlots.Count == MainLogic.HomeFavoriteSlotCount &&
                  window.ViewModel.FavoriteSlots.All(s => s.IsEmpty && s.LatencyShortText == "+") &&
                  favoritesTestButton is not null &&
                  favoritesTestButton.Content?.ToString() == "تست پینگ" &&
                  favoritesTestButton.ToolTip?.ToString() == "تست سلامت علاقه مندی ها" &&
                  favoritesTestButton.IsEnabled == window.ViewModel.HasFavoriteServers &&
                  serverCompareButton is not null &&
                  serverCompareButton.Content?.ToString() == "مقایسه",
                "MiniHomeWindow favorites card binds twelve fixed slots and the enabled favorites health test button");
            var alwaysOnTopCheckBox = window.FindName("SettingsAlwaysOnTopCheckBox") as System.Windows.Controls.CheckBox;
            var cardsList = window.FindName("SettingsCardsList") as System.Windows.Controls.ItemsControl;
            var resetCardsButton = window.FindName("SettingsResetCardsButton") as System.Windows.Controls.Button;
            var resetExitChoiceButton = window.FindName("SettingsResetExitChoiceButton") as System.Windows.Controls.Button;
            Check(alwaysOnTopCheckBox is not null && cardsList is not null && resetCardsButton is not null &&
                  resetCardsButton.Content?.ToString() == window.SettingsPanel.ResetCardsLabel &&
                  resetExitChoiceButton is not null &&
                  resetExitChoiceButton.Content?.ToString() == window.SettingsPanel.ResetExitChoiceLabel &&
                  window.SettingsPanel.ExitChoiceLabel.Contains("خروج"),
                "MiniHomeWindow settings appearance controls exist for cards and always-on-top");
            window.SettingsPanel.SetAlwaysOnTop(true);
            window.UpdateLayout();
            Check(window.Topmost && SettingsStore.Load().AlwaysOnTop,
                "MiniHomeWindow always-on-top toggles and persists");
            window.SettingsPanel.SetAlwaysOnTop(false);
            window.UpdateLayout();

            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var connected = new QuickStatus
            {
                Connected = true,
                Region = "us_california",
                ServerIp = "147.90.21.29",
                ServerCn = "Server-1",
                StartedAtUtc = now,
            };
            window.ViewModel.Update(MiniTestUpdate(status: connected,
                connectedDisplayName: "United States - Los Angeles 1", nowUtc: now));
            window.UpdateLayout();
            var power = window.FindName("PowerButton") as System.Windows.Controls.Button;
            var serverName = window.FindName("ServerText") as System.Windows.Controls.TextBlock;
            Check(power is not null && power.Width == 105 && power.Height == 105,
                "MiniHomeWindow keeps the connected power button at the same 105px size");
            var powerStyle = window.FindResource("MiniPowerStyle") as System.Windows.Style;
            Check(powerStyle is not null &&
                  powerStyle.Setters.OfType<System.Windows.Setter>().Any(s =>
                      s.Property == System.Windows.FrameworkElement.WidthProperty && Equals(s.Value, 105.0)) &&
                  powerStyle.Setters.OfType<System.Windows.Setter>().Any(s =>
                      s.Property == System.Windows.FrameworkElement.HeightProperty && Equals(s.Value, 105.0)) &&
                  powerStyle.Setters.OfType<System.Windows.Setter>().Any(s =>
                      s.Property == System.Windows.Controls.Border.BorderThicknessProperty &&
                      s.Value is System.Windows.Thickness border && Math.Abs(border.Left - 6) < 0.01),
                "MiniHomeWindow uses a larger bolder power button and ring");
            Check(serverName is not null && serverName.FontSize == 14 &&
                  serverName.FontWeight == System.Windows.FontWeights.SemiBold,
                "MiniHomeWindow shows the connected server name in the stronger style");

            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            var cardsSpec = MiniHomeLayout.Compute(true, false, System.Windows.SystemParameters.VirtualScreenWidth, System.Windows.SystemParameters.VirtualScreenHeight);
            Check(window.ViewModel.CardsExpanded && !window.ViewModel.PanelOpen && window.ViewModel.ShowCards &&
                  window.ResizeMode == System.Windows.ResizeMode.CanResize && maximize.IsEnabled &&
                  cardsPanel.Visibility == System.Windows.Visibility.Visible &&
                  panelHost.Visibility == System.Windows.Visibility.Collapsed &&
                  Math.Abs(window.Width - cardsSpec.Width) < 0.5 && Math.Abs(window.Height - cardsSpec.Height) < 0.5 &&
                  double.IsPositiveInfinity(window.MaxWidth) && double.IsPositiveInfinity(window.MaxHeight) &&
                  title is not null && Math.Abs(title.FontSize - 15) < 0.01,
                "MiniHomeWindow expands to cards view with resizable maximize-enabled window and 15px title");

            var smallCardTexts = FindVisualChildren<System.Windows.Controls.TextBlock>(window)
                .Where(t => t.Text is "دانلود کل" or "آپلود کل" or "ترافیک لحظه ای")
                .ToList();
            Check(smallCardTexts.Count >= 3 && smallCardTexts.All(t => t.FontSize >= 11.5) &&
                  version is not null && version.FontSize >= 11.5,
                "MiniHomeWindow card, traffic and footer small text uses readable sizes without clipping");
            var sparkline = FindVisualChildren<Sparkline>(trafficCard).FirstOrDefault();
            var speedLabels = FindVisualChildren<System.Windows.Controls.TextBlock>(trafficCard)
                .Where(t => (t.Text == window.ViewModel.DownloadSpeedText || t.Text == window.ViewModel.UploadSpeedText) &&
                            System.Windows.Media.VisualTreeHelper.GetParent(t) is System.Windows.Controls.StackPanel parent &&
                            parent.Orientation == System.Windows.Controls.Orientation.Horizontal)
                .ToList();
            Check(trafficCard is not null && sparkline is not null && double.IsNaN(sparkline.Width) &&
                  sparkline.HorizontalAlignment == System.Windows.HorizontalAlignment.Stretch &&
                  sparkline.ActualWidth > 86 &&
                  speedLabels.Count == 2 && speedLabels.All(t => t.FontSize >= 12) &&
                  window.TryFindResource("CompactContextMenuStyle") is System.Windows.Style,
                "Traffic card keeps numbers next to the label, fills with the sparkline and sizes its menu to the text");

            window.SettingsPanel.SetCardVisible("usage", false);
            window.UpdateLayout();
            var reducedHeight = MiniCardLayout.ComputeCardsHeight(new[] { "usage" });
            var reducedSpec = MiniHomeLayout.Compute(
                true, false, System.Windows.SystemParameters.VirtualScreenWidth,
                System.Windows.SystemParameters.VirtualScreenHeight, reducedHeight);
            Check(trafficCard is not null && trafficCard.Visibility == System.Windows.Visibility.Collapsed &&
                  Math.Abs(window.Height - reducedSpec.Height) < 0.5 &&
                  SettingsStore.Load().HiddenCards.Contains("usage"),
                "MiniHomeWindow hides a card and lowers the cards window height");
            window.SettingsPanel.MoveCard("favorites", -1);
            window.UpdateLayout();
            Check(cardsPanel.Children.Count == 5 &&
                  ReferenceEquals(cardsPanel.Children[3], favoritesCard) &&
                  ReferenceEquals(cardsPanel.Children[4], trafficCard) &&
                  SettingsStore.Load().CardOrder[3] == "favorites",
                "MiniHomeWindow reorders cards and persists the order");
            window.SettingsPanel.ResetCards();
            window.UpdateLayout();
            Check(cardsPanel.Children.Count == 5 &&
                  ReferenceEquals(cardsPanel.Children[3], trafficCard) &&
                  ReferenceEquals(cardsPanel.Children[4], favoritesCard) &&
                  trafficCard.Visibility == System.Windows.Visibility.Visible &&
                  Math.Abs(window.Height - cardsSpec.Height) < 0.5 &&
                  SettingsStore.Load().HiddenCards.Count == 0,
                "MiniHomeWindow resets card layout and restores default height");

            window.ViewModel.PanelCommand.Execute(null);
            window.UpdateLayout();
            var panelSpec = MiniHomeLayout.Compute(false, true, System.Windows.SystemParameters.VirtualScreenWidth, System.Windows.SystemParameters.VirtualScreenHeight);
            Check(window.ViewModel.PanelOpen && window.ViewModel.IsServersTab &&
                  panelHost.Visibility == System.Windows.Visibility.Visible &&
                  cardsPanel.Visibility == System.Windows.Visibility.Visible &&
                  Math.Abs(window.Width - panelSpec.Width) < 0.5 && Math.Abs(window.Height - panelSpec.Height) < 0.5 &&
                  title is not null && Math.Abs(title.FontSize - 15) < 0.01,
                "MiniHomeWindow opens the panel beside the cards");
            var footerBar = window.FindName("FooterBar") as System.Windows.Controls.Border;
            Check(footerBar is not null && rootGrid is not null &&
                  ReferenceEquals(System.Windows.Media.VisualTreeHelper.GetParent(footerBar), rootGrid) &&
                  System.Windows.Controls.Grid.GetRow(footerBar) == 2 &&
                  Math.Abs(footerBar.ActualWidth - rootGrid.ActualWidth) < 0.5 &&
                  footerBar.ActualHeight >= 37,
                "MiniHomeWindow footer is one global bar across panel mode");
            var serversContent = window.FindName("ServersContent") as System.Windows.Controls.Grid;
            var serverList = window.FindName("ServerList") as System.Windows.Controls.ListBox;
            Check(serversContent is not null && ReferenceEquals(serversContent.DataContext, window.ServerPanel) &&
                  serverList is not null &&
                  System.Windows.Controls.VirtualizingPanel.GetIsVirtualizing(serverList) &&
                  System.Windows.Controls.VirtualizingPanel.GetVirtualizationMode(serverList) == System.Windows.Controls.VirtualizationMode.Recycling &&
                  serverList.ItemsSource is IEnumerable<ServerPanelRow>,
                "MiniHomeWindow binds the virtualized server list to the server panel view model");
            var searchBox = window.FindName("ServerSearchBox") as System.Windows.Controls.TextBox;
            var countryButton = window.FindName("CountryFilterButton") as System.Windows.Controls.Button;
            var filterToggle = window.FindName("FilterToggleButton") as System.Windows.Controls.Button;
            var top20Button = window.FindName("Top20Button") as System.Windows.Controls.Button;
            var treeButton = window.FindName("TreeViewButton") as System.Windows.Controls.Button;
            var healthDefaultButton = window.FindName("HealthDefaultButton") as System.Windows.Controls.Button;
            var healthAllButton = window.FindName("HealthAllButton") as System.Windows.Controls.Button;
            var healthFilteredButton = window.FindName("HealthFilteredButton") as System.Windows.Controls.Button;
            var groupSpeedButton = window.FindName("GroupSpeedButton") as System.Windows.Controls.Button;
            var refreshButton = window.FindName("RefreshButton") as System.Windows.Controls.Button;
            var speedSize5Button = window.FindName("SpeedSize5Button") as System.Windows.Controls.Button;
            var speedSize10Button = window.FindName("SpeedSize10Button") as System.Windows.Controls.Button;
            var speedSize15Button = window.FindName("SpeedSize15Button") as System.Windows.Controls.Button;
            var speedSize25Button = window.FindName("SpeedSize25Button") as System.Windows.Controls.Button;
            var speedCancelButton = window.FindName("SpeedCancelButton") as System.Windows.Controls.Button;
            var searchClearButton = window.FindName("ServerSearchClearButton") as System.Windows.Controls.Button;
            var healthTestedText = window.FindName("HealthTestedText") as System.Windows.Controls.TextBlock;
            var healthHealthyText = window.FindName("HealthHealthyText") as System.Windows.Controls.TextBlock;
            var healthFailedText = window.FindName("HealthFailedText") as System.Windows.Controls.TextBlock;
            var footerCard = window.FindName("ServerFooterCard") as System.Windows.Controls.Border;
            var countryPopup = window.FindName("CountryPickerPopup") as System.Windows.Controls.Primitives.Popup;
            var clearFiltersButton = window.FindName("ClearFiltersButton") as System.Windows.Controls.Button;
            Check(searchBox is not null && countryButton is not null && filterToggle is not null &&
                  top20Button is not null && treeButton is not null && healthDefaultButton is not null &&
                  healthAllButton is not null && healthFilteredButton is not null &&
                  groupSpeedButton is not null && refreshButton is not null &&
                  speedSize5Button is not null && speedSize10Button is not null &&
                  speedSize15Button is not null && speedSize25Button is not null &&
                  speedCancelButton is not null && searchClearButton is not null &&
                  healthTestedText is not null && healthHealthyText is not null && healthFailedText is not null &&
                  footerCard is not null && countryPopup is not null && clearFiltersButton is not null &&
                  searchBox.Text == window.ServerPanel.SearchText &&
                  countryButton.Content?.ToString() == window.ServerPanel.CountryButtonText &&
                  healthAllButton.Content?.ToString() == "تست همه" &&
                  healthFilteredButton.Content?.ToString() == "تست فیلترشده" &&
                  healthFilteredButton.Visibility == System.Windows.Visibility.Collapsed &&
                  refreshButton.Content?.ToString() == "بروزرسانی" &&
                  healthTestedText.Text == window.ServerPanel.HealthTestedText &&
                  healthHealthyText.Text == window.ServerPanel.HealthHealthyText &&
                  healthFailedText.Text == window.ServerPanel.HealthFailedText &&
                  top20Button.Command is not null && treeButton.Command is not null &&
                  healthDefaultButton.Command is not null && healthAllButton.Command is not null &&
                  healthFilteredButton.Command is not null &&
                  groupSpeedButton.Command is not null && refreshButton.Command is not null &&
                  groupSpeedButton.ToolTip?.ToString() == "تست سرعت سرورهای انتخاب شده (Ctrl+کلیک، Shift+کلیک، Ctrl+A)" &&
                  speedSize5Button.CommandParameter?.ToString() == "5" &&
                  speedSize10Button.CommandParameter?.ToString() == "10" &&
                  speedSize15Button.CommandParameter?.ToString() == "15" &&
                  speedSize25Button.CommandParameter?.ToString() == "25" &&
                  speedSize5Button.ToolTip is null && speedSize10Button.ToolTip is null &&
                  speedSize15Button.ToolTip is null && speedSize25Button.ToolTip is null &&
                  speedCancelButton.Command is not null &&
                  searchClearButton.Command is not null &&
                  searchClearButton.HorizontalAlignment == System.Windows.HorizontalAlignment.Left &&
                  searchClearButton.Visibility == System.Windows.Visibility.Collapsed &&
                  clearFiltersButton.Style == window.FindResource("ClearFiltersChipStyle") &&
                  !countryPopup.StaysOpen && countryPopup.AllowsTransparency &&
                  window.FindName("GamePresetButton") is null && window.FindName("DownloadPresetButton") is null &&
                  window.FindName("HealthSummaryPanel") is System.Windows.Controls.WrapPanel &&
                  ((System.Windows.Controls.WrapPanel)window.FindName("HealthSummaryPanel")).ToolTip is null &&
                  serverList is not null && serverList.Focusable &&
                  window.FindName("ListNoteText") is null,
                "MiniHomeWindow server page controls are named and bound without preset chips or duplicate tooltips");
            var healthHealthyBrush = healthHealthyText?.Foreground as System.Windows.Media.SolidColorBrush;
            var healthFailedBrush = healthFailedText?.Foreground as System.Windows.Media.SolidColorBrush;
            var successBrush = window.FindResource("UiSuccessBrush") as System.Windows.Media.SolidColorBrush;
            var errorBrush = window.FindResource("UiErrorBrush") as System.Windows.Media.SolidColorBrush;
            Check(healthHealthyBrush is not null && successBrush is not null &&
                  healthFailedBrush is not null && errorBrush is not null &&
                  healthHealthyBrush.Color == successBrush.Color &&
                  healthFailedBrush.Color == errorBrush.Color,
                "MiniHomeWindow health summary shows healthy count green and failed count red");
            var headerGrid = window.FindName("ServerListHeader") as System.Windows.Controls.Grid;
            var treeRowStyle = window.FindResource("ServerTreeRowStyle") as System.Windows.Style;
            var treeMarginSetter = treeRowStyle?.Setters.OfType<System.Windows.Setter>()
                .FirstOrDefault(s => s.Property == System.Windows.FrameworkElement.MarginProperty);
            var treeMargin = treeMarginSetter?.Value is System.Windows.Thickness tm ? tm : default;
            Check(headerGrid is not null && headerGrid.ColumnDefinitions.Count == 4 &&
                  headerGrid.ColumnDefinitions[0].Width.GridUnitType == System.Windows.GridUnitType.Star &&
                  Math.Abs(headerGrid.ColumnDefinitions[1].Width.Value - ServerColumns.LatencyWidth) < 0.01 &&
                  Math.Abs(headerGrid.ColumnDefinitions[2].Width.Value - ServerColumns.SpeedWidth) < 0.01 &&
                  Math.Abs(headerGrid.ColumnDefinitions[3].Width.Value - ServerColumns.ActionsWidth) < 0.01 &&
                  Math.Abs(headerGrid.Margin.Left - 7) < 0.01 &&
                  Math.Abs(headerGrid.Margin.Right - 13) < 0.01 &&
                  Math.Abs(treeMargin.Left - 5) < 0.01 && Math.Abs(treeMargin.Right) < 0.01,
                "MiniHomeWindow server headers align with row columns and tree children indent from the right");
            var columnsProbe = new System.Windows.Controls.Grid();
            for (int i = 0; i < 4; i++) columnsProbe.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition());
            ServerColumns.Apply(columnsProbe);
            Check(columnsProbe.ColumnDefinitions[0].Width.GridUnitType == System.Windows.GridUnitType.Star &&
                  columnsProbe.ColumnDefinitions.Skip(1).Select(c => c.Width.Value)
                      .SequenceEqual(new[] { ServerColumns.LatencyWidth, ServerColumns.SpeedWidth, ServerColumns.ActionsWidth }),
                "Server table columns come from one shared definition");
            var navColumn = window.FindName("NavColumn") as System.Windows.Controls.ColumnDefinition;
            var navBorder = window.FindName("NavColumnBorder") as System.Windows.Controls.Border;
            var navButton = window.FindName("NavServersButton") as System.Windows.Controls.Button;
            Check(navColumn is not null && Math.Abs(navColumn.Width.Value - 74) < 0.01 &&
                  navBorder is not null && Math.Abs(navBorder.Margin.Left - 6) < 0.01 &&
                  Math.Abs(navBorder.Margin.Left - navBorder.Margin.Right) < 0.01 &&
                  Math.Abs(navBorder.Padding.Left - navBorder.Padding.Right) < 0.01 &&
                  navButton is not null && navBorder.ActualWidth > 1 &&
                  navButton.ActualWidth <= navBorder.ActualWidth - navBorder.Padding.Left - navBorder.Padding.Right -
                      navBorder.BorderThickness.Left - navBorder.BorderThickness.Right + 0.5,
                "MiniHomeWindow nav column fits its buttons symmetrically without clipping");
            var serverFooterGrid = window.FindName("ServerFooterGrid") as System.Windows.Controls.Grid;
            Check(serverFooterGrid is not null && serverFooterGrid.RowDefinitions.Count == 0 &&
                  serverFooterGrid.ColumnDefinitions.Count == 4 &&
                  serverFooterGrid.Children.OfType<System.Windows.Controls.TextBlock>().Any(t => t.Name == "LastUpdatedText") &&
                  serverFooterGrid.Children.OfType<System.Windows.Controls.Button>().Any(b => b.Name == "RefreshButton"),
                "Server list footer card is a compact single row");
            var flatRowStyle = window.FindResource("ServerFlatRowStyle") as System.Windows.Style;
            var flatTriggers = flatRowStyle?.Triggers.OfType<System.Windows.DataTrigger>().ToList() ?? new List<System.Windows.DataTrigger>();
            int speedTriggerIndex = flatTriggers.FindIndex(t => (t.Binding as System.Windows.Data.Binding)?.Path.Path == "IsSpeedSelected");
            int connectedTriggerIndex = flatTriggers.FindIndex(t => (t.Binding as System.Windows.Data.Binding)?.Path.Path == "IsConnected");
            int selectedTriggerIndex = flatTriggers.FindIndex(t => (t.Binding as System.Windows.Data.Binding)?.Path.Path == "IsSelected");
            var treeTriggers = (window.FindResource("ServerTreeRowStyle") as System.Windows.Style)?
                .Triggers.OfType<System.Windows.DataTrigger>().ToList() ?? new List<System.Windows.DataTrigger>();
            int treeConnectedIndex = treeTriggers.FindIndex(t => (t.Binding as System.Windows.Data.Binding)?.Path.Path == "IsConnected");
            int treeSelectedIndex = treeTriggers.FindIndex(t => (t.Binding as System.Windows.Data.Binding)?.Path.Path == "IsSelected");
            Check(speedTriggerIndex >= 0 && connectedTriggerIndex > speedTriggerIndex && selectedTriggerIndex > connectedTriggerIndex &&
                  treeConnectedIndex >= 0 && treeSelectedIndex > treeConnectedIndex &&
                  window.FindResource("UiSuccessSoftBrush") is System.Windows.Media.SolidColorBrush &&
                  window.FindResource("ConnectedRowBadgeStyle") is System.Windows.Style,
                "Server row triggers apply connected before selected with the new soft success brush");
            var samplePanel = BuildServerPanelSample(now);
            window.ServerPanel.UpdateSource(samplePanel.Targets, samplePanel.Names, samplePanel.Infos, samplePanel.Records, now);
            window.UpdateLayout();
            Check(serverList is not null && serverList.Items.Count == 5 &&
                  window.ServerPanel.Rows.Count == 5 &&
                  healthTestedText is not null && healthTestedText.Text == window.ServerPanel.HealthTestedText &&
                  healthHealthyText is not null && healthHealthyText.Text == window.ServerPanel.HealthHealthyText &&
                  healthFailedText is not null && healthFailedText.Text == window.ServerPanel.HealthFailedText,
                "MiniHomeWindow server list shows loaded servers");
            var rowColumnGrids = serverList is null
                ? new List<System.Windows.Controls.Grid>()
                : FindVisualChildren<System.Windows.Controls.Grid>(serverList)
                    .Where(g => g.ColumnDefinitions.Count == 4)
                    .ToList();
            Check(rowColumnGrids.Count > 0 && headerGrid is not null &&
                  rowColumnGrids.All(g =>
                      g.ColumnDefinitions[0].Width.GridUnitType == System.Windows.GridUnitType.Star &&
                      g.ColumnDefinitions.Skip(1).Select(c => c.Width.Value)
                          .SequenceEqual(headerGrid.ColumnDefinitions.Skip(1).Select(c => c.Width.Value))),
                "Server rows use the same column definitions as the header");
            Check(ServerColumns.Gap == 5 &&
                  Math.Abs(ServerColumns.LatencyWidth - ServerColumns.LatencyContentWidth - ServerColumns.Gap) < 0.01 &&
                  Math.Abs(ServerColumns.SpeedWidth - ServerColumns.SpeedContentWidth - ServerColumns.Gap) < 0.01 &&
                  Math.Abs(ServerColumns.ActionsWidth - ServerColumns.ActionsContentWidth - ServerColumns.Gap) < 0.01 &&
                  ServerColumns.LatencyContentWidth == 66 && ServerColumns.SpeedContentWidth == 60 &&
                  Math.Abs(headerGrid!.ColumnDefinitions[1].Width.Value - ServerColumns.LatencyWidth) < 0.01 &&
                  Math.Abs(headerGrid.ColumnDefinitions[2].Width.Value - ServerColumns.SpeedWidth) < 0.01 &&
                  Math.Abs(headerGrid.ColumnDefinitions[3].Width.Value - ServerColumns.ActionsWidth) < 0.01,
                "Server table columns use the designed content widths with equal 5px gaps");
            PumpDispatcher(100);
            window.UpdateLayout();
            var flatRows = serverList is null
                ? new List<System.Windows.Controls.Border>()
                : FindVisualChildren<System.Windows.Controls.Border>(serverList)
                    .Where(b => b.Name == "FlatRow" && b.Visibility == System.Windows.Visibility.Visible &&
                                b.DataContext is ServerPanelRow r && r.IsFlatServer)
                    .ToList();
            var headerNameButton = headerGrid?.Children.OfType<System.Windows.Controls.Button>()
                .FirstOrDefault(b => System.Windows.Controls.Grid.GetColumn(b) == 0);
            var headerLatencyButton = headerGrid?.Children.OfType<System.Windows.Controls.Button>()
                .FirstOrDefault(b => System.Windows.Controls.Grid.GetColumn(b) == 1);
            var headerSpeedButton = headerGrid?.Children.OfType<System.Windows.Controls.Button>()
                .FirstOrDefault(b => System.Windows.Controls.Grid.GetColumn(b) == 2);
            var headerActionsLabel = headerGrid?.Children.OfType<System.Windows.Controls.TextBlock>()
                .FirstOrDefault(t => System.Windows.Controls.Grid.GetColumn(t) == 3);
            var headerNameLabel = headerNameButton is null
                ? null
                : FindVisualChildren<System.Windows.Controls.TextBlock>(headerNameButton)
                    .FirstOrDefault(t => t.Text == window.ServerPanel.SortNameHeader);
            var headerLatencyLabel = headerLatencyButton is null
                ? null
                : FindVisualChildren<System.Windows.Controls.TextBlock>(headerLatencyButton)
                    .FirstOrDefault(t => t.Text == window.ServerPanel.SortLatencyHeader);
            var headerSpeedLabel = headerSpeedButton is null
                ? null
                : FindVisualChildren<System.Windows.Controls.TextBlock>(headerSpeedButton)
                    .FirstOrDefault(t => t.Text == window.ServerPanel.SortSpeedHeader);
            var sampleFlatRow = flatRows.FirstOrDefault();
            var sampleRowData = sampleFlatRow?.DataContext as ServerPanelRow;
            var sampleRowGrid = sampleFlatRow is null
                ? null
                : FindVisualChildren<System.Windows.Controls.Grid>(sampleFlatRow)
                    .FirstOrDefault(g => g.ColumnDefinitions.Count == 4);
            var rowNameLabel = sampleRowGrid is null || sampleRowData is null
                ? null
                : FindVisualChildren<System.Windows.Controls.TextBlock>(sampleRowGrid)
                    .FirstOrDefault(t => t.Text == sampleRowData.DisplayName);
            var rowLatencyLabel = sampleRowGrid?.Children.OfType<System.Windows.Controls.TextBlock>()
                .FirstOrDefault(t => System.Windows.Controls.Grid.GetColumn(t) == 1);
            var rowSpeedLabel = sampleRowGrid?.Children.OfType<System.Windows.Controls.TextBlock>()
                .FirstOrDefault(t => System.Windows.Controls.Grid.GetColumn(t) == 2);
            var rowActions = sampleRowGrid?.Children.OfType<System.Windows.Controls.StackPanel>()
                .FirstOrDefault(p => System.Windows.Controls.Grid.GetColumn(p) == 3);
            bool tableMeasured = headerNameLabel is not null && headerLatencyLabel is not null &&
                                 headerSpeedLabel is not null && headerActionsLabel is not null &&
                                 rowNameLabel is not null && rowLatencyLabel is not null &&
                                 rowSpeedLabel is not null && rowActions is not null &&
                                 flatRows.Count > 0;
            double tableNameDiff = 999, tableLatencyDiff = 999, tableSpeedDiff = 999, tableActionsDiff = 999;
            bool tableGutters = false;
            if (tableMeasured)
            {
                var headerNameBounds = BoundsInWindow(headerNameLabel!, window);
                var rowNameBounds = BoundsInWindow(rowNameLabel!, window);
                var headerLatencyBounds = BoundsInWindow(headerLatencyLabel!, window);
                var rowLatencyBounds = BoundsInWindow(rowLatencyLabel!, window);
                var headerSpeedBounds = BoundsInWindow(headerSpeedLabel!, window);
                var rowSpeedBounds = BoundsInWindow(rowSpeedLabel!, window);
                var headerActionsBounds = BoundsInWindow(headerActionsLabel!, window);
                var rowActionsBounds = BoundsInWindow(rowActions!, window);
                tableNameDiff = Math.Abs(headerNameBounds.Right - rowNameBounds.Right);
                tableLatencyDiff = Math.Abs(headerLatencyBounds.Left + headerLatencyBounds.Width / 2 -
                                            (rowLatencyBounds.Left + rowLatencyBounds.Width / 2));
                tableSpeedDiff = Math.Abs(headerSpeedBounds.Left + headerSpeedBounds.Width / 2 -
                                          (rowSpeedBounds.Left + rowSpeedBounds.Width / 2));
                tableActionsDiff = Math.Abs(headerActionsBounds.Left + headerActionsBounds.Width / 2 -
                                            (rowActionsBounds.Left + rowActionsBounds.Width / 2));
                tableGutters = headerLatencyButton is not null && headerSpeedButton is not null &&
                               headerActionsLabel is not null &&
                               Math.Abs(headerLatencyButton.Margin.Left - ServerColumns.Gap) < 0.01 &&
                               Math.Abs(headerSpeedButton.Margin.Left - ServerColumns.Gap) < 0.01 &&
                               Math.Abs(headerActionsLabel.Margin.Left - ServerColumns.Gap) < 0.01 &&
                               Math.Abs(rowLatencyLabel!.Margin.Left - ServerColumns.Gap) < 0.01 &&
                               Math.Abs(rowSpeedLabel!.Margin.Left - ServerColumns.Gap) < 0.01 &&
                               Math.Abs(rowActions!.Margin.Left - ServerColumns.Gap) < 0.01;
            }
            Console.WriteLine("SERVER TABLE MEASURE name=" + tableNameDiff + " latency=" + tableLatencyDiff +
                              " speed=" + tableSpeedDiff + " actions=" + tableActionsDiff +
                              " measured=" + tableMeasured + " gutters=" + tableGutters);
            Check(tableMeasured && tableNameDiff <= 2 && tableLatencyDiff <= 2 &&
                  tableSpeedDiff <= 2 && tableActionsDiff <= 2 && tableGutters &&
                  headerNameLabel!.Text.StartsWith("سرور") &&
                  headerLatencyLabel!.Text.StartsWith("تاخیر") &&
                  headerSpeedLabel!.Text.Contains("Mbps") &&
                  headerActionsLabel!.Text == "عملیات",
                "Server table header name aligns with server names and latency, speed and actions headers are centered over their columns");
            window.ServerPanel.SyncLive(samplePanel.Targets[0].Key, busy: false, loggedIn: true);
            window.ServerPanel.SyncSelection(samplePanel.Targets[0].Key);
            window.UpdateLayout();
            PumpDispatcher(50);
            window.UpdateLayout();
            var connectedRow = serverList is null
                ? null
                : FindVisualChildren<System.Windows.Controls.Border>(serverList)
                    .FirstOrDefault(b => b.Name == "FlatRow" && b.Visibility == System.Windows.Visibility.Visible &&
                                         b.DataContext is ServerPanelRow cr &&
                                         string.Equals(cr.TargetKey, samplePanel.Targets[0].Key, StringComparison.OrdinalIgnoreCase));
            var connectedOverlay = connectedRow is null
                ? null
                : FindVisualChildren<System.Windows.Controls.Grid>(connectedRow)
                    .FirstOrDefault(g => g.FlowDirection == System.Windows.FlowDirection.LeftToRight && !g.IsHitTestVisible);
            var rowBars = connectedOverlay?.Children.OfType<System.Windows.Controls.Border>().ToList()
                          ?? new List<System.Windows.Controls.Border>();
            var connectedBadgeText = connectedRow is null
                ? null
                : FindVisualChildren<System.Windows.Controls.TextBlock>(connectedRow)
                    .FirstOrDefault(t => t.Text == "متصل");
            Check(connectedRow is not null && connectedOverlay is not null &&
                  rowBars.Count == 2 &&
                  rowBars.All(b => Math.Abs(b.Width - 3) < 0.01 && Math.Abs(b.Height - 20) < 0.01 &&
                                   b.HorizontalAlignment == System.Windows.HorizontalAlignment.Right) &&
                  rowBars[0].Visibility == System.Windows.Visibility.Visible &&
                  rowBars[1].Visibility == System.Windows.Visibility.Visible &&
                  connectedBadgeText is not null && connectedBadgeText.IsVisible,
                "selected and connected server row shows both side bars and the connected badge");
            window.ServerPanel.SyncLive("", busy: false, loggedIn: true);
            window.ServerPanel.SyncSelection("");
            window.UpdateLayout();
            double flatRowHeight = sampleFlatRow?.ActualHeight ?? 0;
            window.ServerPanel.SetTreeView(true);
            window.UpdateLayout();
            if (!window.ServerPanel.Rows.Any(r => r.IsTreeServer))
            {
                var firstGroup = window.ServerPanel.Rows.FirstOrDefault(r => r.IsGroup);
                if (firstGroup is not null) window.ServerPanel.ToggleCountry(firstGroup.CountryCode);
            }
            window.UpdateLayout();
            PumpDispatcher(100);
            window.UpdateLayout();
            var treeRows = FindVisualChildren<System.Windows.Controls.Border>(serverList)
                .Where(b => b.Name == "TreeRow" && b.Visibility == System.Windows.Visibility.Visible &&
                            b.DataContext is ServerPanelRow r && r.IsTreeServer)
                .ToList();
            var treeRowGrids = treeRows
                .Select(b => FindVisualChildren<System.Windows.Controls.Grid>(b)
                    .FirstOrDefault(g => g.ColumnDefinitions.Count == 5))
                .ToList();
            bool treeColumnsOk = treeRowGrids.Count > 0 && treeRowGrids.All(g => g is not null &&
                g.ColumnDefinitions[0].Width.GridUnitType == System.Windows.GridUnitType.Star &&
                Math.Abs(g.ColumnDefinitions[1].Width.Value - ServerColumns.IpWidth) < 0.01 &&
                Math.Abs(g.ColumnDefinitions[2].Width.Value - ServerColumns.LatencyWidth) < 0.01 &&
                Math.Abs(g.ColumnDefinitions[3].Width.Value - ServerColumns.SpeedWidth) < 0.01 &&
                Math.Abs(g.ColumnDefinitions[4].Width.Value - ServerColumns.ActionsWidth) < 0.01);
            bool treeTextsFit = treeRows.Count > 0 && treeRows.All(border =>
            {
                var rowBounds = BoundsInWindow(border, window);
                var texts = FindVisualChildren<System.Windows.Controls.TextBlock>(border)
                    .Where(t => t.IsVisible && !string.IsNullOrEmpty(t.Text))
                    .ToList();
                return Math.Abs(border.ActualHeight - flatRowHeight) < 0.5 &&
                       Math.Abs(border.ActualHeight - 40) < 0.5 &&
                       texts.Count >= 4 &&
                       texts.All(t =>
                       {
                           var bounds = BoundsInWindow(t, window);
                           return bounds.Top >= rowBounds.Top - 0.5 &&
                                  bounds.Bottom <= rowBounds.Bottom + 0.5 &&
                                  t.ActualHeight >= t.DesiredSize.Height - 0.5;
                       });
            });
            bool treeIpPresent = treeRowGrids.Any(g => g is not null &&
                g.DataContext is ServerPanelRow ipRow &&
                g.Children.OfType<System.Windows.Controls.TextBlock>().Any(t =>
                    System.Windows.Controls.Grid.GetColumn(t) == 1 && t.Text == ipRow.IpText));
            Console.WriteLine("TREE ROW MEASURE rows=" + treeRows.Count + " flatHeight=" + flatRowHeight +
                              " treeHeight=" + (treeRows.FirstOrDefault()?.ActualHeight ?? 0) +
                              " columns=" + treeColumnsOk + " fit=" + treeTextsFit + " ip=" + treeIpPresent);
            Check(ServerColumns.Gap > 0 &&
                  Math.Abs(ServerColumns.IpWidth - ServerColumns.IpContentWidth - ServerColumns.Gap) < 0.01 &&
                  treeRows.Count > 0 && treeColumnsOk && treeTextsFit && treeIpPresent,
                "Tree server rows are single-line at flat row height with fixed name, IP, latency, speed and actions columns and unclipped text");
            window.ServerPanel.SetTreeView(false);
            window.UpdateLayout();
            window.ServerPanel.SearchText = "Amsterdam";
            window.UpdateLayout();
            Check(serverList is not null && serverList.Items.Count == 1 && searchBox is not null &&
                  searchBox.Text == "Amsterdam" &&
                  searchClearButton is not null && searchClearButton.Visibility == System.Windows.Visibility.Visible,
                "MiniHomeWindow server search binding updates the list and shows the clear X button");
            var countryClearButton = window.FindName("CountryFilterClearButton") as System.Windows.Controls.Button;
            Check(countryClearButton is not null && countryButton is not null &&
                  countryClearButton.Visibility == System.Windows.Visibility.Collapsed &&
                  countryClearButton.Command == window.ServerPanel.ClearCountryCommand,
                "MiniHomeWindow country filter has a small clear control that is hidden without a filter");
            window.ServerPanel.ClearFiltersCommand.Execute(null);
            window.ServerPanel.SetCountry("NL");
            window.UpdateLayout();
            var countryBounds = BoundsInWindow(countryButton!, window);
            var countryClearBounds = BoundsInWindow(countryClearButton!, window);
            Check(serverList is not null && serverList.Items.Count == 1 &&
                  countryClearButton!.Visibility == System.Windows.Visibility.Visible &&
                  countryClearBounds.Width > 14 && countryClearBounds.Width <= 20 &&
                  countryClearBounds.Height > 14 && countryClearBounds.Height <= 20 &&
                  countryClearBounds.Left >= countryBounds.Left &&
                  countryClearBounds.Top >= countryBounds.Top &&
                  countryClearBounds.Bottom <= countryBounds.Bottom &&
                  countryClearBounds.Right <= countryBounds.Right &&
                  countryClearBounds.Right >= countryBounds.Right - 4,
                "MiniHomeWindow country clear X renders inside the country filter button");
            countryClearButton.Command.Execute(null);
            window.UpdateLayout();
            Check(window.ServerPanel.CountryCode == "" && serverList is not null && serverList.Items.Count == 5 &&
                  countryButton!.Content?.ToString() == "همه کشورها" &&
                  countryClearButton.Visibility == System.Windows.Visibility.Collapsed,
                "MiniHomeWindow country clear X returns the list to all countries");
            window.ServerPanel.ClearFiltersCommand.Execute(null);
            window.ServerPanel.SyncSelection("");
            window.ViewModel.SelectPanelTab(MiniPanelTab.Settings);
            window.UpdateLayout();
            Check(window.ViewModel.IsSettingsTab && !window.ViewModel.IsServersTab &&
                  !window.ViewModel.IsAccountTab && !window.ViewModel.IsEventsTab,
                "MiniHomeWindow panel switches tabs");
            var settingsContent = window.FindName("SettingsContent") as System.Windows.Controls.Grid;
            var appearanceTabButton = window.FindName("SettingsAppearanceTabButton") as System.Windows.Controls.Button;
            var connectionTabButton = window.FindName("SettingsConnectionTabButton") as System.Windows.Controls.Button;
            var entriesTabButton = window.FindName("SettingsDataTabButton") as System.Windows.Controls.Button;
            var themeDarkButton = window.FindName("SettingsThemeDarkButton") as System.Windows.Controls.Button;
            var settingsNoteText = window.FindName("SettingsNoteText") as StatusBanner;
            var settingsSpeed5Button = window.FindName("SettingsSpeedSize5Button") as System.Windows.Controls.Button;
            var openDataFolderButton = window.FindName("SettingsOpenDataFolderButton") as System.Windows.Controls.Button;
            var settingsVersionText = window.FindName("SettingsVersionText") as System.Windows.Controls.TextBlock;
            Check(settingsContent is not null &&
                  ReferenceEquals(settingsContent.DataContext, window.SettingsPanel) &&
                  appearanceTabButton is not null && connectionTabButton is not null &&
                  entriesTabButton is not null && themeDarkButton is not null &&
                  themeDarkButton.Command is not null && settingsNoteText is not null &&
                  settingsSpeed5Button is not null && settingsSpeed5Button.CommandParameter?.ToString() == "5" &&
                  openDataFolderButton is not null && settingsVersionText is not null &&
                  settingsVersionText.Text.Contains(AppPaths.Version),
                "MiniHomeWindow settings page is bound to the settings view model");
            var diagnosticButton = window.FindName("SettingsDiagnosticButton") as System.Windows.Controls.Button;
            var backupButton = window.FindName("SettingsBackupButton") as System.Windows.Controls.Button;
            var restoreButton = window.FindName("SettingsRestoreButton") as System.Windows.Controls.Button;
            var resetDataButton = window.FindName("SettingsResetDataButton") as System.Windows.Controls.Button;
            var usageDayButton = window.FindName("SettingsUsageDayButton") as System.Windows.Controls.Button;
            var usageWeekButton = window.FindName("SettingsUsageWeekButton") as System.Windows.Controls.Button;
            var usageMonthButton = window.FindName("SettingsUsageMonthButton") as System.Windows.Controls.Button;
            var usageRowsList = window.FindName("SettingsUsageRowsList") as System.Windows.Controls.ItemsControl;
            var resetUsageButton = window.FindName("SettingsResetUsageButton") as System.Windows.Controls.Button;
            var startWithWindowsBox = window.FindName("SettingsStartWithWindowsCheckBox") as System.Windows.Controls.CheckBox;
            var taskbarProgressBox = window.FindName("SettingsTaskbarProgressCheckBox") as System.Windows.Controls.CheckBox;
            var hotkeyBox = window.FindName("SettingsHotkeyBox") as System.Windows.Controls.TextBox;
            var applyHotkeyButton = window.FindName("SettingsApplyHotkeyButton") as System.Windows.Controls.Button;
            var checkUpdateButton = window.FindName("SettingsCheckUpdateButton") as System.Windows.Controls.Button;
            var closeToTrayBox = window.FindName("SettingsCloseToTrayCheckBox") as System.Windows.Controls.CheckBox;
            var startInTrayBox = window.FindName("SettingsStartInTrayCheckBox") as System.Windows.Controls.CheckBox;
            var notificationsBox = window.FindName("SettingsNotificationsCheckBox") as System.Windows.Controls.CheckBox;
            var soundBox = window.FindName("SettingsNotificationSoundCheckBox") as System.Windows.Controls.CheckBox;
            var snoozeBox = window.FindName("SettingsShowSnoozeCheckBox") as System.Windows.Controls.CheckBox;
            var autoConnectBox = window.FindName("SettingsAutoConnectCheckBox") as System.Windows.Controls.CheckBox;
            var snoozeFeatureBox = window.FindName("SettingsSnoozeFeatureCheckBox") as System.Windows.Controls.CheckBox;
            var scheduledRefreshBox = window.FindName("SettingsScheduledRefreshCheckBox") as System.Windows.Controls.CheckBox;
            var scheduledList6Button = window.FindName("SettingsScheduledList6Button") as System.Windows.Controls.Button;
            var scheduledList12Button = window.FindName("SettingsScheduledList12Button") as System.Windows.Controls.Button;
            var scheduledList24Button = window.FindName("SettingsScheduledList24Button") as System.Windows.Controls.Button;
            var scheduledHealth1Button = window.FindName("SettingsScheduledHealth1Button") as System.Windows.Controls.Button;
            var scheduledHealth6Button = window.FindName("SettingsScheduledHealth6Button") as System.Windows.Controls.Button;
            var scheduledHealth24Button = window.FindName("SettingsScheduledHealth24Button") as System.Windows.Controls.Button;
            var trayClickWindowButton = window.FindName("SettingsTrayClickWindowButton") as System.Windows.Controls.Button;
            var trayClickToggleButton = window.FindName("SettingsTrayClickToggleButton") as System.Windows.Controls.Button;
            Check(diagnosticButton is not null && backupButton is not null && restoreButton is not null &&
                  resetDataButton is not null &&
                  usageDayButton is not null && usageWeekButton is not null && usageMonthButton is not null &&
                  usageRowsList is not null && resetUsageButton is not null &&
                  startWithWindowsBox is not null && taskbarProgressBox is not null &&
                  closeToTrayBox is not null && startInTrayBox is not null &&
                  notificationsBox is not null && soundBox is not null && snoozeBox is not null &&
                  autoConnectBox is not null && snoozeFeatureBox is not null && scheduledRefreshBox is not null &&
                  autoConnectBox.ToolTip is null && snoozeFeatureBox.ToolTip is null &&
                  scheduledRefreshBox.ToolTip is null &&
                  scheduledList6Button is not null && scheduledList12Button is not null &&
                  scheduledList24Button is not null && scheduledHealth1Button is not null &&
                  scheduledHealth6Button is not null && scheduledHealth24Button is not null &&
                  new[]
                  {
                      alwaysOnTopCheckBox, startWithWindowsBox, startInTrayBox, closeToTrayBox,
                      taskbarProgressBox, notificationsBox, soundBox, snoozeBox,
                      autoConnectBox, snoozeFeatureBox, scheduledRefreshBox,
                  }.All(c => c is not null && c.ToolTip is null) &&
                  trayClickWindowButton is not null && trayClickToggleButton is not null &&
                  trayClickWindowButton.CommandParameter is null &&
                  window.FindName("SettingsWindowSizeSmallButton") is null &&
                  window.FindName("SettingsWindowSizeStandardButton") is null &&
                  window.FindName("SettingsWindowSizeLargeButton") is null &&
                  hotkeyBox is not null && hotkeyBox.Text == window.SettingsPanel.Hotkey &&
                  applyHotkeyButton is not null && checkUpdateButton is not null &&
                  window.TaskbarItemInfo is not null,
                "MiniHomeWindow exposes usage, backup, diagnostic and window integration controls without window size presets");
            window.SettingsPanel.SetScheduledRefresh(true);
            window.UpdateLayout();
            Check(scheduledList6Button is not null && scheduledList6Button.IsEnabled &&
                  scheduledList12Button is not null && scheduledList12Button.IsEnabled &&
                  scheduledList24Button is not null && scheduledList24Button.IsEnabled &&
                  scheduledHealth1Button is not null && scheduledHealth1Button.IsEnabled &&
                  scheduledHealth6Button is not null && scheduledHealth6Button.IsEnabled &&
                  scheduledHealth24Button is not null && scheduledHealth24Button.IsEnabled,
                "MiniHomeWindow enables scheduled refresh interval controls only when scheduled refresh is on");
            window.SettingsPanel.SetScheduledRefresh(false);
            Check(!window.SettingsPanel.ApplyHotkey("bad") &&
                  window.SettingsPanel.Hotkey == HotkeyLogic.DefaultText &&
                  window.SettingsPanel.NoteTone == StatusTone.Error,
                "MiniHomeWindow settings rejects an invalid hotkey without changing it");
            window.SettingsPanel.ClearNote();
            window.SettingsPanel.SetThemeMode("dark");
            window.UpdateLayout();
            var darkColors = window.Resources.MergedDictionaries[0].MergedDictionaries[0];
            Check(window.SettingsPanel.IsThemeDark &&
                  ((System.Windows.Media.SolidColorBrush)darkColors["UiBgBrush"]).Color ==
                  System.Windows.Media.Color.FromRgb(0x04, 0x06, 0x0C),
                "MiniHomeWindow applies the selected dark theme");
            window.SettingsPanel.SetThemeMode("auto");
            window.SettingsPanel.ShowFeatureUnavailable(window.SettingsPanel.AllFeatureRows[0]);
            window.UpdateLayout();
            Check(settingsNoteText is not null && settingsNoteText.Visibility == System.Windows.Visibility.Visible &&
                  settingsNoteText.Message == PanelFeatureText.NotImplemented,
                "MiniHomeWindow settings feature row message is shown");
            window.SettingsPanel.ClearNote();

            window.ViewModel.SelectPanelTab(MiniPanelTab.Account);
            window.UpdateLayout();
            var accountContent = window.FindName("AccountContent") as System.Windows.Controls.Grid;
            var accountLoginCard = window.FindName("AccountLoginCard") as System.Windows.Controls.Border;
            var accountLoggedInCard = window.FindName("AccountLoggedInCard") as System.Windows.Controls.Border;
            var accountLoggedInText = window.FindName("AccountLoggedInText") as System.Windows.Controls.TextBlock;
            var accountSessionExpiryText = window.FindName("AccountSessionExpiryText") as System.Windows.Controls.TextBlock;
            var accountMessageText = window.FindName("AccountMessageText") as StatusBanner;
            var accountLoginButton = window.FindName("AccountLoginButton") as System.Windows.Controls.Button;
            var accountSessionButton = window.FindName("AccountSessionButton") as System.Windows.Controls.Button;
            var accountRenewButton = window.FindName("AccountRenewButton") as System.Windows.Controls.Button;
            var accountLogoutButton = window.FindName("AccountLogoutButton") as System.Windows.Controls.Button;
            Check(accountContent is not null &&
                  ReferenceEquals(accountContent.DataContext, window.AccountPanel) &&
                  accountLoginCard is not null && accountLoggedInCard is not null &&
                  accountLoggedInText is not null && accountSessionExpiryText is not null &&
                  accountMessageText is not null && accountLoginButton is not null &&
                  accountSessionButton is not null && accountRenewButton is not null &&
                  accountLogoutButton is not null,
                "MiniHomeWindow account page is bound to the account view model");
            window.AccountPanel.SyncLogin("tester", now.AddHours(-1), now);
            window.AccountPanel.SetMessage("پیام حساب", StatusTone.Muted);
            window.UpdateLayout();
            Check(accountLoggedInCard is not null &&
                  accountLoggedInCard.Visibility == System.Windows.Visibility.Visible &&
                  accountLoginCard is not null && accountLoginCard.Visibility == System.Windows.Visibility.Collapsed &&
                  accountLoggedInText is not null && accountLoggedInText.Text.Contains("tester") &&
                  accountSessionExpiryText is not null && accountSessionExpiryText.Text.Contains("ساعت دیگر") &&
                  accountSessionExpiryText.Text.Contains("(") && accountSessionExpiryText.Text.Contains(")") &&
                  accountSessionExpiryText.FlowDirection == System.Windows.FlowDirection.RightToLeft &&
                  accountMessageText is not null && accountMessageText.Message == "پیام حساب",
                "MiniHomeWindow account page switches to logged-in state");
            window.AccountPanel.SyncLogin("", null, now);
            window.AccountPanel.SetMessage("", StatusTone.Muted);
            window.UpdateLayout();
            Check(accountLoginCard is not null &&
                  accountLoginCard.Visibility == System.Windows.Visibility.Visible &&
                  accountLoggedInCard is not null && accountLoggedInCard.Visibility == System.Windows.Visibility.Collapsed,
                "MiniHomeWindow account page returns to the login form");

            window.ViewModel.SelectPanelTab(MiniPanelTab.Events);
            window.UpdateLayout();
            var eventsContent = window.FindName("EventsContent") as System.Windows.Controls.Grid;
            var eventsList = window.FindName("EventsList") as System.Windows.Controls.ListBox;
            var eventsCountText = window.FindName("EventsCountText") as System.Windows.Controls.TextBlock;
            var eventsMessagesButton = window.FindName("EventsMessagesButton") as System.Windows.Controls.Button;
            var eventsCopyButton = window.FindName("EventsCopyButton") as System.Windows.Controls.Button;
            var eventsCleanButton = window.FindName("EventsCleanButton") as System.Windows.Controls.Button;
            var eventsClearButton = window.FindName("EventsClearButton") as System.Windows.Controls.Button;
            var eventsRefreshButton = window.FindName("EventsRefreshButton") as System.Windows.Controls.Button;
            window.EventsPanel.UpdateEvents(new[]
            {
                new ImportantEvent(now, "ERR", "PC-3006", "خطای تست"),
            }, resetPage: true);
            window.UpdateLayout();
            Check(eventsContent is not null &&
                  ReferenceEquals(eventsContent.DataContext, window.EventsPanel) &&
                  eventsList is not null && eventsList.Items.Count == 1 &&
                  eventsCountText is not null && eventsCountText.Text == window.EventsPanel.CountText &&
                  System.Windows.Controls.VirtualizingPanel.GetIsVirtualizing(eventsList) &&
                  System.Windows.Controls.VirtualizingPanel.GetVirtualizationMode(eventsList) == System.Windows.Controls.VirtualizationMode.Recycling &&
                  System.Windows.Controls.VirtualizingPanel.GetScrollUnit(eventsList) == System.Windows.Controls.ScrollUnit.Pixel &&
                  eventsMessagesButton is not null && eventsMessagesButton.ToolTip?.ToString() == "مرکز پیام ها" &&
                  eventsCopyButton is not null && eventsCleanButton is not null &&
                  eventsClearButton is not null && eventsRefreshButton is not null &&
                  window.FindName("EventsPageText") is null &&
                  window.FindName("EventsPrevButton") is null &&
                  window.FindName("EventsNextButton") is null,
                "MiniHomeWindow events page is bound to the virtualized single event list without paging controls");

            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            Check(!window.ViewModel.PanelOpen && !window.ViewModel.CardsExpanded && !window.ViewModel.ShowCards &&
                  !maximize.IsEnabled && window.Width == MiniHomeWindow.MiniWindowWidth &&
                  window.Height == MiniHomeWindow.MiniWindowHeight &&
                  window.ResizeMode == System.Windows.ResizeMode.NoResize &&
                  cardsPanel.Visibility == System.Windows.Visibility.Collapsed &&
                  panelHost.Visibility == System.Windows.Visibility.Collapsed &&
                  title is not null && Math.Abs(title.FontSize - 13.5) < 0.01,
                "MiniHomeWindow cards arrow closes the panel back to Mini Home");
            layoutButton?.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            window.UpdateLayout();
            Check(window.ViewModel.CardsExpanded && window.ViewModel.PanelOpen && window.ViewModel.ShowCards &&
                  window.ViewModel.IsSettingsTab && window.SettingsPanel.IsAppearanceTab &&
                  window.SettingsPanel.NoteText == SettingsPanelViewModel.LayoutHintText &&
                  settingsNoteText is not null && settingsNoteText.Visibility == System.Windows.Visibility.Visible &&
                  settingsNoteText.Message == SettingsPanelViewModel.LayoutHintText,
                "Cards layout button click opens the card layout settings page");
            var settingsGeneralTab = window.FindName("SettingsGeneralTabButton") as System.Windows.Controls.Button;
            settingsGeneralTab?.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            window.UpdateLayout();
            Check(window.SettingsPanel.IsGeneralTab && !window.SettingsPanel.HasNote &&
                  settingsNoteText is not null && settingsNoteText.Visibility == System.Windows.Visibility.Collapsed,
                "Cards layout banner clears when leaving the appearance settings tab");
            layoutButton?.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            window.UpdateLayout();
            bool layoutHintShown = window.ViewModel.IsSettingsTab && window.SettingsPanel.IsAppearanceTab &&
                                   window.SettingsPanel.NoteText == SettingsPanelViewModel.LayoutHintText &&
                                   settingsNoteText is not null &&
                                   settingsNoteText.Visibility == System.Windows.Visibility.Visible;
            window.ViewModel.SelectPanelTab(MiniPanelTab.Servers);
            window.UpdateLayout();
            Check(layoutHintShown && !window.SettingsPanel.HasNote &&
                  settingsNoteText is not null && settingsNoteText.Visibility == System.Windows.Visibility.Collapsed,
                "Cards layout banner clears when switching away from the settings panel tab");
            layoutButton?.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            window.UpdateLayout();
            bool layoutHintBeforeTimeout = window.SettingsPanel.NoteText == SettingsPanelViewModel.LayoutHintText &&
                                           settingsNoteText is not null &&
                                           settingsNoteText.Visibility == System.Windows.Visibility.Visible;
            PumpDispatcher((int)MiniHomeWindow.LayoutHintDuration.TotalMilliseconds + 700);
            window.UpdateLayout();
            Check(layoutHintBeforeTimeout && !window.SettingsPanel.HasNote &&
                  settingsNoteText is not null && settingsNoteText.Visibility == System.Windows.Visibility.Collapsed,
                "Cards layout banner is transient and hides itself after the timeout");
        }
        catch (Exception ex)
        {
            Check(false, "MiniHomeWindow construction threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestMiniHomeWindowBehaviors()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var settings = SettingsStore.Load();
            settings.CloseToTray = true;
            settings.NewUiCardsExpanded = false;
            SettingsStore.Save(settings);
            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var timerField = typeof(MiniHomeWindow).GetField("_timer", flags);
            var ipTimerField = typeof(MiniHomeWindow).GetField("_ipTimer", flags);
            var timer = timerField?.GetValue(window) as System.Windows.Threading.DispatcherTimer;
            var ipTimer = ipTimerField?.GetValue(window) as System.Windows.Threading.DispatcherTimer;
            Check(timer is not null && ipTimer is not null && timer.IsEnabled && ipTimer.IsEnabled,
                "Window timers run while the window is visible");
            window.Hide();
            Check(timer is not null && !timer.IsEnabled && ipTimer is not null && !ipTimer.IsEnabled,
                "Window timers stop while the window is hidden in the tray");
            window.Show();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            Check(timer is not null && timer.IsEnabled && ipTimer is not null && ipTimer.IsEnabled,
                "Window timers resume when the window is shown again");
            window.Close();
            Check(window.IsLoaded && !window.IsVisible,
                "Close to tray hides the window instead of closing it");
            window.Show();
            var ctsHealth = new CancellationTokenSource();
            var ctsSpeed = new CancellationTokenSource();
            typeof(MiniHomeWindow).GetField("_healthCts", flags)!.SetValue(window, ctsHealth);
            typeof(MiniHomeWindow).GetField("_speedCts", flags)!.SetValue(window, ctsSpeed);
            window.CloseForShutdown();
            Check(ctsHealth.IsCancellationRequested && ctsSpeed.IsCancellationRequested && !window.IsVisible,
                "Closing the window cancels running health and speed tests");
            ctsHealth.Dispose();
            ctsSpeed.Dispose();
        }
        catch (Exception ex)
        {
            Check(false, "MiniHomeWindow behavior test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.CloseForShutdown(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestFixedWindowSize()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.WindowSize = "large";
            baseSettings.ShowSnooze = true;
            baseSettings.Favorites = new List<string>();
            baseSettings.RecentServers = new List<string>();
            baseSettings.SearchText = "";
            baseSettings.FavoritesOnly = false;
            baseSettings.SelectedCountryCode = "";
            SettingsStore.Save(baseSettings);

            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            var width = System.Windows.SystemParameters.VirtualScreenWidth;
            var height = System.Windows.SystemParameters.VirtualScreenHeight;
            var expectedCards = MiniHomeLayout.Compute(true, false, width, height);
            Check(Math.Abs(window.Width - 436) < 0.5 &&
                  Math.Abs(window.Width - expectedCards.Width) < 0.5 &&
                  Math.Abs(window.Height - expectedCards.Height) < 0.5 &&
                  window.SettingsPanel.WindowSizeFixedLabel == "ثابت" &&
                  window.ViewModel.ShowCards && !window.ViewModel.PanelOpen,
                "cards view uses one fixed 436 wide size ignoring saved window size presets");

            window.Height = MiniHomeLayout.CardsHeight;
            window.UpdateLayout();
            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var connected = new QuickStatus
            {
                Connected = true,
                Region = "us_california",
                ServerIp = "147.90.21.29",
                ServerCn = "Server-1",
                StartedAtUtc = now,
            };
            window.ViewModel.Update(MiniTestUpdate(status: connected,
                connectedDisplayName: "United States - Los Angeles 1", nowUtc: now));
            window.ViewModel.UpdateCards(MiniTestCardsUpdate(now));
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var cardsPanel = window.FindName("CardsPanel") as System.Windows.Controls.Panel;
            var footer = window.FindName("FooterBar") as System.Windows.FrameworkElement;
            System.Windows.Controls.ScrollViewer? scroll = null;
            System.Windows.DependencyObject? cursor = cardsPanel;
            while (cursor is not null)
            {
                if (cursor is System.Windows.Controls.ScrollViewer found)
                {
                    scroll = found;
                    break;
                }
                cursor = System.Windows.Media.VisualTreeHelper.GetParent(cursor);
            }
            var lastCard = cardsPanel is not null && cardsPanel.Children.Count > 0
                ? cardsPanel.Children[cardsPanel.Children.Count - 1] as System.Windows.FrameworkElement
                : null;
            double gap = -1000;
            double scrollable = -1000;
            double extent = -1;
            if (scroll is not null && lastCard is not null && footer is not null)
            {
                gap = BoundsInWindow(footer, window).Top - BoundsInWindow(lastCard, window).Bottom;
                scrollable = scroll.ScrollableHeight;
                extent = scroll.ExtentHeight;
            }
            double neededHeight = extent + 84;
            Check(scroll is not null && lastCard is not null && footer is not null &&
                  neededHeight <= MiniHomeLayout.CardsHeight + 2 &&
                  neededHeight >= MiniHomeLayout.CardsHeight - 24 &&
                  (expectedCards.Height < neededHeight - 1 || (scrollable <= 0.5 && gap >= -0.5 && gap <= 24)),
                "fixed cards view height keeps all content without scroll and only small hero auto-height headroom [extent=" + extent +
                " needed=" + neededHeight + " height=" + MiniHomeLayout.CardsHeight +
                " actual=" + window.ActualHeight + " scroll=" + scrollable + " gap=" + gap + "]");

            var cardsSize = (window.Width, window.Height);
            window.ViewModel.Update(MiniTestUpdate(nowUtc: now));
            window.UpdateLayout();
            var disconnectedSize = (window.Width, window.Height);
            window.ViewModel.Update(MiniTestUpdate(lastConnectCode: 1, lastError: "PC-3006", nowUtc: now));
            window.UpdateLayout();
            var errorSize = (window.Width, window.Height);
            Check(Math.Abs(disconnectedSize.Width - cardsSize.Width) < 0.5 &&
                  Math.Abs(disconnectedSize.Height - cardsSize.Height) < 0.5 &&
                  Math.Abs(errorSize.Width - cardsSize.Width) < 0.5 &&
                  Math.Abs(errorSize.Height - cardsSize.Height) < 0.5,
                "cards view keeps the same window size in disconnected, connected and error states");

            window.ViewModel.PanelCommand.Execute(null);
            window.UpdateLayout();
            var expectedPanel = MiniHomeLayout.Compute(false, true, width, height);
            var panelSize = (window.Width, window.Height);
            window.ViewModel.SelectPanelTab(MiniPanelTab.Account);
            window.UpdateLayout();
            var accountSize = (window.Width, window.Height);
            window.ViewModel.SelectPanelTab(MiniPanelTab.Settings);
            window.UpdateLayout();
            var settingsSize = (window.Width, window.Height);
            window.ViewModel.SelectPanelTab(MiniPanelTab.Events);
            window.UpdateLayout();
            var eventsSize = (window.Width, window.Height);
            window.ViewModel.SelectPanelTab(MiniPanelTab.Servers);
            window.UpdateLayout();
            Check(Math.Abs(panelSize.Width - expectedPanel.Width) < 0.5 &&
                  Math.Abs(panelSize.Height - expectedPanel.Height) < 0.5 &&
                  Math.Abs(accountSize.Width - panelSize.Width) < 0.5 &&
                  Math.Abs(accountSize.Height - panelSize.Height) < 0.5 &&
                  Math.Abs(settingsSize.Width - panelSize.Width) < 0.5 &&
                  Math.Abs(settingsSize.Height - panelSize.Height) < 0.5 &&
                  Math.Abs(eventsSize.Width - panelSize.Width) < 0.5 &&
                  Math.Abs(eventsSize.Height - panelSize.Height) < 0.5,
                "panel keeps the same fixed size across every tab");
        }
        catch (Exception ex)
        {
            Check(false, "fixed window size test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestPowerAndHeroStability()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.WindowSize = "standard";
            baseSettings.ShowSnooze = true;
            SettingsStore.Save(baseSettings);

            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            var power = window.FindName("PowerButton") as System.Windows.Controls.Button;
            var hero = window.FindName("HeroPanel") as System.Windows.Controls.Panel;
            var cardsPanel = window.FindName("CardsPanel") as System.Windows.Controls.Panel;
            var snooze = window.FindName("SnoozeButton") as System.Windows.Controls.Button;
            var goToAccount = window.FindName("GoToAccountButton") as System.Windows.Controls.Button;
            var primaryAction = window.FindName("PrimaryActionButton") as System.Windows.Controls.Button;
            var actionRow = window.FindName("HeroActionRow") as System.Windows.Controls.Panel;
            var hint = window.FindName("HintText") as System.Windows.Controls.TextBlock;
            var timer = window.FindName("TimerText") as System.Windows.Controls.TextBlock;
            var protectionCard = window.FindName("ProtectionCard") as System.Windows.FrameworkElement;
            var powerStyle = window.FindResource("MiniPowerStyle") as System.Windows.Style;
            bool powerTriggerResizes = powerStyle?.Triggers.OfType<System.Windows.DataTrigger>().Any(t =>
                t.Setters.OfType<System.Windows.Setter>().Any(s =>
                    s.Property == System.Windows.FrameworkElement.WidthProperty ||
                    s.Property == System.Windows.FrameworkElement.HeightProperty)) ?? true;
            Check(power is not null && hero is not null && cardsPanel is not null && snooze is not null &&
                  goToAccount is not null && primaryAction is not null && actionRow is not null &&
                  hint is not null && timer is not null && protectionCard is not null &&
                  powerStyle is not null && !powerTriggerResizes &&
                  power.FocusVisualStyle is null &&
                  powerStyle.Setters.OfType<System.Windows.Setter>().Any(s =>
                      s.Property == System.Windows.FrameworkElement.FocusVisualStyleProperty && s.Value is null),
                "mini power style keeps one size in every state and removes the dotted focus rectangle");

            void LayoutWindow()
            {
                window!.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                window.UpdateLayout();
            }

            bool MeasureHero(out System.Windows.Rect heroRect, out double overflow, out double bottomGap)
            {
                heroRect = BoundsInWindow(hero!, window!);
                overflow = 0;
                bottomGap = 999;
                System.Windows.FrameworkElement? lastVisible = null;
                foreach (var child in hero!.Children.OfType<System.Windows.FrameworkElement>())
                {
                    if (!child.IsVisible) continue;
                    var childRect = BoundsInWindow(child, window!);
                    if (childRect.Width <= 0 || childRect.Height <= 0) continue;
                    lastVisible = child;
                    overflow = Math.Max(overflow, Math.Max(childRect.Bottom - heroRect.Bottom,
                        heroRect.Top - childRect.Top));
                }
                if (lastVisible is not null)
                {
                    var lastRect = BoundsInWindow(lastVisible, window!);
                    bottomGap = Math.Abs(lastRect.Bottom - heroRect.Bottom);
                }
                return lastVisible is not null;
            }

            bool InsideHero(System.Windows.FrameworkElement? element, System.Windows.Rect heroRect)
            {
                if (element is null || !element.IsVisible) return false;
                var rect = BoundsInWindow(element, window!);
                return rect.Width > 0 && rect.Height > 0 &&
                       rect.Left >= heroRect.Left - 0.5 && rect.Right <= heroRect.Right + 0.5 &&
                       rect.Top >= heroRect.Top - 0.5 && rect.Bottom <= heroRect.Bottom + 0.5;
            }

            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var connected = new QuickStatus
            {
                Connected = true,
                Region = "us_california",
                ServerIp = "147.90.21.29",
                ServerCn = "Server-1",
                StartedAtUtc = now,
            };
            var states = new (string Name, MiniHomeUpdate Update)[]
            {
                ("disconnected", MiniTestUpdate(nowUtc: now)),
                ("connecting", MiniTestUpdate(busy: true, busyConnecting: true,
                    connectingTargetName: "United States - Los Angeles 1", nowUtc: now)),
                ("connected", MiniTestUpdate(status: connected,
                    connectedDisplayName: "United States - Los Angeles 1", nowUtc: now)),
                ("reconnecting", MiniTestUpdate(busy: true, busyConnecting: true, reconnecting: true, nowUtc: now)),
                ("error", MiniTestUpdate(lastConnectCode: 1, lastError: "PC-3006", nowUtc: now)),
                ("expired", MiniTestUpdate(sessionExpired: true, nowUtc: now)),
                ("expired-error", MiniTestUpdate(lastConnectCode: 1, lastError: "PC-1002", sessionExpired: true, nowUtc: now)),
                ("disconnecting", MiniTestUpdate(busy: true, nowUtc: now)),
                ("not-logged-in", MiniTestUpdate(loggedIn: false, nowUtc: now)),
            };
            bool powerStable = true;
            bool heroAutoOk = true;
            bool noClip = true;
            bool cardsBelowHero = true;
            bool snoozeVisible = false;
            bool expiryActionVisible = false;
            bool disconnectedPrimaryVisible = false;
            bool errorControlsVisible = false;
            bool expiredHintVisible = false;
            bool notLoggedInControlsVisible = false;
            double maxOverflow = 0;
            double maxBottomGap = 0;
            double maxCardsGapError = 0;
            double worstHeroHeight = 0;
            foreach (var state in states)
            {
                window.ViewModel.Update(state.Update);
                LayoutWindow();
                var powerRect = BoundsInWindow(power!, window);
                if (Math.Abs(powerRect.Width - 105) > 0.5 || Math.Abs(powerRect.Height - 105) > 0.5)
                {
                    powerStable = false;
                }
                bool hasVisibleChild = MeasureHero(out var heroRect, out var overflow, out var bottomGap);
                worstHeroHeight = Math.Max(worstHeroHeight, heroRect.Height);
                maxOverflow = Math.Max(maxOverflow, overflow);
                maxBottomGap = Math.Max(maxBottomGap, bottomGap);
                if (!hasVisibleChild || overflow > 0.5) noClip = false;
                if (!hasVisibleChild || bottomGap > 0.5) heroAutoOk = false;
                var cardsRect = BoundsInWindow(cardsPanel!, window);
                double cardsGapError = Math.Abs((cardsRect.Top - heroRect.Bottom) - 4);
                maxCardsGapError = Math.Max(maxCardsGapError, cardsGapError);
                if (cardsGapError > 0.5) cardsBelowHero = false;
                if (state.Name == "connected" && snooze is not null && snooze.IsVisible)
                {
                    var snoozeRect = BoundsInWindow(snooze, window);
                    snoozeVisible = snoozeRect.Height >= 24 && InsideHero(snooze, heroRect);
                }
                if (state.Name == "expired" && goToAccount is not null && goToAccount.IsVisible)
                {
                    var goRect = BoundsInWindow(goToAccount, window);
                    expiryActionVisible = goRect.Height >= 24 && InsideHero(goToAccount, heroRect);
                }
                if (state.Name == "expired" && hint is not null && hint.IsVisible && hint.Text.Length > 0)
                {
                    expiredHintVisible = InsideHero(hint, heroRect);
                }
                if (state.Name == "disconnected")
                {
                    disconnectedPrimaryVisible = primaryAction is not null && primaryAction.IsVisible &&
                                                 InsideHero(primaryAction, heroRect);
                }
                if (state.Name == "error")
                {
                    errorControlsVisible = primaryAction is not null && primaryAction.IsVisible &&
                                           InsideHero(primaryAction, heroRect) &&
                                           hint is not null && hint.IsVisible && hint.Text.Length > 0 &&
                                           InsideHero(hint, heroRect);
                }
                if (state.Name == "not-logged-in")
                {
                    notLoggedInControlsVisible = primaryAction is not null && primaryAction.IsVisible &&
                                                 InsideHero(primaryAction, heroRect) &&
                                                 hint is not null && hint.IsVisible && hint.Text.Length > 0 &&
                                                 InsideHero(hint, heroRect);
                }
            }
            Check(powerStable, "Power button stays 105x105 in every connection state");
            Check(heroAutoOk && noClip && cardsBelowHero,
                "hero auto-sizes flush to its last visible child with no clipping and cards sit directly below it in every state [hero=" +
                worstHeroHeight + " overflow=" + maxOverflow + " bottomGap=" + maxBottomGap +
                " cardsGapErr=" + maxCardsGapError + "]");
            Check(snoozeVisible, "snooze placeholder stays visible inside the connected hero");
            Check(expiryActionVisible && expiredHintVisible,
                "expiry hint and go-to-account button stay visible inside the hero");
            Check(disconnectedPrimaryVisible && errorControlsVisible && notLoggedInControlsVisible,
                "disconnected, error and not-logged-in states keep their primary action and hint controls inside the hero");

            window.ViewModel.Update(states[2].Update);
            LayoutWindow();
            MeasureHero(out var snoozeHeroRect, out var snoozeOverflow, out var snoozeBottomGap);
            bool snoozeShown = snooze is not null && snooze.IsVisible &&
                               BoundsInWindow(snooze, window).Height >= 24 &&
                               InsideHero(snooze, snoozeHeroRect);
            window.SettingsPanel.SetShowSnooze(false);
            LayoutWindow();
            bool compactMeasured = MeasureHero(out var compactHeroRect, out var compactOverflow, out var compactBottomGap);
            var compactCardsRect = BoundsInWindow(cardsPanel!, window);
            var timerRect = BoundsInWindow(timer!, window);
            var protectionRect = BoundsInWindow(protectionCard!, window);
            bool snoozeRowCollapsed = actionRow is not null &&
                                      actionRow.Visibility == System.Windows.Visibility.Collapsed &&
                                      primaryAction is not null && !primaryAction.IsVisible &&
                                      snooze is not null && !snooze.IsVisible &&
                                      hint is not null && hint.Visibility == System.Windows.Visibility.Collapsed &&
                                      hint.Text.Length == 0;
            bool compactCardsDirect = compactMeasured &&
                                      Math.Abs(timerRect.Bottom - compactHeroRect.Bottom) <= 0.5 &&
                                      Math.Abs(protectionRect.Top - compactHeroRect.Bottom - 4) <= 0.5 &&
                                      Math.Abs(compactCardsRect.Top - compactHeroRect.Bottom - 4) <= 0.5 &&
                                      compactOverflow <= 0.5 && compactBottomGap <= 0.5;
            double snoozeDelta = snoozeHeroRect.Height - compactHeroRect.Height;
            Console.WriteLine("HERO SNOOZE MEASURE with=" + snoozeHeroRect.Height + " without=" +
                              compactHeroRect.Height + " delta=" + snoozeDelta +
                              " snoozeOverflow=" + snoozeOverflow + " snoozeBottomGap=" + snoozeBottomGap);
            Check(snoozeShown, "connected hero shows the snooze pill inside the hero");
            Check(snoozeRowCollapsed && compactCardsDirect && Math.Abs(snoozeDelta - 54) <= 4,
                "connected hero with snooze off collapses the action row and empty hint and shrinks by the snooze row height [delta=" +
                snoozeDelta + "]");
            window.SettingsPanel.SetShowSnooze(true);
            LayoutWindow();
            MeasureHero(out var restoredHeroRect, out _, out _);
            Check(snooze is not null && snooze.IsVisible &&
                  actionRow is not null && actionRow.Visibility == System.Windows.Visibility.Visible &&
                  Math.Abs(restoredHeroRect.Height - snoozeHeroRect.Height) <= 0.5,
                "re-enabling snooze restores the action row and hero height");

            window.ViewModel.Update(states[2].Update);
            LayoutWindow();
            window.ViewModel.PanelCommand.Execute(null);
            LayoutWindow();
            bool panelHeroOk = MeasureHero(out var panelHeroRect, out var panelOverflow, out var panelBottomGap);
            var panelCardsRect = BoundsInWindow(cardsPanel!, window);
            var panelPowerRect = BoundsInWindow(power!, window);
            Check(panelHeroOk && panelOverflow <= 0.5 && panelBottomGap <= 0.5 &&
                  Math.Abs(panelCardsRect.Top - panelHeroRect.Bottom - 4) <= 0.5 &&
                  Math.Abs(panelPowerRect.Width - 105) <= 0.5 &&
                  Math.Abs(panelPowerRect.Height - 105) <= 0.5,
                "panel-open hero stays unclipped with Power 105x105 and cards directly below it [hero=" +
                panelHeroRect.Height + " cardsGap=" + (panelCardsRect.Top - panelHeroRect.Bottom) + "]");
        }
        catch (Exception ex)
        {
            Check(false, "power and hero stability test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestFlagSizingSpacing()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.WindowSize = "standard";
            baseSettings.SearchText = "";
            baseSettings.FavoritesOnly = false;
            baseSettings.SelectedCountryCode = "";
            SettingsStore.Save(baseSettings);

            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            window.ViewModel.ToggleCardsCommand.Execute(null);
            window.UpdateLayout();
            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            window.ViewModel.UpdateCards(MiniTestCardsUpdate(now, favoriteCount: 3));
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var recentCard = window.FindName("RecentCard") as System.Windows.Controls.Border;
            var favoritesCard = window.FindName("FavoritesCard") as System.Windows.Controls.Border;
            var cardFlags = new List<FlagIcon>();
            if (recentCard is not null) cardFlags.AddRange(FindVisualChildren<FlagIcon>(recentCard));
            if (favoritesCard is not null) cardFlags.AddRange(FindVisualChildren<FlagIcon>(favoritesCard));
            cardFlags = cardFlags.Where(f => f.IsVisible && f.ActualWidth > 0 && f.ActualHeight > 0).ToList();
            Check(recentCard is not null && favoritesCard is not null && cardFlags.Count >= 4 &&
                  cardFlags.All(f => Math.Abs(f.ActualWidth - 36) <= 0.5 && Math.Abs(f.ActualHeight - 27) <= 0.5),
                "recent and favorite card flags render at 36x27 with 4:3 aspect");
            bool equalSpacing = cardFlags.Count > 0;
            double worstDelta = 0;
            foreach (var flag in cardFlags)
            {
                System.Windows.Controls.Button? tile = null;
                System.Windows.DependencyObject? cursor = flag;
                while (cursor is not null && tile is null)
                {
                    if (cursor is System.Windows.Controls.Button found) tile = found;
                    cursor = System.Windows.Media.VisualTreeHelper.GetParent(cursor);
                }
                if (tile is null) { equalSpacing = false; continue; }
                var stack = FindVisualChildren<System.Windows.Controls.StackPanel>(tile)
                    .FirstOrDefault(s => s.Orientation == System.Windows.Controls.Orientation.Vertical);
                if (stack is null) { equalSpacing = false; continue; }
                var tileRect = BoundsInWindow(tile, window);
                var stackRect = BoundsInWindow(stack, window);
                double topGap = stackRect.Top - tileRect.Top;
                double bottomGap = tileRect.Bottom - stackRect.Bottom;
                worstDelta = Math.Max(worstDelta, Math.Abs(topGap - bottomGap));
                if (topGap < 1 || Math.Abs(topGap - bottomGap) > 1.5) equalSpacing = false;
            }
            Check(equalSpacing, "recent and favorite tile content has equal top and bottom spacing [delta=" + worstDelta + "]");

            window.ViewModel.PanelCommand.Execute(null);
            window.UpdateLayout();
            var sample = BuildServerPanelSample(now);
            window.ServerPanel.UpdateSource(sample.Targets, sample.Names, sample.Infos, sample.Records, now);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var serverList = window.FindName("ServerList") as System.Windows.Controls.ListBox;
            var flatFlags = serverList is null
                ? new List<FlagIcon>()
                : FindVisualChildren<FlagIcon>(serverList)
                    .Where(f => f.IsVisible && f.ActualWidth > 0 && f.ActualHeight > 0)
                    .ToList();
            Check(flatFlags.Count >= 1 &&
                  flatFlags.All(f => Math.Abs(f.ActualWidth - 30) <= 0.5 && Math.Abs(f.ActualHeight - 22) <= 0.5),
                "server list flags render at 30x22");
            window.ServerPanel.SetTreeView(true);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            var treeFlags = serverList is null
                ? new List<FlagIcon>()
                : FindVisualChildren<FlagIcon>(serverList)
                    .Where(f => f.IsVisible && f.ActualWidth > 0 && f.ActualHeight > 0)
                    .ToList();
            Check(treeFlags.Count == 0 || treeFlags.All(f =>
                    (Math.Abs(f.ActualWidth - 28) <= 0.5 && Math.Abs(f.ActualHeight - 21) <= 0.5) ||
                    (Math.Abs(f.ActualWidth - 30) <= 0.5 && Math.Abs(f.ActualHeight - 22) <= 0.5)),
                "tree group flags keep a 4:3 aspect");
        }
        catch (Exception ex)
        {
            Check(false, "flag sizing test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void PumpDispatcher(int milliseconds)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static void TestFooterArrowState()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var baseSettings = SettingsStore.Load();
            baseSettings.NewUiCardsExpanded = false;
            baseSettings.MiniWindowLeft = null;
            baseSettings.MiniWindowTop = null;
            baseSettings.CardOrder = new List<string>();
            baseSettings.HiddenCards = new List<string>();
            baseSettings.AlwaysOnTop = false;
            baseSettings.Hotkey = HotkeyLogic.DefaultText;
            baseSettings.CloseToTray = false;
            baseSettings.StartInTray = false;
            baseSettings.WindowSize = "standard";
            SettingsStore.Save(baseSettings);

            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            var arrowGlyph = window.FindName("CardsArrowGlyph") as IconPath;
            var arrowRotate = arrowGlyph?.RenderTransform as System.Windows.Media.RotateTransform;
            var cardsPanel = window.FindName("CardsPanel") as System.Windows.Controls.Panel;
            var panelHost = window.FindName("PanelHost") as System.Windows.Controls.Border;
            Check(arrowGlyph is not null && arrowRotate is not null && cardsPanel is not null && panelHost is not null &&
                  Math.Abs(arrowRotate.Angle) < 0.01 &&
                  cardsPanel.Visibility == System.Windows.Visibility.Collapsed,
                "footer arrow starts down with cards closed");
            bool arrowOk = arrowGlyph is not null && arrowRotate is not null && cardsPanel is not null && panelHost is not null;
            void AssertArrow(bool open, string step)
            {
                if (!arrowOk) return;
                window!.UpdateLayout();
                PumpDispatcher(200);
                window.UpdateLayout();
                double expected = open ? 180 : 0;
                double actual = arrowRotate!.Angle;
                bool cardsVisible = cardsPanel!.Visibility == System.Windows.Visibility.Visible;
                bool panelVisible = panelHost!.Visibility == System.Windows.Visibility.Visible;
                bool angleOk = Math.Abs(actual - expected) <= 0.5 ||
                               Math.Abs(Math.Abs(actual) - 360 - expected) <= 0.5;
                if (!angleOk || cardsVisible != open || (panelVisible && !cardsVisible))
                {
                    arrowOk = false;
                    Console.WriteLine("ARROW FAIL " + step + " expected=" + expected + " actual=" + actual +
                        " cards=" + cardsVisible + " panel=" + panelVisible);
                }
            }
            for (int i = 0; i < 2 && arrowOk; i++)
            {
                window.ViewModel.ToggleCardsCommand.Execute(null);
                AssertArrow(true, "open-cards-" + i);
                window.ViewModel.ToggleCardsCommand.Execute(null);
                AssertArrow(false, "close-cards-" + i);
                window.ViewModel.PanelCommand.Execute(null);
                AssertArrow(true, "open-panel-" + i);
                window.ViewModel.SelectPanelTab(i % 2 == 0 ? MiniPanelTab.Settings : MiniPanelTab.Account);
                AssertArrow(true, "switch-tab-" + i);
                window.ViewModel.Update(MiniTestUpdate(lastConnectCode: 1, lastError: "PC-3006"));
                AssertArrow(true, "error-state-" + i);
                window.ViewModel.PanelCommand.Execute(null);
                AssertArrow(false, "close-panel-" + i);
            }
            window.ViewModel.ToggleCardsCommand.Execute(null);
            AssertArrow(true, "open-cards-states");
            window.ViewModel.Update(MiniTestUpdate());
            AssertArrow(true, "disconnected-state-open");
            var connected = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "147.90.21.29", ServerCn = "Server-1" };
            window.ViewModel.Update(MiniTestUpdate(status: connected, connectedDisplayName: "United States - Los Angeles 1"));
            AssertArrow(true, "connected-state-open");
            window.ViewModel.ToggleCardsCommand.Execute(null);
            AssertArrow(false, "close-after-states");
            Check(arrowOk, "footer cards arrow follows the real open state for repeated cards, panel and state changes");
        }
        catch (Exception ex)
        {
            Check(false, "footer arrow test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static void TestAccentBars()
    {
        System.Windows.Window? host = null;
        System.Windows.Window? toast = null;
        System.Windows.Window? dialog = null;
        try
        {
            var theme = UiTheme.LoadThemeResources(UiThemeMode.Light);
            var banner = new StatusBanner
            {
                Width = 320,
                Title = "عنوان",
                Message = "پیام",
                Tone = StatusTone.Accent,
            };
            host = new System.Windows.Window
            {
                WindowStyle = System.Windows.WindowStyle.None,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                ShowInTaskbar = false,
                Width = 360,
                Height = 180,
                FlowDirection = System.Windows.FlowDirection.RightToLeft,
                Content = new System.Windows.Controls.Grid { Children = { banner } },
            };
            host.Resources.MergedDictionaries.Add(theme);
            host.Show();
            host.UpdateLayout();
            host.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            host.UpdateLayout();
            var bannerBar = FindVisualChildren<System.Windows.Controls.Border>(banner)
                .FirstOrDefault(b => b.Name == "AccentBar");
            bool bannerOk = false;
            if (bannerBar is not null)
            {
                var bannerRect = BoundsInWindow(banner, host);
                var barRect = BoundsInWindow(bannerBar, host);
                bannerOk = bannerBar.FlowDirection == System.Windows.FlowDirection.LeftToRight &&
                           Math.Abs(bannerBar.ActualWidth - 4) <= 0.5 &&
                           bannerBar.CornerRadius.TopLeft == 0 &&
                           Math.Abs(bannerBar.CornerRadius.TopRight - 9) <= 0.01 &&
                           Math.Abs(bannerBar.CornerRadius.BottomRight - 9) <= 0.01 &&
                           bannerBar.CornerRadius.BottomLeft == 0 &&
                           barRect.Left + barRect.Width / 2 > bannerRect.Left + bannerRect.Width / 2 &&
                           Math.Abs((bannerRect.Right - banner.BorderThickness.Right) - barRect.Right) <= 1.5 &&
                           barRect.Top >= bannerRect.Top + banner.BorderThickness.Top - 0.5 &&
                           barRect.Bottom <= bannerRect.Bottom - banner.BorderThickness.Bottom + 0.5;
            }
            Check(bannerOk, "status banner accent bar follows the right corner curvature without mirroring");

            MessageCenter.Clear();
            MessageCenter.Add("عنوان پیام", "متن پیام", ToastTone.Success);
            toast = AppToast.CreateToastWindow("عنوان", "پیام", ToastTone.Success, 60000);
            toast.Show();
            toast.UpdateLayout();
            toast.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            toast.UpdateLayout();
            var toastBar = FindVisualChildren<System.Windows.Controls.Border>(toast)
                .FirstOrDefault(b => b.Name == "AccentBar");
            System.Windows.Controls.Border? toastCard = null;
            if (toastBar is not null)
            {
                System.Windows.DependencyObject? cursor = toastBar;
                while (cursor is not null)
                {
                    if (cursor is System.Windows.Controls.Border border &&
                        border.CornerRadius.TopLeft >= 9 && border.ActualWidth > 100)
                    {
                        toastCard = border;
                        break;
                    }
                    cursor = System.Windows.Media.VisualTreeHelper.GetParent(cursor);
                }
            }
            bool toastOk = false;
            if (toastBar is not null && toastCard is not null)
            {
                var cardRect = BoundsInWindow(toastCard, toast);
                var barRect = BoundsInWindow(toastBar, toast);
                toastOk = toastBar.FlowDirection == System.Windows.FlowDirection.LeftToRight &&
                          Math.Abs(toastBar.ActualWidth - 4) <= 0.5 &&
                          Math.Abs(toastBar.CornerRadius.TopRight - (toastCard.CornerRadius.TopRight - 1)) <= 0.01 &&
                          Math.Abs(toastBar.CornerRadius.BottomRight - (toastCard.CornerRadius.BottomRight - 1)) <= 0.01 &&
                          toastBar.CornerRadius.TopLeft == 0 && toastBar.CornerRadius.BottomLeft == 0 &&
                          barRect.Left + barRect.Width / 2 > cardRect.Left + cardRect.Width / 2 &&
                          Math.Abs((cardRect.Right - toastCard.BorderThickness.Right) - barRect.Right) <= 1.5;
            }
            Check(toastOk, "toast accent bar follows the right corner curvature without mirroring");

            dialog = AppDialog.CreateMessageCenterWindow(null);
            dialog.Show();
            dialog.UpdateLayout();
            dialog.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            dialog.UpdateLayout();
            var dialogBars = FindVisualChildren<System.Windows.Controls.Border>(dialog)
                .Where(b => b.Name == "AccentBar")
                .ToList();
            bool dialogOk = dialogBars.Count >= 1;
            foreach (var bar in dialogBars)
            {
                System.Windows.Controls.Border? row = null;
                System.Windows.DependencyObject? cursor = bar;
                while (cursor is not null)
                {
                    if (cursor is System.Windows.Controls.Border border && border != bar &&
                        Math.Abs(border.CornerRadius.TopLeft - 9) <= 0.01)
                    {
                        row = border;
                        break;
                    }
                    cursor = System.Windows.Media.VisualTreeHelper.GetParent(cursor);
                }
                if (row is null)
                {
                    dialogOk = false;
                    break;
                }
                var rowRect = BoundsInWindow(row, dialog);
                var barRect = BoundsInWindow(bar, dialog);
                if (bar.FlowDirection != System.Windows.FlowDirection.LeftToRight ||
                    Math.Abs(bar.ActualWidth - 4) > 0.5 ||
                    Math.Abs(bar.CornerRadius.TopRight - (row.CornerRadius.TopRight - 1)) > 0.01 ||
                    bar.CornerRadius.TopLeft != 0 ||
                    barRect.Left + barRect.Width / 2 <= rowRect.Left + rowRect.Width / 2 ||
                    Math.Abs((rowRect.Right - row.BorderThickness.Right) - barRect.Right) > 1.5)
                {
                    dialogOk = false;
                    break;
                }
            }
            Check(dialogOk, "dialog message accent bars follow the right corner curvature without mirroring");
        }
        catch (Exception ex)
        {
            Check(false, "accent bar test threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { dialog?.Close(); } catch { }
            try { toast?.Close(); } catch { }
            try { host?.Close(); } catch { }
            MessageCenter.Clear();
        }
    }

    private static void RunMiniHomeScreenshots()
    {
        var dir = Environment.GetEnvironmentVariable("PIACONFIG_MINI_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir);
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var connected = new QuickStatus
        {
            Connected = true,
            Region = "us_california",
            ServerIp = "147.90.21.29",
            ServerCn = "Server-1",
            StartedAtUtc = now.AddSeconds(-3723),
        };
        var leftover = new QuickStatus { StateExists = true, ServiceRunning = true, ServiceExists = true };
        var states = new (string File, MiniHomeUpdate Update)[]
        {
            ("mini-disconnected.png", MiniTestUpdate(nowUtc: now)),
            ("mini-not-logged-in.png", MiniTestUpdate(loggedIn: false, nowUtc: now)),
            ("mini-connecting.png", MiniTestUpdate(busy: true, busyConnecting: true,
                connectingTargetName: "United States - Los Angeles 1", nowUtc: now)),
            ("mini-connected.png", MiniTestUpdate(status: connected,
                connectedDisplayName: "United States - Los Angeles 1", nowUtc: now)),
            ("mini-connected-snooze-off.png", MiniTestUpdate(status: connected,
                connectedDisplayName: "United States - Los Angeles 1", nowUtc: now)),
            ("mini-reconnecting.png", MiniTestUpdate(busy: true, busyConnecting: true, reconnecting: true, nowUtc: now)),
            ("mini-error.png", MiniTestUpdate(lastConnectCode: 1, lastError: "PC-3006: tunnel verification timed out", nowUtc: now)),
            ("mini-incomplete-cleanup.png", MiniTestUpdate(status: leftover, nowUtc: now)),
        };
        var expectedScreenshots = states.Select(s => s.File).Concat(new[]
        {
            "mini-cards.png", "mini-cards-12-favorites.png", "mini-cards-high-ping.png",
            "mini-cards-snooze-off.png",
            "mini-panel.png", "mini-panel-snooze-off.png", "mini-panel-servers.png",
            "mini-panel-servers-selected.png", "mini-panel-servers-connected.png", "mini-panel-tree.png",
            "mini-panel-servers-high-ping.png", "mini-panel-favorites-40.png",
            "mini-panel-settings.png", "mini-panel-settings-connection.png",
            "mini-panel-settings-bypass.png", "mini-panel-settings-general.png",
            "mini-panel-settings-usage.png", "mini-panel-settings-data.png",
            "mini-panel-settings-about.png", "mini-panel-account.png",
            "mini-panel-events.png", "mini-panel-events-many.png", "message-center-dialog.png",
        }).ToArray();
        int screenshotErrors = 0;
        try
        {
            foreach (var themeMode in new[] { "light", "dark" })
            {
                var baseSettings = SettingsStore.Load();
                baseSettings.ThemeMode = themeMode;
                baseSettings.NewUiCardsExpanded = false;
                baseSettings.MiniWindowLeft = null;
                baseSettings.MiniWindowTop = null;
                baseSettings.CardOrder = new List<string>();
                baseSettings.HiddenCards = new List<string>();
                baseSettings.AlwaysOnTop = false;
                baseSettings.CloseToTray = false;
                baseSettings.StartInTray = false;
                baseSettings.TrayClickAction = "window";
                baseSettings.NotificationsEnabled = true;
                baseSettings.NotificationSound = false;
                baseSettings.WindowSize = "standard";
                SettingsStore.Save(baseSettings);
                string prefix = themeMode + "-";
                foreach (var item in states)
                {
                    var window = new MiniHomeWindow();
                    try
                    {
                        window.Show();
                        window.SettingsPanel.SetShowSnooze(item.File != "mini-connected-snooze-off.png");
                        window.ViewModel.Update(item.Update);
                        SaveWindowContent(window, Path.Combine(dir, prefix + item.File));
                    }
                    catch (Exception ex)
                    {
                        screenshotErrors++;
                        Console.WriteLine("SCREENSHOT FAIL " + prefix + item.File + ": " + ex.GetType().Name + ": " + ex.Message);
                    }
                    finally
                    {
                        try { window.Close(); } catch { }
                    }
                }
                var cardsWindow = new MiniHomeWindow();
                try
                {
                    cardsWindow.Show();
                    cardsWindow.SettingsPanel.SetShowSnooze(true);
                    if (cardsWindow.ViewModel.CardsExpanded || cardsWindow.ViewModel.PanelOpen)
                    {
                        cardsWindow.ViewModel.ToggleCardsCommand.Execute(null);
                    }
                    cardsWindow.ViewModel.ToggleCardsCommand.Execute(null);
                    cardsWindow.UpdateLayout();
                    cardsWindow.ViewModel.Update(MiniTestUpdate(status: connected,
                        connectedDisplayName: "United States - Los Angeles 1", nowUtc: now));
                    cardsWindow.ViewModel.UpdateCards(MiniTestCardsUpdate(now));
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-cards.png"));
                    cardsWindow.ViewModel.UpdateCards(MiniTestCardsUpdate(now, favoriteCount: 12));
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-cards-12-favorites.png"));
                    cardsWindow.ViewModel.UpdateCards(MiniTestCardsUpdate(now, highPing: true));
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-cards-high-ping.png"));
                    cardsWindow.SettingsPanel.SetShowSnooze(false);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-cards-snooze-off.png"));
                    cardsWindow.SettingsPanel.SetShowSnooze(true);
                    cardsWindow.UpdateLayout();
                    cardsWindow.ViewModel.PanelCommand.Execute(null);
                    cardsWindow.UpdateLayout();
                    cardsWindow.ViewModel.Update(MiniTestUpdate(status: connected,
                        connectedDisplayName: "United States - Los Angeles 1", nowUtc: now));
                    cardsWindow.ViewModel.UpdateCards(MiniTestCardsUpdate(now));
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel.png"));
                    cardsWindow.SettingsPanel.SetShowSnooze(false);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-snooze-off.png"));
                    cardsWindow.SettingsPanel.SetShowSnooze(true);
                    cardsWindow.UpdateLayout();
                    var sample = BuildServerPanelSample(now);
                    cardsWindow.ServerPanel.UpdateSource(sample.Targets, sample.Names, sample.Infos, sample.Records, now);
                    cardsWindow.ServerPanel.SetFavorites(new[] { MainLogic.FavoriteKey(sample.Targets[0]) });
                    cardsWindow.ServerPanel.SyncLive(sample.Targets[0].Key, busy: false, loggedIn: true);
                    cardsWindow.ServerPanel.SyncSelection(sample.Targets[0].Key);
                    cardsWindow.ViewModel.SelectPanelTab(MiniPanelTab.Servers);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-servers.png"));
                    cardsWindow.ServerPanel.SyncLive("", busy: false, loggedIn: true);
                    cardsWindow.ServerPanel.SyncSelection(sample.Targets[1].Key);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-servers-selected.png"));
                    cardsWindow.ServerPanel.SyncLive(sample.Targets[1].Key, busy: false, loggedIn: true);
                    cardsWindow.ServerPanel.SyncSelection("");
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-servers-connected.png"));
                    cardsWindow.ServerPanel.SyncLive(sample.Targets[0].Key, busy: false, loggedIn: true);
                    cardsWindow.ServerPanel.SyncSelection(sample.Targets[0].Key);
                    cardsWindow.ServerPanel.SetTreeView(true);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-tree.png"));
                    cardsWindow.ServerPanel.SetTreeView(false);
                    var highRecords = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
                    int latencyIndex = 0;
                    foreach (var kv in sample.Records)
                    {
                        long ms = 340 + latencyIndex * 145;
                        highRecords[kv.Key] = new ServerHealthRecord
                        {
                            ServerKey = kv.Value.ServerKey,
                            Healthy = kv.Value.Healthy,
                            LatencyMs = ms,
                            TestedAtUtc = now.AddMinutes(-5),
                        };
                        latencyIndex++;
                    }
                    cardsWindow.ServerPanel.UpdateSource(sample.Targets, sample.Names, sample.Infos, highRecords, now);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-servers-high-ping.png"));
                    var manyTargets = new List<ServerTarget>();
                    string[] favCodes = { "US", "NL", "DE", "TR", "GB", "CA", "FR", "JP", "SE", "CH", "IT", "ES", "AT", "BE", "AU", "BR", "IN", "SG", "KR", "MX" };
                    for (int i = 0; i < 40; i++)
                    {
                        string code = favCodes[i % favCodes.Length];
                        manyTargets.Add(MakeServerPanelTarget(code.ToLowerInvariant() + "_favorite_" + i,
                            code + " Favorite " + (i + 1), code, "10.9." + (i + 1) + ".1", "Fav-" + (i + 1)));
                    }
                    var manyNames = ServerNaming.BuildNames(manyTargets);
                    var manyInfos = ServerNaming.Describe(manyTargets);
                    var manyRecords = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < manyTargets.Count; i++)
                    {
                        manyRecords[manyTargets[i].Key] = new ServerHealthRecord
                        {
                            ServerKey = manyTargets[i].Key,
                            Healthy = true,
                            LatencyMs = 80 + (i % 8) * 65,
                            TestedAtUtc = now.AddMinutes(-5),
                        };
                    }
                    cardsWindow.ServerPanel.UpdateSource(manyTargets, manyNames, manyInfos, manyRecords, now);
                    cardsWindow.ServerPanel.SetFavorites(manyTargets.Select(MainLogic.FavoriteKey).ToList());
                    cardsWindow.ServerPanel.ClearFiltersCommand.Execute(null);
                    cardsWindow.ServerPanel.ToggleFavoritesOnlyCommand.Execute(null);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-favorites-40.png"));
                    cardsWindow.ServerPanel.ClearFiltersCommand.Execute(null);
                    cardsWindow.ServerPanel.UpdateSource(sample.Targets, sample.Names, sample.Infos, sample.Records, now);
                    cardsWindow.ServerPanel.SetFavorites(new[] { MainLogic.FavoriteKey(sample.Targets[0]) });
                    cardsWindow.ViewModel.SelectPanelTab(MiniPanelTab.Settings);
                    cardsWindow.SettingsPanel.SelectTab(SettingsPageTab.Appearance);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-settings.png"));
                    foreach (var settingsTab in new[]
                    {
                        (SettingsPageTab.Connection, "connection"),
                        (SettingsPageTab.Bypass, "bypass"),
                        (SettingsPageTab.General, "general"),
                        (SettingsPageTab.Usage, "usage"),
                        (SettingsPageTab.Data, "data"),
                        (SettingsPageTab.About, "about"),
                    })
                    {
                        cardsWindow.SettingsPanel.SelectTab(settingsTab.Item1);
                        if (settingsTab.Item1 == SettingsPageTab.Usage) cardsWindow.SettingsPanel.RefreshUsage(now);
                        cardsWindow.UpdateLayout();
                        SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-settings-" + settingsTab.Item2 + ".png"));
                    }
                    cardsWindow.ViewModel.SelectPanelTab(MiniPanelTab.Account);
                    cardsWindow.AccountPanel.SyncLogin("sample-user", now.AddHours(-2), now);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-account.png"));
                    cardsWindow.ViewModel.SelectPanelTab(MiniPanelTab.Events);
                    cardsWindow.EventsPanel.UpdateEvents(new[]
                    {
                        new ImportantEvent(now.AddMinutes(-5), "INFO", "PC-3100", "اتصال برقرار شد — IP خروج: 203.0.113.5"),
                        new ImportantEvent(now.AddMinutes(-10), "ERR", "PC-3006", "تایید اتصال تونل در زمان مقرر انجام نشد"),
                        new ImportantEvent(now.AddMinutes(-12), "INFO", "PC-8120", ImportantEvents.SelectImportant(new[]
                        {
                            "2026-01-02T03:00:00Z [WARN] [PC-8120] tunnel monitor: reconnecting reason=dead-server region=us_washington_dc previous_server=203.0.113.9",
                        }, 1)[0].Text),
                    }, resetPage: true);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-events.png"));
                    var manyEvents = new List<ImportantEvent>(138);
                    for (int i = 0; i < 138; i++)
                    {
                        manyEvents.Add(new ImportantEvent(now.AddSeconds(-i * 17), i % 3 == 0 ? "ERR" : "INFO",
                            i % 3 == 0 ? "PC-3006" : "PC-3100",
                            "رویداد " + MainLogic.Ltr((i + 1).ToString()) + " — " +
                            (i % 3 == 0 ? "خطای اتصال تونل" : "اتصال برقرار شد")));
                    }
                    cardsWindow.EventsPanel.UpdateEvents(manyEvents, resetPage: true);
                    cardsWindow.UpdateLayout();
                    SaveWindowContent(cardsWindow, Path.Combine(dir, prefix + "mini-panel-events-many.png"));
                    try
                    {
                        MessageCenter.Clear();
                        MessageCenter.Add("اتصال برقرار شد", "United States - Los Angeles 1", ToastTone.Success);
                        MessageCenter.Add("بروزرسانی فهرست سرورها", "فهرست ذخیره شده تازه بارگذاری شد.", ToastTone.Warning);
                        MessageCenter.Add("اتصال قطع شد", "تنظیمات اینترنت به حالت عادی برگشت.", ToastTone.Info);
                        var dialog = AppDialog.CreateMessageCenterWindow(cardsWindow);
                        dialog.Show();
                        dialog.UpdateLayout();
                        SaveWindowContent(dialog, Path.Combine(dir, prefix + "message-center-dialog.png"));
                        dialog.Close();
                        MessageCenter.Clear();
                    }
                    catch (Exception ex)
                    {
                        screenshotErrors++;
                        Console.WriteLine("SCREENSHOT FAIL " + prefix + "message-center-dialog: " + ex.GetType().Name + ": " + ex.Message);
                    }
                }
                catch (Exception ex)
                {
                    screenshotErrors++;
                    Console.WriteLine("SCREENSHOT FAIL " + prefix + "mini-cards/mini-panel: " + ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    try { cardsWindow.Close(); } catch { }
                }
            }
        }
        finally
        {
            try
            {
                if (existed && originalText is not null)
                {
                    string? settingsDir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(settingsDir)) Directory.CreateDirectory(settingsDir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
        int missingScreenshots = 0;
        foreach (var themeMode in new[] { "light", "dark" })
        {
            foreach (var file in expectedScreenshots)
            {
                if (!File.Exists(Path.Combine(dir, themeMode + "-" + file))) missingScreenshots++;
            }
        }
        Check(screenshotErrors == 0 && missingScreenshots == 0,
            "Mini Home state screenshots rendered for light and dark themes (" +
            (expectedScreenshots.Length * 2) + " files) to " + dir);
    }

    private static void RunServerListPerformanceBenchmark()
    {
        string settingsPath = SettingsStore.DefaultPath;
        bool existed = File.Exists(settingsPath);
        string? originalText = existed ? File.ReadAllText(settingsPath) : null;
        MiniHomeWindow? window = null;
        try
        {
            var settings = SettingsStore.Load();
            settings.NewUiCardsExpanded = true;
            settings.ThemeMode = "dark";
            settings.MiniWindowLeft = null;
            settings.MiniWindowTop = null;
            SettingsStore.Save(settings);
            var openWatch = System.Diagnostics.Stopwatch.StartNew();
            window = new MiniHomeWindow();
            window.Show();
            window.UpdateLayout();
            openWatch.Stop();
            window.ViewModel.SelectPanelTab(MiniPanelTab.Servers);
            window.UpdateLayout();

            const int regionCount = 30;
            const int serversPerRegion = 20;
            var targets = new List<ServerTarget>(regionCount * serversPerRegion);
            for (int r = 0; r < regionCount; r++)
            {
                string country = ((char)('A' + (r % 26))).ToString() + ((char)('A' + ((r / 26) % 26))).ToString();
                for (int s = 0; s < serversPerRegion; s++)
                {
                    targets.Add(MakeServerPanelTarget(
                        "region_" + r,
                        "Region " + r + " City " + s,
                        country,
                        "10." + (r + 1) + "." + (s + 1) + ".1",
                        "Server-" + (r * serversPerRegion + s + 1)));
                }
            }
            var names = ServerNaming.BuildNames(targets);
            var infos = ServerNaming.Describe(targets);
            var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase);
            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var listWatch = System.Diagnostics.Stopwatch.StartNew();
            window.ServerPanel.UpdateSource(targets, names, infos, records, now);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            window.UpdateLayout();
            listWatch.Stop();

            var list = window.FindName("ServerList") as System.Windows.Controls.ListBox;
            var scroll = list is null ? null : FindVisualChild<System.Windows.Controls.ScrollViewer>(list);
            int realizedRows = list is null ? 0 : CountListBoxItems(list);
            long scrollTotalMs = -1;
            string scrollAvgMs = "n/a";
            if (scroll is not null)
            {
                var scrollWatch = System.Diagnostics.Stopwatch.StartNew();
                const int steps = 40;
                for (int i = 0; i < steps; i++)
                {
                    double offset = steps <= 1 ? 0 : scroll.ScrollableHeight * i / (double)(steps - 1);
                    scroll.ScrollToVerticalOffset(offset);
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                    window.UpdateLayout();
                }
                scrollWatch.Stop();
                scrollTotalMs = scrollWatch.ElapsedMilliseconds;
                scrollAvgMs = (scrollWatch.Elapsed.TotalMilliseconds / steps).ToString("0.00", CultureInfo.InvariantCulture);
            }
            int realizedAfterScroll = list is null ? 0 : CountListBoxItems(list);
            Console.WriteLine("PERF servers=" + targets.Count + " windowOpenMs=" + openWatch.ElapsedMilliseconds +
                " listOpenMs=" + listWatch.ElapsedMilliseconds + " scrollMs=" + scrollTotalMs +
                " scrollAvgMs=" + scrollAvgMs + " realizedRows=" + realizedRows +
                " realizedAfterScroll=" + realizedAfterScroll);
            Check(list is not null && list.Items.Count == targets.Count && scroll is not null &&
                  realizedRows > 0 && realizedRows < 80 && realizedAfterScroll > 0 && realizedAfterScroll < 80,
                "Server list opens 600 servers with virtualization");
        }
        catch (Exception ex)
        {
            Check(false, "Server list performance benchmark threw " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { window?.Close(); } catch { }
            try
            {
                if (existed && originalText is not null)
                {
                    string? dir = Path.GetDirectoryName(settingsPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(settingsPath, originalText, new UTF8Encoding(false));
                }
                else if (!existed && File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(System.Windows.DependencyObject parent) where T : System.Windows.DependencyObject
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildren<T>(child)) yield return nested;
        }
    }

    private static T? FindVisualChild<T>(System.Windows.DependencyObject parent) where T : System.Windows.DependencyObject
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static int CountListBoxItems(System.Windows.DependencyObject parent)
    {
        int total = 0;
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is System.Windows.Controls.ListBoxItem) total++;
            total += CountListBoxItems(child);
        }
        return total;
    }

    private static void TestLeaseValidationAndQuarantine()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigLeaseTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var leasePath = Path.Combine(dir, "tunnel-lease.json");

            static JsonObject ValidLease(string mode = LeaseModes.OwnedActive)
            {
                bool owned = mode == LeaseModes.OwnedActive || mode == LeaseModes.Connecting;
                var o = new JsonObject
                {
                    ["connectionId"] = JsonValue.Create("11111111-2222-3333-4444-555555555555"),
                    ["mode"] = JsonValue.Create(mode),
                    ["reason"] = JsonValue.Create("connected"),
                    ["ownerPid"] = JsonValue.Create(owned ? 1234 : 0),
                    ["ownerProcessStartUtc"] = JsonValue.Create(owned ? "2026-12-25T10:00:00Z" : ""),
                    ["ownerSessionId"] = JsonValue.Create(1),
                    ["processHeartbeatUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                    ["monitorHeartbeatUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                    ["updatedAtUtc"] = JsonValue.Create("2026-12-25T10:00:05Z"),
                    ["tunnelServiceName"] = JsonValue.Create(ServiceManager.TunnelName),
                    ["adapterName"] = JsonValue.Create(ServiceManager.TunnelName),
                    ["endpointIp"] = JsonValue.Create("147.90.21.29"),
                    ["endpointIfIndex"] = JsonValue.Create(5),
                    ["endpointNextHop"] = JsonValue.Create("10.1.0.1"),
                    ["exePath"] = JsonValue.Create(@"C:\Program Files\PiaConfig\PiaConfig.exe"),
                };
                return o;
            }

            LeaseReadResult InspectObject(JsonObject obj)
            {
                File.WriteAllText(leasePath, obj.ToJsonString());
                return LeaseStore.Inspect(leasePath);
            }

            LeaseReadResult InspectRaw(string text)
            {
                File.WriteAllText(leasePath, text);
                return LeaseStore.Inspect(leasePath);
            }

            var missing = LeaseStore.Inspect(leasePath);
            Check(missing.Status == LeaseFileStatus.Missing && missing.Lease is null, "LeaseStore Inspect reports missing lease");
            var corrupt = InspectRaw("{ not valid json");
            Check(corrupt.Status == LeaseFileStatus.CorruptJson && corrupt.Lease is null && corrupt.Reason.Length > 0,
                "LeaseStore Inspect reports corrupt JSON");
            Check(InspectRaw("[1,2,3]").Status == LeaseFileStatus.InvalidLease, "Lease root array is invalid");

            foreach (var mode in new[] { LeaseModes.Connecting, LeaseModes.OwnedActive, LeaseModes.DetachedIntentional, LeaseModes.DetachedObserved })
            {
                var valid = InspectObject(ValidLease(mode));
                Check(valid.Status == LeaseFileStatus.Valid && valid.Lease is not null && valid.Lease.Mode == mode,
                    "Valid lease mode " + mode + " is accepted");
            }

            var missingId = ValidLease(); missingId.Remove("connectionId");
            Check(InspectObject(missingId).Status == LeaseFileStatus.InvalidLease && InspectObject(missingId).Reason.Contains("connectionId"),
                "Lease without connectionId is invalid");
            var badGuid = ValidLease(); badGuid["connectionId"] = JsonValue.Create("not-a-guid");
            Check(InspectObject(badGuid).Status == LeaseFileStatus.InvalidLease, "Lease with non-GUID connectionId is invalid");
            var badMode = ValidLease(); badMode["mode"] = JsonValue.Create("Sleeping");
            Check(InspectObject(badMode).Status == LeaseFileStatus.InvalidLease && InspectObject(badMode).Reason.Contains("mode"),
                "Lease with unknown mode is invalid");
            var badService = ValidLease(); badService["tunnelServiceName"] = JsonValue.Create("OtherTunnel");
            Check(InspectObject(badService).Status == LeaseFileStatus.InvalidLease && InspectObject(badService).Reason.Contains("tunnelServiceName"),
                "Lease with wrong tunnelServiceName is invalid");
            var badAdapter = ValidLease(); badAdapter["adapterName"] = JsonValue.Create("OtherAdapter");
            Check(InspectObject(badAdapter).Status == LeaseFileStatus.InvalidLease && InspectObject(badAdapter).Reason.Contains("adapterName"),
                "Lease with wrong adapterName is invalid");
            var noExe = ValidLease(); noExe.Remove("exePath");
            Check(InspectObject(noExe).Status == LeaseFileStatus.InvalidLease && InspectObject(noExe).Reason.Contains("exePath"),
                "Lease without exePath is invalid");
            var badHeartbeat = ValidLease(); badHeartbeat["processHeartbeatUtc"] = JsonValue.Create("not-a-timestamp");
            Check(InspectObject(badHeartbeat).Status == LeaseFileStatus.InvalidLease && InspectObject(badHeartbeat).Reason.Contains("processHeartbeatUtc"),
                "Lease with invalid processHeartbeatUtc is invalid");
            var badUpdated = ValidLease(); badUpdated["updatedAtUtc"] = JsonValue.Create("");
            Check(InspectObject(badUpdated).Status == LeaseFileStatus.InvalidLease && InspectObject(badUpdated).Reason.Contains("updatedAtUtc"),
                "Lease with empty updatedAtUtc is invalid");

            var ownedZeroPid = ValidLease(LeaseModes.OwnedActive); ownedZeroPid["ownerPid"] = JsonValue.Create(0);
            Check(InspectObject(ownedZeroPid).Status == LeaseFileStatus.InvalidLease && InspectObject(ownedZeroPid).Reason.Contains("ownerPid"),
                "OwnedActive lease requires ownerPid > 0");
            var ownedNoStart = ValidLease(LeaseModes.OwnedActive); ownedNoStart["ownerProcessStartUtc"] = JsonValue.Create("");
            Check(InspectObject(ownedNoStart).Status == LeaseFileStatus.InvalidLease && InspectObject(ownedNoStart).Reason.Contains("ownerProcessStartUtc"),
                "OwnedActive lease requires ownerProcessStartUtc");
            var connectingZeroPid = ValidLease(LeaseModes.Connecting); connectingZeroPid["ownerPid"] = JsonValue.Create(0);
            Check(InspectObject(connectingZeroPid).Status == LeaseFileStatus.InvalidLease, "Connecting lease requires ownerPid > 0");
            var detachedZeroPid = ValidLease(LeaseModes.DetachedObserved);
            Check(InspectObject(detachedZeroPid).Status == LeaseFileStatus.Valid, "Detached lease allows ownerPid 0 and empty start");

            var endpointNoIndex = ValidLease(); endpointNoIndex["endpointIfIndex"] = JsonValue.Create(0);
            Check(InspectObject(endpointNoIndex).Status == LeaseFileStatus.InvalidLease && InspectObject(endpointNoIndex).Reason.Contains("endpointIfIndex"),
                "Endpoint metadata requires endpointIfIndex > 0");
            var endpointBadNextHop = ValidLease(); endpointBadNextHop["endpointNextHop"] = JsonValue.Create("bad-ip");
            Check(InspectObject(endpointBadNextHop).Status == LeaseFileStatus.InvalidLease && InspectObject(endpointBadNextHop).Reason.Contains("endpointNextHop"),
                "Endpoint metadata requires a valid next hop");
            var endpointBadIp = ValidLease(); endpointBadIp["endpointIp"] = JsonValue.Create("300.1.1.1");
            Check(InspectObject(endpointBadIp).Status == LeaseFileStatus.InvalidLease && InspectObject(endpointBadIp).Reason.Contains("endpointIp"),
                "Endpoint metadata requires a valid IPv4 endpointIp");
            var endpointEmpty = ValidLease(LeaseModes.DetachedObserved);
            endpointEmpty["endpointIp"] = JsonValue.Create("");
            endpointEmpty["endpointIfIndex"] = JsonValue.Create(0);
            endpointEmpty["endpointNextHop"] = JsonValue.Create("");
            Check(InspectObject(endpointEmpty).Status == LeaseFileStatus.Valid,
                "Detached lease with empty endpoint metadata is accepted");
            var endpointIndexWithoutIp = ValidLease(LeaseModes.DetachedObserved);
            endpointIndexWithoutIp["endpointIp"] = JsonValue.Create("");
            endpointIndexWithoutIp["endpointNextHop"] = JsonValue.Create("");
            Check(InspectObject(endpointIndexWithoutIp).Status == LeaseFileStatus.InvalidLease,
                "Empty endpointIp with non-zero endpointIfIndex is invalid");

            var compat = ValidLease();
            compat["futureUnknownField"] = JsonValue.Create("ignored");
            compat["monitorHeartbeatUtc"] = JsonValue.Create("");
            Check(InspectObject(compat).Status == LeaseFileStatus.Valid, "Lease ignores unknown fields and allows empty monitor heartbeat");
            var pascal = ValidLease();
            var renamed = new JsonObject();
            foreach (var kv in pascal)
            {
                var name = char.ToUpperInvariant(kv.Key[0]) + kv.Key.Substring(1);
                renamed[name] = kv.Value?.DeepClone();
            }
            Check(InspectObject(renamed).Status == LeaseFileStatus.Valid, "Lease PascalCase property names remain compatible");

            var savedPath = Path.Combine(dir, "saved-lease.json");
            var lease = LeaseStore.NewLease(LeaseModes.OwnedActive, "connected");
            lease.EndpointIp = "147.90.21.29";
            lease.EndpointIfIndex = 5;
            lease.EndpointNextHop = "10.1.0.1";
            LeaseStore.Save(lease, savedPath);
            var loaded = LeaseStore.Load(savedPath);
            Check(loaded is not null && loaded.ConnectionId == lease.ConnectionId && loaded.Mode == LeaseModes.OwnedActive &&
                  loaded.HasEndpointMetadata && loaded.UpdatedAtUtc.Length > 0,
                "LeaseStore Save/Load round trip");
            Check(!File.Exists(savedPath + ".tmp"), "LeaseStore atomic write leaves no temp file");

            // ---- quarantine behavior
            var qPath = Path.Combine(dir, "quarantine.json");
            File.WriteAllText(qPath, "{ not valid json");
            bool quarantined = LeaseStore.TryQuarantineCorrupt(out var qOut, out var qErr, qPath);
            Check(quarantined && qErr is null && qOut is not null && !File.Exists(qPath) &&
                  Path.GetFileName(qOut!).StartsWith(LeaseStore.QuarantinePrefix) &&
                  Path.GetFileName(qOut!).EndsWith(LeaseStore.QuarantineSuffix) &&
                  File.ReadAllText(qOut!) == "{ not valid json",
                "Lease quarantine atomically renames and preserves content");
            Check(LeaseStore.TryQuarantineCorrupt(out var qMissing, out _, qPath) && qMissing is null,
                "Lease quarantine of a missing lease is a safe no-op");

            var validPath = Path.Combine(dir, "valid-for-q.json");
            File.WriteAllText(validPath, ValidLease().ToJsonString());
            Check(LeaseStore.QuarantineIfInvalid(out var noQ, out _, validPath) && noQ is null && File.Exists(validPath),
                "QuarantineIfInvalid leaves a valid lease untouched");
            File.WriteAllText(validPath, "{}");
            Check(LeaseStore.QuarantineIfInvalid(out var yesQ, out _, validPath) && yesQ is not null && !File.Exists(validPath),
                "QuarantineIfInvalid quarantines an invalid lease");

            var lockedPath = Path.Combine(dir, "locked-lease.json");
            File.WriteAllText(lockedPath, "{\"mode\":\"OwnedActive\"}");
            using (var lockStream = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool lockedQuarantine = LeaseStore.TryQuarantineCorrupt(out var lockedOut, out var lockedError, lockedPath, reason: "unknown mode");
                Check(!lockedQuarantine && lockedOut is null && !string.IsNullOrEmpty(lockedError),
                    "Lease quarantine failure reports an error when locked");
                Check(File.Exists(lockedPath) && File.ReadAllText(lockedPath) == "{\"mode\":\"OwnedActive\"}",
                    "Lease quarantine failure leaves original file intact");
            }
            bool retryQuarantine = LeaseStore.TryQuarantineCorrupt(out var retryPath, out _, lockedPath, reason: "unknown mode");
            Check(retryQuarantine && retryPath is not null && !File.Exists(lockedPath) &&
                  File.ReadAllText(retryPath!) == "{\"mode\":\"OwnedActive\"}",
                "Lease quarantine retry succeeds after lock release");

            var capDir = Path.Combine(dir, "cap");
            Directory.CreateDirectory(capDir);
            var capLease = Path.Combine(capDir, "tunnel-lease.json");
            for (int i = 0; i < 7; i++)
            {
                File.WriteAllText(capLease, "{bad " + i + "}");
                LeaseStore.TryQuarantineCorrupt(out _, out _, capLease);
            }
            Check(Directory.GetFiles(capDir, LeaseStore.QuarantinePrefix + "*" + LeaseStore.QuarantineSuffix).Length == 5,
                "Lease quarantine retains at most five historical corrupt lease files");

            var pruneDir = Path.Combine(dir, "prune");
            Directory.CreateDirectory(pruneDir);
            var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 7; i++)
            {
                var p = Path.Combine(pruneDir, "tunnel-lease.corrupt-20260101T00000" + i + ".000Z.json");
                File.WriteAllText(p, "x" + i);
                File.SetLastWriteTimeUtc(p, baseTime.AddMinutes(i));
            }
            LeaseStore.PruneQuarantine(pruneDir, 5);
            var kept = Directory.GetFiles(pruneDir, "tunnel-lease.corrupt-*.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList();
            Check(kept.Count == 5 && !kept.Contains("tunnel-lease.corrupt-20260101T000000.000Z.json") &&
                  !kept.Contains("tunnel-lease.corrupt-20260101T000001.000Z.json") &&
                  kept.Contains("tunnel-lease.corrupt-20260101T000006.000Z.json"),
                "Lease quarantine pruning keeps the five newest files");

            var wdPath = Path.Combine(dir, "watchdog-state.json");
            var wdState = new WatchdogState { ConnectionId = "abc", UnhealthyChecks = 1, DeadServerChecks = 2, LastRxBytes = 123456 };
            WatchdogStateStore.Save(wdState, wdPath);
            var wdLoaded = WatchdogStateStore.Load(wdPath);
            Check(wdLoaded is not null && wdLoaded.ConnectionId == "abc" && wdLoaded.UnhealthyChecks == 1,
                "WatchdogStateStore Save/Load round trip");
            Check(wdLoaded is not null && wdLoaded.DeadServerChecks == 2 && wdLoaded.LastRxBytes == 123456,
                "WatchdogStateStore round trip keeps detached liveness fields");
            File.WriteAllText(wdPath, "{broken");
            Check(WatchdogStateStore.Load(wdPath) is null, "WatchdogStateStore corrupt file returns null safely");
            WatchdogStateStore.Delete(wdPath);
            Check(!File.Exists(wdPath) && WatchdogStateStore.Load(wdPath) is null, "WatchdogStateStore Delete removes file");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestProcessIdentityAndLeaseUpdate()
    {
        var currentPid = Environment.ProcessId;
        var currentStart = ProcessIdentity.CurrentStartUtcIso();
        var currentSession = ProcessIdentity.CurrentSessionId();
        var nowIso = LeaseStore.NowIso();
        var lease = new TunnelLease
        {
            ConnectionId = Guid.NewGuid().ToString("N"),
            Mode = LeaseModes.OwnedActive,
            Reason = "connected",
            OwnerPid = currentPid,
            OwnerProcessStartUtc = currentStart,
            OwnerSessionId = currentSession,
            ProcessHeartbeatUtc = nowIso,
            MonitorHeartbeatUtc = nowIso,
            UpdatedAtUtc = nowIso,
            TunnelServiceName = ServiceManager.TunnelName,
            AdapterName = ServiceManager.TunnelName,
            ExePath = AppPaths.ExePath,
        };
        Check(ProcessIdentity.IsOwnerAlive(lease, out var aliveDetail), "ProcessIdentity accepts the live current owner process" + (aliveDetail.Length > 0 ? " (" + aliveDetail + ")" : ""));
        lease.OwnerProcessStartUtc = "2000-01-01T00:00:00Z";
        Check(!ProcessIdentity.IsOwnerAlive(lease, out var startDetail) && startDetail.Contains("process-start-mismatch"),
            "ProcessIdentity rejects a reused PID with a different start time");
        lease.OwnerProcessStartUtc = currentStart;
        int wrongSession = currentSession == 0 ? 1 : 0;
        lease.OwnerSessionId = wrongSession;
        Check(!ProcessIdentity.IsOwnerAlive(lease, out var sessionDetail) && sessionDetail.Contains("session-mismatch"),
            "ProcessIdentity rejects a different process session id (including session 0)");
        lease.OwnerSessionId = currentSession;
        lease.OwnerPid = 0;
        Check(!ProcessIdentity.IsOwnerAlive(lease, out var pidDetail) && pidDetail.Contains("no-owner-pid"),
            "ProcessIdentity treats ownerPid 0 as no live owner");
        int deadPid = 2000000000;
        var runningPids = new HashSet<int>(System.Diagnostics.Process.GetProcesses().Select(p => p.Id));
        while (runningPids.Contains(deadPid)) deadPid--;
        lease.OwnerPid = deadPid;
        Check(!ProcessIdentity.IsOwnerAlive(lease, out var deadDetail) && deadDetail.Contains("pid-not-found"),
            "ProcessIdentity rejects a missing owner process");
        lease.OwnerPid = currentPid;

        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigLeaseUpdateTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "tunnel-lease.json");
            LeaseStore.Save(lease, path);
            var before = LeaseStore.Load(path);
            string originalHeartbeat = before?.ProcessHeartbeatUtc ?? "";
            bool updated = LeaseStore.Update(l =>
            {
                l.ProcessHeartbeatUtc = "2026-12-25T12:34:56.0000000+00:00";
                l.MonitorHeartbeatUtc = "2026-12-25T12:34:57.0000000+00:00";
                return true;
            }, path);
            var after = LeaseStore.Load(path);
            Check(updated && after is not null &&
                  after.ProcessHeartbeatUtc == "2026-12-25T12:34:56.0000000+00:00" &&
                  after.MonitorHeartbeatUtc == "2026-12-25T12:34:57.0000000+00:00" &&
                  after.ConnectionId == lease.ConnectionId,
                "LeaseStore Update atomically updates heartbeat fields and preserves identity");
            Check(originalHeartbeat.Length > 0, "LeaseStore Save writes a process heartbeat timestamp");
            bool unchanged = LeaseStore.Update(l =>
            {
                l.ProcessHeartbeatUtc = "2030-01-01T00:00:00Z";
                return false;
            }, path);
            var afterNoop = LeaseStore.Load(path);
            Check(unchanged && afterNoop is not null && afterNoop.ProcessHeartbeatUtc == "2026-12-25T12:34:56.0000000+00:00",
                "LeaseStore Update leaves the lease unchanged when the mutator declines");
            File.Delete(path);
            Check(!LeaseStore.Update(l => true, path), "LeaseStore Update returns false when the lease is missing");
            File.WriteAllText(path, "{broken lease");
            Check(!LeaseStore.Update(l => true, path), "LeaseStore Update returns false for an invalid lease");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestLeaseMutexContentionAndTimeout()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigLeaseMutexTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "tunnel-lease.json");
            var lease = LeaseStore.NewLease(LeaseModes.OwnedActive, "connected");
            lease.EndpointIp = "147.90.21.29";
            lease.EndpointIfIndex = 5;
            lease.EndpointNextHop = "10.1.0.1";
            bool initialSave = LeaseStore.Save(lease, path, 2000, out var initialError);
            Check(initialSave && File.Exists(path), "Lease Save succeeds when lease mutex is free" + (initialError is not null ? " (" + initialError + ")" : ""));
            string baseline = File.ReadAllText(path);
            const int shortTimeout = 120;
            var changedLease = LeaseStore.NewLease(LeaseModes.OwnedActive, "changed");
            {
                using var held = NamedMutexGuard.TryAcquire(NamedMutexGuard.LeaseMutexName, 5000, out bool heldTimedOut, out var heldError);
                Check(held is not null && !heldTimedOut && heldError is null, "test holds the lease mutex for contention checks" + (heldError is not null ? " (" + heldError + ")" : ""));

                bool saveOk = LeaseStore.Save(changedLease, path, shortTimeout, out var saveErr);
                Check(!saveOk && saveErr is not null && saveErr.Contains("timeout") && File.ReadAllText(path) == baseline,
                    "Lease Save fails closed on lease mutex timeout and leaves the file unchanged" + (saveErr is not null ? " (" + saveErr + ")" : ""));

                bool deleteOk = LeaseStore.Delete(path, shortTimeout, out var delErr);
                Check(!deleteOk && delErr is not null && delErr.Contains("timeout") && File.Exists(path) && File.ReadAllText(path) == baseline,
                    "Lease Delete fails closed on lease mutex timeout and leaves the file unchanged" + (delErr is not null ? " (" + delErr + ")" : ""));

                bool updateOk = LeaseStore.Update(l =>
                {
                    l.Reason = "should-not-write";
                    return true;
                }, path, shortTimeout, out var updErr);
                Check(!updateOk && updErr is not null && updErr.Contains("timeout") && File.ReadAllText(path) == baseline,
                    "Lease Update fails closed on lease mutex timeout and leaves the file unchanged" + (updErr is not null ? " (" + updErr + ")" : ""));

                bool qOk = LeaseStore.TryQuarantineCorrupt(out var qOut, out var qErr, path, timeoutMs: shortTimeout);
                Check(!qOk && qOut is null && qErr is not null && qErr.Contains("timeout") && File.Exists(path) && File.ReadAllText(path) == baseline,
                    "Lease TryQuarantineCorrupt fails closed on lease mutex timeout and leaves the file unchanged" + (qErr is not null ? " (" + qErr + ")" : ""));

                bool qiOk = LeaseStore.QuarantineIfInvalid(out var qiOut, out var qiErr, path, timeoutMs: shortTimeout);
                Check(!qiOk && qiOut is null && qiErr is not null && qiErr.Contains("timeout") && File.Exists(path) && File.ReadAllText(path) == baseline,
                    "Lease QuarantineIfInvalid fails closed on lease mutex timeout and leaves the file unchanged" + (qiErr is not null ? " (" + qiErr + ")" : ""));

                var adoptedLease = LeaseStore.AdoptForCurrentProcess(null, "startup-adopt", out bool adoptedExisting, out var adoptErr, mutexTimeoutMs: shortTimeout);
                Check(adoptedLease is null && !adoptedExisting && adoptErr is not null && adoptErr.Contains("timeout"),
                    "Lease AdoptForCurrentProcess fails closed on lease mutex timeout" + (adoptErr is not null ? " (" + adoptErr + ")" : ""));

                bool marked = LeaseStore.MarkDetachedIntentional("user-exit", null, out var markErr, mutexTimeoutMs: shortTimeout);
                Check(!marked && markErr is not null && markErr.Contains("timeout"),
                    "Lease MarkDetachedIntentional fails closed on lease mutex timeout" + (markErr is not null ? " (" + markErr + ")" : ""));

                Check(File.Exists(path) && File.ReadAllText(path) == baseline,
                    "All failed-closed lease operations leave the lease file unchanged");
            }
            bool retrySave = LeaseStore.Save(changedLease, path, 2000, out var retrySaveErr);
            Check(retrySave && LeaseStore.Load(path)?.ConnectionId == changedLease.ConnectionId,
                "Lease Save succeeds after lease mutex contention clears" + (retrySaveErr is not null ? " (" + retrySaveErr + ")" : ""));
            bool retryDelete = LeaseStore.Delete(path, 2000, out var retryDelErr);
            Check(retryDelete && !File.Exists(path), "Lease Delete succeeds after lease mutex contention clears" + (retryDelErr is not null ? " (" + retryDelErr + ")" : ""));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestHeartbeatConcurrency()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigHeartbeatConcurrencyTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        LeaseHeartbeat? heartbeat = null;
        try
        {
            var path = Path.Combine(dir, "tunnel-lease.json");
            var lease = LeaseStore.NewLease(LeaseModes.OwnedActive, "connected");
            lease.EndpointIp = "147.90.21.29";
            lease.EndpointIfIndex = 5;
            lease.EndpointNextHop = "10.1.0.1";
            bool setupSaved = LeaseStore.Save(lease, path, 2000, out var setupErr);
            Check(setupSaved, "Heartbeat concurrency setup saves the initial lease" + (setupErr is not null ? " (" + setupErr + ")" : ""));
            string connectionId = lease.ConnectionId;
            heartbeat = new LeaseHeartbeat(connectionId, path, periodMs: 20);
            heartbeat.Start();

            bool heartbeatObserved = false;
            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline)
            {
                var current = LeaseStore.Load(path);
                if (current is not null && current.ConnectionId == connectionId &&
                    current.ProcessHeartbeatUtc != lease.ProcessHeartbeatUtc)
                {
                    heartbeatObserved = true;
                    break;
                }
                System.Threading.Thread.Sleep(25);
            }
            Check(heartbeatObserved, "LeaseHeartbeat updates processHeartbeatUtc concurrently on the lease file");

            bool serialized = true;
            string failure = "";
            for (int i = 0; i < 12 && serialized; i++)
            {
                var current = LeaseStore.Load(path);
                if (current is null || current.ConnectionId != connectionId)
                {
                    serialized = false;
                    failure = "lease invalid before save";
                    break;
                }
                current.Reason = "save-" + i;
                if (!LeaseStore.Save(current, path, 2000, out var saveErr))
                {
                    serialized = false;
                    failure = "save failed: " + (saveErr ?? "unknown");
                    break;
                }
                var afterSave = LeaseStore.Load(path);
                if (afterSave is null || afterSave.ConnectionId != connectionId || afterSave.Reason != "save-" + i)
                {
                    serialized = false;
                    failure = "lease mismatch after save";
                    break;
                }
                if (!LeaseStore.Delete(path, 2000, out var delErr) || File.Exists(path))
                {
                    serialized = false;
                    failure = "delete failed: " + (delErr ?? "unknown");
                    break;
                }
                System.Threading.Thread.Sleep(25);
                if (File.Exists(path))
                {
                    serialized = false;
                    failure = "heartbeat resurrected lease after delete";
                    break;
                }
                var fresh = LeaseStore.NewLease(LeaseModes.OwnedActive, "resume-" + i);
                fresh.ConnectionId = connectionId;
                if (!LeaseStore.Save(fresh, path, 2000, out var resumeErr))
                {
                    serialized = false;
                    failure = "re-save failed: " + (resumeErr ?? "unknown");
                    break;
                }
            }
            Check(serialized, "Heartbeat updates serialize with Lease Save and Delete" + (failure.Length > 0 ? " (" + failure + ")" : ""));

            bool quarantineOk = false;
            string quarantineFailure = "";
            using (var guard = NamedMutexGuard.TryAcquire(NamedMutexGuard.LeaseMutexName, 2000, out _, out var guardError))
            {
                if (guard is null)
                {
                    quarantineFailure = "could not hold lease mutex: " + (guardError ?? "unknown");
                }
                else
                {
                    File.WriteAllText(path, "{corrupt lease concurrency", new UTF8Encoding(false));
                }
            }
            if (quarantineFailure.Length == 0)
            {
                bool qOk = LeaseStore.TryQuarantineCorrupt(out var qPath, out var qErr, path, timeoutMs: 2000);
                if (qOk && qPath is not null && !File.Exists(path) && File.ReadAllText(qPath) == "{corrupt lease concurrency")
                {
                    quarantineOk = true;
                }
                else
                {
                    quarantineFailure = "qOk=" + qOk + " err=" + (qErr ?? "unknown");
                }
            }
            Check(quarantineOk, "Heartbeat updates serialize with lease quarantine" + (quarantineFailure.Length > 0 ? " (" + quarantineFailure + ")" : ""));

            var resumeLease = LeaseStore.NewLease(LeaseModes.OwnedActive, "after-quarantine");
            resumeLease.ConnectionId = connectionId;
            bool resumeSaved = LeaseStore.Save(resumeLease, path, 2000, out var afterQuarantineSaveErr);
            Check(resumeSaved, "Lease can be saved again after concurrent quarantine" + (afterQuarantineSaveErr is not null ? " (" + afterQuarantineSaveErr + ")" : ""));
            bool resumed = false;
            deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline)
            {
                var current = LeaseStore.Load(path);
                if (current is not null && current.ConnectionId == connectionId &&
                    current.ProcessHeartbeatUtc != resumeLease.ProcessHeartbeatUtc)
                {
                    resumed = true;
                    break;
                }
                System.Threading.Thread.Sleep(25);
            }
            Check(resumed, "LeaseHeartbeat resumes updating after quarantine and re-save");

            heartbeat.Dispose();
            heartbeat = null;
            Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "Heartbeat concurrency leaves no temporary lease files");
            var finalLease = LeaseStore.Load(path);
            Check(finalLease is not null && finalLease.ConnectionId == connectionId, "Lease remains valid after concurrent heartbeat operations");
        }
        finally
        {
            try { heartbeat?.Dispose(); } catch { }
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestWatchdogLogic()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        static LeaseOwnerFacts Facts(bool exists, bool startMatch, int processAgeSec, int monitorAgeSec, DateTimeOffset now)
        {
            return new LeaseOwnerFacts
            {
                ProcessExists = exists,
                ProcessStartMatches = startMatch,
                ProcessHeartbeatUtc = now.AddSeconds(-processAgeSec),
                MonitorHeartbeatUtc = now.AddSeconds(-monitorAgeSec),
            };
        }
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 0, 0, now), now) == OwnerState.Alive, "Watchdog owner fresh heartbeat is Alive");
        Check(WatchdogLogic.EvaluateOwner(Facts(false, true, 0, 0, now), now) == OwnerState.Lost, "Watchdog owner missing process is Lost");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, false, 0, 0, now), now) == OwnerState.Lost, "Watchdog owner start-time mismatch is Lost");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 44, 10, now), now) == OwnerState.Alive, "Watchdog process heartbeat 44s old is Alive");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 46, 10, now), now) == OwnerState.Lost, "Watchdog process heartbeat 46s old is Lost");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 10, 119, now), now) == OwnerState.Alive, "Watchdog monitor heartbeat 119s old is Alive");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 10, 121, now), now) == OwnerState.Unresponsive, "Watchdog monitor heartbeat 121s old is Unresponsive");
        Check(WatchdogLogic.EvaluateOwner(Facts(true, true, 50, 200, now), now) == OwnerState.Lost, "Watchdog stale process heartbeat takes precedence");

        static TunnelHealthFacts HealthyFacts()
        {
            return new TunnelHealthFacts
            {
                CaptureOk = true,
                ServiceExists = true,
                ServiceRunning = true,
                AdapterExists = true,
                AdapterUp = true,
                AdapterIfIndex = 12,
                Routes = new List<string> { "0.0.0.0/0|10.1.0.1|5|0", "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|12|0" },
                Dns = new List<string> { "12|10.0.0.243,10.0.0.242", "5|10.1.0.2" },
            };
        }
        Check(WatchdogLogic.EvaluateHealth(HealthyFacts()).Healthy, "Watchdog structural health accepts complete tunnel");
        var baseHealthy = HealthyFacts();
        var noService = new TunnelHealthFacts
        {
            CaptureOk = true,
            ServiceExists = false,
            ServiceRunning = false,
            AdapterExists = true,
            AdapterUp = true,
            AdapterIfIndex = 12,
            Routes = baseHealthy.Routes,
            Dns = baseHealthy.Dns,
        };
        var noServiceResult = WatchdogLogic.EvaluateHealth(noService);
        Check(!noServiceResult.Healthy && noServiceResult.Determinate && noServiceResult.Reasons.Contains("service-missing"),
            "Watchdog health detects missing service");
        var stopped = new TunnelHealthFacts { CaptureOk = true, ServiceExists = true, ServiceRunning = false, AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12 };
        Check(WatchdogLogic.EvaluateHealth(stopped).Reasons.Contains("service-not-running"), "Watchdog health detects stopped service");
        var adapterDown = new TunnelHealthFacts { CaptureOk = true, ServiceExists = true, ServiceRunning = true, AdapterExists = true, AdapterUp = false, AdapterIfIndex = 12 };
        Check(!WatchdogLogic.EvaluateHealth(adapterDown).Healthy, "Watchdog health detects down adapter");
        var missingRoute = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true, AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0" },
            Dns = new List<string> { "12|10.0.0.243" },
        };
        var missingRouteResult = WatchdogLogic.EvaluateHealth(missingRoute);
        Check(!missingRouteResult.Healthy && missingRouteResult.Reasons.Contains("route-128.0.0.0/1-missing"),
            "Watchdog health detects missing split route");
        var wrongIfRoute = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true, AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|5|0", "128.0.0.0/1|0.0.0.0|5|0" },
            Dns = new List<string> { "12|10.0.0.243" },
        };
        Check(!WatchdogLogic.EvaluateHealth(wrongIfRoute).Healthy, "Watchdog health ignores /1 routes on another interface");
        var missingDns = new TunnelHealthFacts
        {
            CaptureOk = true, ServiceExists = true, ServiceRunning = true, AdapterExists = true, AdapterUp = true, AdapterIfIndex = 12,
            Routes = new List<string> { "0.0.0.0/1|0.0.0.0|12|0", "128.0.0.0/1|0.0.0.0|12|0" },
            Dns = new List<string> { "12|", "5|10.1.0.2" },
        };
        Check(WatchdogLogic.EvaluateHealth(missingDns).Reasons.Contains("dns-missing"), "Watchdog health detects missing tunnel DNS");
        var captureFailed = new TunnelHealthFacts { CaptureOk = false };
        var captureResult = WatchdogLogic.EvaluateHealth(captureFailed);
        Check(!captureResult.Healthy && !captureResult.Determinate && captureResult.Reasons.Contains("capture-failed"),
            "Watchdog health marks failed capture as indeterminate");

        var routes = new List<string> { "147.90.21.29/32|10.1.0.1|5|1", "0.0.0.0/0|10.1.0.1|5|0" };
        Check(WatchdogLogic.HasExactEndpointRoute(routes, "147.90.21.29", 5, "10.1.0.1"), "Exact endpoint route tuple is detected");
        Check(!WatchdogLogic.HasExactEndpointRoute(routes, "147.90.21.29", 6, "10.1.0.1"), "Endpoint route tuple requires matching ifIndex");
        Check(!WatchdogLogic.HasExactEndpointRoute(routes, "147.90.21.29", 5, "10.1.0.2"), "Endpoint route tuple requires matching next hop");

        static TunnelLease MakeLease(string mode, string id = "lease-1")
        {
            return new TunnelLease
            {
                ConnectionId = id,
                Mode = mode,
                Reason = "connected",
                OwnerPid = mode == LeaseModes.OwnedActive || mode == LeaseModes.Connecting ? 100 : 0,
                OwnerProcessStartUtc = mode == LeaseModes.OwnedActive || mode == LeaseModes.Connecting ? "2026-01-01T11:00:00Z" : "",
                OwnerSessionId = 1,
                ProcessHeartbeatUtc = "2026-01-01T12:00:00Z",
                MonitorHeartbeatUtc = "2026-01-01T12:00:00Z",
                UpdatedAtUtc = "2026-01-01T12:00:00Z",
                TunnelServiceName = ServiceManager.TunnelName,
                AdapterName = ServiceManager.TunnelName,
                ExePath = @"C:\Program Files\PiaConfig\PiaConfig.exe",
            };
        }
        static WatchdogInputs Inputs(LeaseFileStatus status, TunnelLease? lease, TunnelHealthFacts health,
            OwnerState owner = OwnerState.Lost, bool stateFile = false, bool conf = false,
            string wdId = "", int prior = 0)
        {
            return new WatchdogInputs
            {
                LeaseStatus = status,
                Lease = lease,
                StateFileExists = stateFile,
                SessionConfExists = conf,
                Health = health,
                Owner = owner,
                WatchdogConnectionId = wdId,
                PreviousUnhealthyChecks = prior,
            };
        }

        var healthy = HealthyFacts();
        var dAlive = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), healthy, OwnerState.Alive));
        Check(!dAlive.AdoptDetachedObserved && !dAlive.IncrementUnhealthy && !dAlive.RunCleanup && !dAlive.RemoveTask && !dAlive.ResetUnhealthy,
            "OwnedActive with live owner is passive even when healthy");
        var unhealthyFacts = new TunnelHealthFacts { CaptureOk = true, ServiceExists = true, ServiceRunning = false };
        var dAliveUnhealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), unhealthyFacts, OwnerState.Alive));
        Check(dAliveUnhealthy.Action == "passive-owner-alive" && !dAliveUnhealthy.RunCleanup,
            "OwnedActive with live owner is passive even when tunnel looks unhealthy");
        var dAliveReset = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), healthy, OwnerState.Alive, prior: 1, wdId: "lease-1"));
        Check(dAliveReset.ResetUnhealthy && !dAliveReset.RunCleanup, "OwnedActive live owner clears stale unhealthy counter");

        var dLostHealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), healthy, OwnerState.Lost));
        Check(dLostHealthy.AdoptDetachedObserved && dLostHealthy.AdoptReason == "owner-lost" && !dLostHealthy.RunCleanup,
            "OwnedActive lost owner with healthy tunnel is adopted as DetachedObserved");
        var dUnresponsiveHealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), healthy, OwnerState.Unresponsive));
        Check(dUnresponsiveHealthy.AdoptDetachedObserved && dUnresponsiveHealthy.AdoptReason == "owner-unresponsive",
            "OwnedActive unresponsive owner with healthy tunnel is adopted");
        var dLostUnhealthy1 = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), unhealthyFacts, OwnerState.Lost));
        Check(dLostUnhealthy1.IncrementUnhealthy && !dLostUnhealthy1.RunCleanup && dLostUnhealthy1.NextUnhealthyChecks == 1 &&
              dLostUnhealthy1.CounterKey == "lease-1",
            "OwnedActive lost owner with unhealthy tunnel counts first failed check");
        var dLostUnhealthy2 = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), unhealthyFacts, OwnerState.Lost, prior: 1, wdId: "lease-1"));
        Check(dLostUnhealthy2.RunCleanup && !dLostUnhealthy2.IncrementUnhealthy && !dLostUnhealthy2.AdoptDetachedObserved,
            "OwnedActive lost owner with unhealthy tunnel cleans up on the second consecutive check");
        var dLostUnhealthyOther = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.OwnedActive), unhealthyFacts, OwnerState.Lost, prior: 1, wdId: "other"));
        Check(dLostUnhealthyOther.IncrementUnhealthy && !dLostUnhealthyOther.RunCleanup,
            "Unhealthy counter is reset when the connectionId changes");

        var dConnectingAlive = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.Connecting), unhealthyFacts, OwnerState.Alive));
        Check(dConnectingAlive.Action == "passive-owner-alive", "Connecting lease with live owner is passive");
        var dConnectingLostHealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.Connecting), healthy, OwnerState.Lost));
        Check(dConnectingLostHealthy.AdoptDetachedObserved, "Connecting lease with dead owner and healthy tunnel is adopted");
        var dConnectingLostUnhealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.Connecting), unhealthyFacts, OwnerState.Lost, prior: 1, wdId: "lease-1"));
        Check(dConnectingLostUnhealthy.RunCleanup, "Connecting lease with dead owner and unhealthy tunnel cleans up after two checks");

        var dDetachedHealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.DetachedIntentional), healthy, OwnerState.Lost));
        Check(!dDetachedHealthy.RunCleanup && !dDetachedHealthy.AdoptDetachedObserved && !dDetachedHealthy.RemoveTask,
            "DetachedIntentional healthy tunnel is preserved regardless of stale heartbeats");
        var dDetachedReset = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.DetachedIntentional), healthy, OwnerState.Lost, prior: 1, wdId: "lease-1"));
        Check(dDetachedReset.ResetUnhealthy, "Detached healthy tunnel resets unhealthy counter");
        var dObservedUnhealthy1 = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.DetachedObserved), unhealthyFacts, OwnerState.Lost));
        Check(dObservedUnhealthy1.IncrementUnhealthy && !dObservedUnhealthy1.RunCleanup, "DetachedObserved unhealthy tunnel needs two checks");
        var dObservedUnhealthy2 = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.DetachedObserved), unhealthyFacts, OwnerState.Lost, prior: 1, wdId: "lease-1"));
        Check(dObservedUnhealthy2.RunCleanup, "DetachedObserved unhealthy tunnel cleans up on second check");

        var dMissingHealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Missing, null, healthy));
        Check(dMissingHealthy.AdoptDetachedObserved && dMissingHealthy.AdoptReason == "startup-adopt",
            "Healthy tunnel with missing lease is adopted as DetachedObserved");
        var dMissingUnhealthy1 = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Missing, null, unhealthyFacts));
        Check(dMissingUnhealthy1.IncrementUnhealthy && !dMissingUnhealthy1.RunCleanup && dMissingUnhealthy1.CounterKey == WatchdogLogic.OrphanCounterKey,
            "Orphan unhealthy resources count first failed check");
        var dMissingUnhealthy2 = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Missing, null, unhealthyFacts, prior: 1, wdId: WatchdogLogic.OrphanCounterKey));
        Check(dMissingUnhealthy2.RunCleanup, "Orphan unhealthy resources clean up on second check");
        var noResources = new TunnelHealthFacts { CaptureOk = true };
        var dStaleState = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Missing, null, noResources, stateFile: true));
        Check(dStaleState.RunCleanup && !dStaleState.RemoveTask, "State file without resources triggers file cleanup without destructive decisions");
        var dStaleConf = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Missing, null, noResources, conf: true));
        Check(dStaleConf.RunCleanup, "session.conf without resources triggers cleanup");
        var idleHealth = new TunnelHealthFacts { CaptureOk = true };
        var dIdle = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Missing, null, idleHealth));
        Check(dIdle.RemoveTask && !dIdle.RunCleanup, "Idle watchdog self-removes the scheduled task");
        var dInvalidLeaseIdle = WatchdogLogic.Decide(Inputs(LeaseFileStatus.InvalidLease, null, idleHealth));
        Check(dInvalidLeaseIdle.QuarantineLease && dInvalidLeaseIdle.RunCleanup,
            "Invalid lease with no resources is quarantined through the stale-file cleanup path");
        var dInvalidLeaseHealthy = WatchdogLogic.Decide(Inputs(LeaseFileStatus.InvalidLease, null, healthy));
        Check(dInvalidLeaseHealthy.QuarantineLease && dInvalidLeaseHealthy.AdoptDetachedObserved && dInvalidLeaseHealthy.AdoptReason == "startup-adopt",
            "Invalid lease with healthy resources is quarantined and the tunnel adopted");
        var dCorruptLease = WatchdogLogic.Decide(Inputs(LeaseFileStatus.CorruptJson, null, healthy));
        Check(dCorruptLease.QuarantineLease, "Corrupt lease JSON is quarantined");
        var dCaptureFailedLease = WatchdogLogic.Decide(Inputs(LeaseFileStatus.Valid, MakeLease(LeaseModes.DetachedIntentional), captureFailed));
        Check(dCaptureFailedLease.SkipDestructive && !dCaptureFailedLease.RunCleanup && !dCaptureFailedLease.IncrementUnhealthy && !dCaptureFailedLease.RemoveTask,
            "Failed network capture skips all destructive and counter decisions");
        var dCaptureFailedInvalidLease = WatchdogLogic.Decide(Inputs(LeaseFileStatus.InvalidLease, null, captureFailed));
        Check(dCaptureFailedInvalidLease.SkipDestructive && dCaptureFailedInvalidLease.QuarantineLease,
            "Failed network capture still allows safe lease quarantine");

        var leaseActivity = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            LeaseHealth = LeaseFileStatus.Valid,
            Lease = MakeLease(LeaseModes.DetachedIntentional),
        };
        var pLease = RecoveryLogic.DecideStartupRecovery(leaseActivity);
        Check(pLease.RunDisconnectCleanup && !pLease.PreserveTunnel, "Startup recovery cleans stale lease when no tunnel resources exist");
        var activeInvalidLease = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Missing,
            LeaseHealth = LeaseFileStatus.InvalidLease,
            ServiceExists = true,
            ServiceRunning = true,
            CaptureOk = true,
            TunnelAdapterExists = true,
            TunnelAdapterUp = true,
        };
        var pActiveInvalidLease = RecoveryLogic.DecideStartupRecovery(activeInvalidLease);
        Check(pActiveInvalidLease.PreserveTunnel && pActiveInvalidLease.QuarantineCorruptLease && pActiveInvalidLease.ReportUnresolved && !pActiveInvalidLease.RunDisconnectCleanup,
            "Startup recovery preserves a healthy active tunnel with an invalid lease and quarantines the lease");
        var validConnectedInvalidLease = new RecoveryInspection
        {
            StateHealth = StateFileHealth.Valid,
            State = new PiaState { Status = "connected" },
            LeaseHealth = LeaseFileStatus.CorruptJson,
            ServiceExists = true,
            ServiceRunning = true,
        };
        var pValidInvalidLease = RecoveryLogic.DecideStartupRecovery(validConnectedInvalidLease);
        Check(pValidInvalidLease.PreserveTunnel && pValidInvalidLease.QuarantineCorruptLease,
            "Startup recovery preserves valid connected tunnel and quarantines corrupt lease");
    }

    private static void TestWatchdogTaskXml()
    {
        var expected = WatchdogTaskManager.ExpectedInstalledExe();
        Check(WatchdogTaskManager.ValidateExecutablePathCore(expected, expected, out _),
            "Watchdog task accepts the canonical installed executable path");
        string devPath = Path.Combine(Path.GetTempPath(), "PiaConfig.exe");
        Check(!WatchdogTaskManager.ValidateExecutablePathCore(devPath, expected, out var reason) && reason.Contains("installed path"),
            "Watchdog task rejects a non-installed executable path");
        Check(!WatchdogTaskManager.ValidateExecutablePathCore("", expected, out _), "Watchdog task rejects an empty executable path");
        Check(!WatchdogTaskManager.ValidateExecutablePathCore(expected, expected, out _) == false, "Watchdog task path validation is deterministic");

        var currentExe = AppPaths.ExePath;
        if (!WatchdogTaskManager.PathsEqual(currentExe, expected))
        {
            Check(!WatchdogTaskManager.ValidateInstalledExecutable(currentExe, out var installReason) &&
                  installReason.Contains("installed path"),
                "Watchdog installed executable validation rejects the test/dev location");
        }

        var xml = WatchdogTaskManager.BuildTaskXml(expected);
        bool taskXmlValid = WatchdogTaskManager.ValidateTaskXml(xml, expected, out var validReason);
        Check(taskXmlValid, "Generated watchdog task XML passes validation" + (validReason.Length > 0 ? " (" + validReason + ")" : ""));
        Check(xml.Contains("<Interval>PT1M</Interval>") && xml.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>") &&
              xml.Contains("<ExecutionTimeLimit>PT2M</ExecutionTimeLimit>") && xml.Contains("<Hidden>true</Hidden>"),
            "Watchdog task XML sets 60s repetition, IgnoreNew, PT2M limit and hidden");
        Check(xml.Contains("<UserId>S-1-5-18</UserId>") && xml.Contains("<RunLevel>HighestAvailable</RunLevel>") &&
              !xml.Contains("<LogonType>"),
            "Watchdog task XML runs as SYSTEM service account with highest privileges and no schema-invalid LogonType");
        Check(xml.Contains("<Arguments>watchdog</Arguments>") && xml.Contains(expected),
            "Watchdog task XML uses fixed action arguments and installed executable");
        Check(!xml.Contains("Password", StringComparison.OrdinalIgnoreCase) && !xml.Contains("<Password>"),
            "Watchdog task XML stores no password");

        var escapedXml = WatchdogTaskManager.BuildTaskXml(@"C:\Program Files\Pia&Config\PiaConfig.exe");
        Check(WatchdogTaskManager.ValidateTaskXml(escapedXml, @"C:\Program Files\Pia&Config\PiaConfig.exe", out _),
            "Watchdog task XML escapes special characters in the executable path");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml, devPath, out var wrongPathReason) && wrongPathReason.Contains("command"),
            "Watchdog task validator rejects wrong executable path");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml.Replace("<Arguments>watchdog</Arguments>", "<Arguments>watchdog --free</Arguments>"), expected, out var argsReason) &&
              argsReason.Contains("arguments"),
            "Watchdog task validator rejects non-fixed arguments");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml.Replace("<RunLevel>HighestAvailable</RunLevel>", "<RunLevel>LeastPrivilege</RunLevel>"), expected, out var runReason) &&
              runReason.Contains("run level"),
            "Watchdog task validator rejects a non-highest run level");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml.Replace("<UserId>S-1-5-18</UserId>", "<UserId>S-1-5-19</UserId>"), expected, out var userReason) &&
              userReason.Contains("SYSTEM"),
            "Watchdog task validator rejects a non-SYSTEM principal");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml.Replace("<Interval>PT1M</Interval>", "<Interval>PT5M</Interval>"), expected, out var intervalReason) &&
              intervalReason.Contains("PT1M"),
            "Watchdog task validator rejects a wrong repetition interval");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml.Replace("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>", "<MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>"), expected, out _),
            "Watchdog task validator rejects non-IgnoreNew multiple instances");
        Check(!WatchdogTaskManager.ValidateTaskXml(xml.Replace("<ExecutionTimeLimit>PT2M</ExecutionTimeLimit>", "<ExecutionTimeLimit>PT1H</ExecutionTimeLimit>"), expected, out _),
            "Watchdog task validator rejects a wrong execution time limit");
        Check(!WatchdogTaskManager.ValidateTaskXml("<Task><broken", expected, out var parseReason) && parseReason.Contains("parsed"),
            "Watchdog task validator rejects unparseable XML");
        Check(WatchdogTaskManager.ValidateTaskXml(xml, expected, out _),
            "Watchdog task validator accepts SYSTEM task XML without an explicit LogonType element");
        Check(WatchdogTaskManager.ValidateTaskXml(xml.Replace("<Enabled>true</Enabled><Hidden>true</Hidden>", "<Hidden>true</Hidden>"), expected, out _),
            "Watchdog task validator accepts task XML where default Enabled is omitted");
        Check(WatchdogTaskManager.ValidateTaskXml(xml.Replace("<Command>" + expected + "</Command>", "<Command>\"" + expected + "\"</Command>"), expected, out _),
            "Watchdog task validator accepts a quoted command path");

        const string startupExe = @"C:\Program Files\PiaConfig\PiaConfig.exe";
        string startupXml = StartupTaskManager.BuildTaskXml(startupExe, "TEST\\user");
        bool startupXmlValid = StartupTaskManager.ValidateTaskXml(startupXml, startupExe, out var startupReason);
        Check(startupXmlValid,
            "Generated startup task XML passes validation" + (startupReason.Length > 0 ? " (" + startupReason + ")" : ""));
        Check(startupXml.Contains("<LogonTrigger>") && startupXml.Contains("<LogonType>InteractiveToken</LogonType>") &&
              startupXml.Contains("<RunLevel>HighestAvailable</RunLevel>") &&
              startupXml.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>") &&
              startupXml.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>") &&
              startupXml.Contains("<UserId>TEST\\user</UserId>"),
            "Startup task XML uses a logon trigger, interactive token and no time limit");
        Check(startupXml.Contains(startupExe) && !startupXml.Contains("<Arguments>") &&
              StartupTaskManager.TaskName == "PiaConfigStartup",
            "Startup task XML runs the executable without arguments");
        Check(!StartupTaskManager.ValidateTaskXml(startupXml, devPath, out var startupWrongPath) &&
              startupWrongPath.Contains("command"),
            "Startup task validator rejects a wrong executable path");
        Check(!StartupTaskManager.ValidateTaskXml(
                  startupXml.Replace("<LogonType>InteractiveToken</LogonType>", "<LogonType>Password</LogonType>"),
                  startupExe, out var startupLogonReason) && startupLogonReason.Contains("InteractiveToken"),
            "Startup task validator rejects a non-interactive logon type");
        Check(!StartupTaskManager.ValidateTaskXml(
                  startupXml.Replace("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>", "<ExecutionTimeLimit>PT72H</ExecutionTimeLimit>"),
                  startupExe, out _),
            "Startup task validator rejects a finite execution time limit");
        Check(!StartupTaskManager.ValidateTaskXml(
                  startupXml.Replace("<LogonTrigger>", "<TimeTrigger>").Replace("</LogonTrigger>", "</TimeTrigger>"),
                  startupExe, out var startupTriggerReason) && startupTriggerReason.Contains("LogonTrigger"),
            "Startup task validator requires a logon trigger");
        Check(!StartupTaskManager.ValidateTaskXml(
                  startupXml.Replace("<UserId>TEST\\user</UserId>", "<UserId></UserId>"),
                  startupExe, out var startupUserReason) && startupUserReason.Contains("UserId"),
            "Startup task validator requires a principal user");
        Check(StartupTaskManager.ValidateTaskXml(
                  StartupTaskManager.BuildTaskXml(@"C:\Program Files\Pia&Config\PiaConfig.exe", "TEST\\user"),
                  @"C:\Program Files\Pia&Config\PiaConfig.exe", out _),
            "Startup task XML escapes special characters in the executable path");
    }

    private static void TestNamedMutexGuard()
    {
        var name = @"Global\PiaConfigUnitTestMutex-" + Guid.NewGuid().ToString("N");
        using var first = NamedMutexGuard.TryAcquire(name, 1000, out bool firstTimedOut, out var firstError);
        Check(first is not null && !firstTimedOut && firstError is null, "NamedMutexGuard acquires a fresh global mutex");
        if (first is not null)
        {
            using var second = NamedMutexGuard.TryAcquire(name, 150, out bool secondTimedOut, out var secondError);
            Check(second is null && secondTimedOut && secondError is null, "NamedMutexGuard second acquire times out while held");
        }
        first?.Dispose();
        using var third = NamedMutexGuard.TryAcquire(name, 2000, out bool thirdTimedOut, out var thirdError);
        Check(third is not null && !thirdTimedOut && thirdError is null, "NamedMutexGuard reacquires after release");
    }

    private sealed class FakeTestRoutes
    {
        public List<string> Routes { get; } = new();
        public PhysicalDefaultRoute? Gateway { get; set; } = new() { IfIndex = 5, NextHop = "10.0.0.1", Alias = "Ethernet" };
        public List<PlannedRouteCreate> Created { get; } = new();
        public List<PlannedRouteDelete> Deleted { get; } = new();
        public bool FailCreate { get; set; }
        public bool FailDelete { get; set; }

        public SystemState Capture()
        {
            return new SystemState
            {
                Routes = Routes.ToList(),
                DefaultRoute = Gateway,
            };
        }

        public void Create(PlannedRouteCreate route)
        {
            if (FailCreate) throw new PiaStepException("PC-7000", "injected create failure");
            Created.Add(route);
            Routes.Add($"{route.Prefix}/{route.PrefixLength}|{route.NextHop}|{route.IfIndex}|{route.Metric}");
        }

        public void Delete(PlannedRouteDelete route)
        {
            Deleted.Add(route);
            if (FailDelete) return;
            Routes.RemoveAll(entry =>
            {
                var parts = entry.Split('|');
                return parts.Length >= 3 &&
                       string.Equals(parts[0], route.Prefix + "/" + route.PrefixLength, StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(parts[1], route.NextHop ?? "", StringComparison.OrdinalIgnoreCase) &&
                       int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) && idx == route.IfIndex;
            });
        }
    }

    private static List<TemporaryRouteRecord> ReadTemporaryRouteRecords(string path)
    {
        try
        {
            if (!File.Exists(path)) return new List<TemporaryRouteRecord>();
            var file = JsonSerializer.Deserialize<TemporaryRouteFile>(
                File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return file?.Routes ?? new List<TemporaryRouteRecord>();
        }
        catch
        {
            return new List<TemporaryRouteRecord>();
        }
    }

    private static void TestTemporaryRouteManager()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigTempRoutes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string routeFile = Path.Combine(dir, "temporary-routes.json");
            var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var fake = new FakeTestRoutes();
            var manager = new TemporaryRouteManager(routeFile, fake.Capture, fake.Create, fake.Delete, () => now);
            manager.EnsureGatewayAvailable();
            using (var first = manager.Acquire("203.0.113.10"))
            {
                using (var second = manager.Acquire("203.0.113.10"))
                {
                    var records = ReadTemporaryRouteRecords(routeFile);
                    Check(first.Owned && second.Owned && fake.Created.Count == 1 && fake.Routes.Count == 1 &&
                          manager.ActiveCount == 1 && records.Count == 1 && records[0].RefCount == 2 &&
                          records[0].Ip == "203.0.113.10" && records[0].IfIndex == 5 &&
                          records[0].NextHop == "10.0.0.1" && records[0].OwnerPid == Environment.ProcessId &&
                          records[0].CreatedAtUtc == now &&
                          fake.Routes[0] == "203.0.113.10/32|10.0.0.1|5|1",
                        "temporary route manager creates one /32 route via the physical gateway and records refcount 2");
                }
                Check(fake.Routes.Count == 1 && fake.Deleted.Count == 0 && File.Exists(routeFile) &&
                      ReadTemporaryRouteRecords(routeFile).Single().RefCount == 1,
                    "temporary route manager keeps the shared route and decrements refcount until the last release");
            }
            Check(fake.Routes.Count == 0 && fake.Deleted.Count == 1 && !File.Exists(routeFile) &&
                  manager.ActiveCount == 0 &&
                  fake.Deleted[0].Prefix == "203.0.113.10" && fake.Deleted[0].PrefixLength == 32 &&
                  fake.Deleted[0].IfIndex == 5 && fake.Deleted[0].NextHop == "10.0.0.1",
                "temporary route manager removes the route and registry file after the last release");

            fake.Routes.Add("198.51.100.7/32|10.0.0.1|5|1");
            using (var existing = manager.Acquire("198.51.100.7"))
            {
                Check(!existing.Owned && fake.Created.Count == 1 && fake.Routes.Count == 1 && !File.Exists(routeFile),
                    "temporary route manager leaves a pre-existing /32 route untouched and does not record it");
            }
            Check(fake.Routes.Count == 1 && fake.Deleted.Count == 1 &&
                  fake.Routes[0] == "198.51.100.7/32|10.0.0.1|5|1",
                "temporary route manager does not delete a route it did not create");
            fake.Routes.Add("198.51.100.8/32|10.9.9.1|7|1");
            using (var otherGatewayExisting = manager.Acquire("198.51.100.8"))
            {
                Check(!otherGatewayExisting.Owned && fake.Created.Count == 1 && fake.Deleted.Count == 1 &&
                      fake.Routes.Contains("198.51.100.8/32|10.9.9.1|7|1"),
                    "temporary route manager also preserves a pre-existing /32 route on another interface tuple");
            }

            var crashFake = new FakeTestRoutes();
            var crashManager = new TemporaryRouteManager(routeFile, crashFake.Capture, crashFake.Create, crashFake.Delete);
            var crashHandle = crashManager.Acquire("203.0.113.20");
            Check(!crashHandle.IsDisposed && crashFake.Routes.Count == 1 && File.Exists(routeFile),
                "temporary route manager crash scenario leaves the route and registry file behind");
            var cleanupManager = new TemporaryRouteManager(routeFile, crashFake.Capture, crashFake.Create, crashFake.Delete);
            int removed = cleanupManager.CleanupStale();
            Check(removed == 1 && crashFake.Routes.Count == 0 && crashFake.Deleted.Count == 1 && !File.Exists(routeFile),
                "temporary route crash cleanup removes recorded routes after an abrupt close");

            var retryFake = new FakeTestRoutes();
            var retryManager = new TemporaryRouteManager(routeFile, retryFake.Capture, retryFake.Create, retryFake.Delete);
            var retryHandle = retryManager.Acquire("203.0.113.21");
            retryFake.FailDelete = true;
            int retryRemoved = new TemporaryRouteManager(routeFile, retryFake.Capture, retryFake.Create, retryFake.Delete).CleanupStale();
            Check(retryRemoved == 0 && retryFake.Routes.Count == 1 && File.Exists(routeFile),
                "temporary route cleanup keeps the registry entry when route deletion fails");
            retryFake.FailDelete = false;
            int retryRemoved2 = new TemporaryRouteManager(routeFile, retryFake.Capture, retryFake.Create, retryFake.Delete).CleanupStale();
            Check(retryRemoved2 == 1 && retryFake.Routes.Count == 0 && !File.Exists(routeFile),
                "temporary route cleanup retries and removes routes after a failed deletion");

            var missingFake = new FakeTestRoutes { Gateway = null };
            var missingManager = new TemporaryRouteManager(routeFile, missingFake.Capture, missingFake.Create, missingFake.Delete);
            bool gatewayErr = false;
            bool acquireErr = false;
            try { missingManager.EnsureGatewayAvailable(); }
            catch (PiaStepException ex) { gatewayErr = ex.Code == TemporaryRouteManager.GatewayMissingCode; }
            try { using var handle = missingManager.Acquire("203.0.113.30"); }
            catch (PiaStepException ex) { acquireErr = ex.Code == TemporaryRouteManager.GatewayMissingCode; }
            Check(gatewayErr && acquireErr && missingFake.Created.Count == 0 && !File.Exists(routeFile) &&
                  UserMessages.PersianError(TemporaryRouteManager.GatewayMissingCode) == TemporaryRouteManager.GatewayMissingMessage &&
                  MainWindowService.DescribeSpeedError("PC-6011: missing gateway") == TemporaryRouteManager.GatewayMissingMessage,
                "temporary route manager reports a clear Persian error and creates nothing when the physical gateway is missing");
            Check(TemporaryRouteManager.GatewayMissingMessage.Contains("پیش فرض سیستم") &&
                  !TemporaryRouteManager.GatewayMissingMessage.Contains("بیرون از تونل") &&
                  TemporaryRouteManager.RouteSetupFailedMessage.Contains("پیش فرض سیستم") &&
                  !TemporaryRouteManager.RouteSetupFailedMessage.Contains("بیرون از تونل"),
                "temporary route messages refer to the system default route instead of outside the tunnel");

            var failFake = new FakeTestRoutes { FailCreate = true };
            var failManager = new TemporaryRouteManager(routeFile, failFake.Capture, failFake.Create, failFake.Delete);
            bool createErr = false;
            try { using var handle = failManager.Acquire("203.0.113.31"); }
            catch (PiaStepException ex)
            {
                createErr = ex.Code == TemporaryRouteManager.RouteSetupFailedCode &&
                            failFake.Routes.Count == 0 && !File.Exists(routeFile) &&
                            UserMessages.PersianError("PC-6012: x") == TemporaryRouteManager.RouteSetupFailedMessage;
            }
            Check(createErr && failManager.ActiveCount == 0,
                "temporary route manager reports PC-6012 and leaves no registry on route creation failure");

            var connectedStatus = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "198.51.100.1" };
            var connectedTarget = MakeServerPanelTarget("us_california", "US California", "US", "198.51.100.1", "S1");
            var otherTarget = MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "203.0.113.9", "S2");
            Check(HealthTester.ShouldUseTemporaryRoute(connectedStatus, otherTarget) &&
                  !HealthTester.ShouldUseTemporaryRoute(connectedStatus, connectedTarget) &&
                  !HealthTester.ShouldUseTemporaryRoute(new QuickStatus { Connected = false, Region = "us_california", ServerIp = "198.51.100.1" }, otherTarget),
                "temporary route policy applies only to other servers while connected; the connected server keeps the in-tunnel path");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestOutsideTunnelTestRoutes()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigOutsideTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string dummyWireproxy = Path.Combine(dir, "wireproxy-awg.exe");
            File.WriteAllText(dummyWireproxy, "dummy");
            string tempHealth = Path.Combine(dir, "health");
            Directory.CreateDirectory(tempHealth);
            string routeFile = Path.Combine(dir, "temporary-routes.json");
            var connectedStatus = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "198.51.100.1" };
            var targetOther = MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "203.0.113.9", "S2");

            var fake = new FakeTestRoutes();
            var manager = new TemporaryRouteManager(routeFile, fake.Capture, fake.Create, fake.Delete);
            bool healthSawRoute = false;
            bool addKeyCalled = false;
            var health = new HealthTester(
                dummyWireproxy, tempHealth, manager, () => connectedStatus,
                _ => Task.FromResult("test-token"),
                (target, pubKey, ct) =>
                {
                    addKeyCalled = true;
                    healthSawRoute = fake.Routes.Count == 1 &&
                                     fake.Routes[0].StartsWith("203.0.113.9/32|10.0.0.1|5|", StringComparison.OrdinalIgnoreCase);
                    return Task.FromException<AwgKeyResponse>(new PiaStepException("PC-2006", "injected add-awg-key failure"));
                });
            var healthResults = health.RunAsync(new[] { targetOther }, null, CancellationToken.None, concurrency: 1).GetAwaiter().GetResult();
            Check(addKeyCalled && healthSawRoute && fake.Created.Count == 1 && healthResults.Count == 1 &&
                  !healthResults[0].Healthy && healthResults[0].Error.Contains("PC-2006") &&
                  fake.Routes.Count == 0 && fake.Deleted.Count == 1 && !File.Exists(routeFile),
                "health test creates the temporary /32 route before add-awg-key and removes it after a failed test");

            fake = new FakeTestRoutes();
            manager = new TemporaryRouteManager(routeFile, fake.Capture, fake.Create, fake.Delete);
            using var healthCancelCts = new CancellationTokenSource();
            bool healthCancelSawRoute = false;
            var healthCancel = new HealthTester(
                dummyWireproxy, tempHealth, manager, () => connectedStatus,
                _ => Task.FromResult("test-token"),
                (target, pubKey, ct) =>
                {
                    healthCancelSawRoute = fake.Routes.Count == 1;
                    healthCancelCts.Cancel();
                    return Task.FromException<AwgKeyResponse>(new OperationCanceledException(ct));
                });
            var cancelResults = healthCancel.RunAsync(new[] { targetOther }, null, healthCancelCts.Token, concurrency: 1).GetAwaiter().GetResult();
            Check(healthCancelSawRoute && cancelResults.Count == 0 &&
                  fake.Routes.Count == 0 && fake.Deleted.Count == 1 && !File.Exists(routeFile),
                "health test releases the temporary route when cancelled");

            fake = new FakeTestRoutes();
            manager = new TemporaryRouteManager(routeFile, fake.Capture, fake.Create, fake.Delete);
            bool speedSawRoute = false;
            var speed = new WireproxySpeedTester(
                5_000_000, dummyWireproxy, tempHealth, manager, () => connectedStatus,
                _ => Task.FromResult("test-token"),
                (target, pubKey, ct) =>
                {
                    speedSawRoute = fake.Routes.Count == 1 &&
                                    fake.Routes[0].StartsWith("203.0.113.9/32|10.0.0.1|5|", StringComparison.OrdinalIgnoreCase);
                    return Task.FromException<AwgKeyResponse>(new PiaStepException("PC-2006", "injected add-awg-key failure"));
                });
            var speedResult = speed.RunAsync(targetOther, null, CancellationToken.None).GetAwaiter().GetResult();
            Check(speedSawRoute && !speedResult.Ok && speedResult.Error.Contains("PC-2006") &&
                  fake.Routes.Count == 0 && fake.Deleted.Count == 1 && !File.Exists(routeFile),
                "wireproxy speed test creates the temporary /32 route before add-awg-key and removes it after error");

            fake = new FakeTestRoutes();
            manager = new TemporaryRouteManager(routeFile, fake.Capture, fake.Create, fake.Delete);
            using var speedCancelCts = new CancellationTokenSource();
            bool speedCancelSawRoute = false;
            var speedCancel = new WireproxySpeedTester(
                5_000_000, dummyWireproxy, tempHealth, manager, () => connectedStatus,
                _ => Task.FromResult("test-token"),
                (target, pubKey, ct) =>
                {
                    speedCancelSawRoute = fake.Routes.Count == 1;
                    speedCancelCts.Cancel();
                    return Task.FromException<AwgKeyResponse>(new OperationCanceledException(ct));
                });
            var speedCancelResult = speedCancel.RunAsync(targetOther, null, speedCancelCts.Token).GetAwaiter().GetResult();
            Check(speedCancelSawRoute && speedCancelResult.Canceled &&
                  fake.Routes.Count == 0 && fake.Deleted.Count == 1 && !File.Exists(routeFile),
                "wireproxy speed test releases the temporary route when cancelled");

            var missingFake = new FakeTestRoutes { Gateway = null };
            var missingManager = new TemporaryRouteManager(routeFile, missingFake.Capture, missingFake.Create, missingFake.Delete);
            bool addKeyNotCalled = true;
            bool healthGatewayError = false;
            var healthMissing = new HealthTester(
                dummyWireproxy, tempHealth, missingManager, () => connectedStatus,
                _ => Task.FromResult("test-token"),
                (target, pubKey, ct) =>
                {
                    addKeyNotCalled = false;
                    return Task.FromResult(new AwgKeyResponse());
                });
            try
            {
                healthMissing.RunAsync(new[] { targetOther }, null, CancellationToken.None, concurrency: 1).GetAwaiter().GetResult();
            }
            catch (PiaStepException ex)
            {
                healthGatewayError = ex.Code == TemporaryRouteManager.GatewayMissingCode;
            }
            Check(healthGatewayError && addKeyNotCalled && missingFake.Created.Count == 0 && !File.Exists(routeFile),
                "health test fails clearly with PC-6011 and does not run inside the tunnel when no physical gateway exists");
            var speedMissing = new WireproxySpeedTester(
                5_000_000, dummyWireproxy, tempHealth, missingManager, () => connectedStatus,
                _ => Task.FromResult("test-token"),
                (target, pubKey, ct) => Task.FromResult(new AwgKeyResponse()));
            var speedMissingResult = speedMissing.RunAsync(targetOther, null, CancellationToken.None).GetAwaiter().GetResult();
            Check(!speedMissingResult.Ok && speedMissingResult.Error.Contains(TemporaryRouteManager.GatewayMissingCode) &&
                  MainWindowService.DescribeSpeedError(speedMissingResult.Error) == TemporaryRouteManager.GatewayMissingMessage &&
                  missingFake.Created.Count == 0,
                "wireproxy speed test reports PC-6011 instead of falling back to testing inside the tunnel when gateway is missing");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestHealthLogic()
    {
        var favTargetA = MakeServerPanelTarget("us_california", "US California", "US", "10.0.0.1", "Server-1");
        var favTargetB = MakeServerPanelTarget("nl_amsterdam", "NL Amsterdam", "NL", "10.0.0.3", "Server-3");
        var favTargetC = MakeServerPanelTarget("tr_so", "TR Istanbul Streaming Optimized", "TR", "10.0.0.5", "Server-5");
        var favAll = new List<ServerTarget> { favTargetA, favTargetB, favTargetC };
        var favKeys = new List<string>
        {
            MainLogic.FavoriteKey(favTargetC),
            "missing|Server-X",
            MainLogic.FavoriteKey(favTargetA),
            MainLogic.FavoriteKey(favTargetC),
        };
        var favSelected = ServerHealthLogic.SelectFavoriteTargets(favAll, favKeys);
        Check(favSelected.Count == 2 && favSelected[0].Key == favTargetC.Key && favSelected[1].Key == favTargetA.Key &&
              ServerHealthLogic.SelectFavoriteTargets(favAll, Array.Empty<string>()).Count == 0,
            "ServerHealthLogic selects all resolvable favorites in order for the favorites health test");
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var cooldown = TimeSpan.FromMinutes(30);
        var serverA = new ServerEntry("1.1.1.1", "a", 1338);
        var keyA = ServerHealthLogic.ServerKey("us_california", serverA);
        Check(ServerHealthLogic.GetStatus(null, now, cooldown) == HealthStatus.Untested, "Health null record is untested");
        var healthy = new ServerHealthRecord { ServerKey = keyA, Healthy = true, LatencyMs = 90, TestedAtUtc = now.AddMinutes(-5) };
        Check(ServerHealthLogic.GetStatus(healthy, now, cooldown) == HealthStatus.Healthy, "Health healthy record stays healthy");
        var failedRecent = new ServerHealthRecord { ServerKey = keyA, Healthy = false, TestedAtUtc = now.AddMinutes(-10) };
        Check(ServerHealthLogic.GetStatus(failedRecent, now, cooldown) == HealthStatus.Failed, "Health recent failure is failed");
        var failedOld = new ServerHealthRecord { ServerKey = keyA, Healthy = false, TestedAtUtc = now.AddMinutes(-31) };
        Check(ServerHealthLogic.GetStatus(failedOld, now, cooldown) == HealthStatus.Untested, "Health expired failure becomes testable/untested");

        var regionUs = new RegionInfo { Id = "us_california", Name = "US California", Country = "US", AwgServers = new List<ServerEntry> { new("1.1.1.1", "a", 1338), new("1.1.1.2", "a2", 1338) } };
        var regionUs2 = new RegionInfo { Id = "us_texas", Name = "US Texas", Country = "US", AwgServers = new List<ServerEntry> { new("2.2.2.1", "b", 1338) } };
        var regionGl = new RegionInfo { Id = "greenland", Name = "Greenland", Country = "GL", AwgServers = new List<ServerEntry> { new("3.3.3.1", "c", 1338) } };
        var targets = ServerHealthLogic.Flatten(new[] { regionUs, regionUs2, regionGl });
        Check(targets.Count == 4, "Health Flatten returns all AWG servers");

        var records = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targets[0].Key] = new ServerHealthRecord { ServerKey = targets[0].Key, Healthy = true, LatencyMs = 150, TestedAtUtc = now.AddMinutes(-1) },
            [targets[1].Key] = new ServerHealthRecord { ServerKey = targets[1].Key, Healthy = true, LatencyMs = 60, TestedAtUtc = now.AddMinutes(-1) },
            [targets[2].Key] = new ServerHealthRecord { ServerKey = targets[2].Key, Healthy = false, TestedAtUtc = now.AddMinutes(-10), Error = "timeout" },
        };
        var sorted = ServerHealthLogic.SortForDisplay(targets, records, now, cooldown);
        Check(sorted[0].Key == targets[1].Key && sorted[1].Key == targets[0].Key, "Health sort puts healthy servers first by latency");
        Check(sorted[2].Key == targets[3].Key && sorted[3].Key == targets[2].Key, "Health sort puts untested before failed");

        var defaults = ServerHealthLogic.BuildDefaultTestSet(targets, new[] { "us_california" }, records, now, cooldown);
        Check(defaults.Count == 3, "Health default set = favorite region servers + one server per other country");
        Check(defaults.Any(t => t.Key == targets[3].Key), "Health default set picks one server per country");
        Check(defaults.Any(t => t.Key == targets[0].Key) && defaults.Any(t => t.Key == targets[1].Key), "Health default set includes favorite region servers");
        Check(defaults.All(t => t.Key != targets[2].Key), "Health default set skips the second US server");

        var recordsGreenlandFailed = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targets[3].Key] = new ServerHealthRecord { ServerKey = targets[3].Key, Healthy = false, TestedAtUtc = now.AddMinutes(-5) },
        };
        var defaultsNoFav = ServerHealthLogic.BuildDefaultTestSet(targets, Array.Empty<string>(), recordsGreenlandFailed, now, cooldown);
        Check(defaultsNoFav.Count == 1 && defaultsNoFav[0].Key == targets[0].Key, "Health default set skips recently failed servers");
        var defaultsServerFav = ServerHealthLogic.BuildDefaultTestSet(targets, new[] { MainLogic.FavoriteKey(targets[0]) }, records, now, cooldown);
        Check(defaultsServerFav.Count == 2 && defaultsServerFav.Any(t => t.Key == targets[0].Key) &&
              defaultsServerFav.All(t => t.Key != targets[1].Key) && defaultsServerFav.Any(t => t.Key == targets[3].Key),
            "Health default set includes only the favorite server of a multi-server region");

        var recordsGreenlandOld = new Dictionary<string, ServerHealthRecord>(StringComparer.OrdinalIgnoreCase)
        {
            [targets[3].Key] = new ServerHealthRecord { ServerKey = targets[3].Key, Healthy = false, TestedAtUtc = now.AddMinutes(-31) },
        };
        var defaultsExpired = ServerHealthLogic.BuildDefaultTestSet(targets, Array.Empty<string>(), recordsGreenlandOld, now, cooldown);
        Check(defaultsExpired.Count == 2 && defaultsExpired.Any(t => t.Key == targets[3].Key), "Health default set retests expired failures");

        Check(ServerHealthLogic.BuildFullTestSet(targets).Count == 4, "Health full set includes all servers");

        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigHealthTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var healthPath = Path.Combine(dir, "server-health.json");
        try
        {
            var store = new ServerHealthStore(healthPath);
            store.Records[keyA] = healthy;
            store.Save();
            var loaded = ServerHealthStore.Load(healthPath);
            Check(loaded.Records.ContainsKey(keyA) && loaded.Records[keyA].Healthy && loaded.Records[keyA].LatencyMs == 90, "HealthStore round trip");

            var tokenPath = Path.Combine(dir, "token.dat");
            TokenStore.Save("user1", "tok-secret-abc", tokenPath);
            Check(TokenStore.TryLoad("user1", TimeSpan.FromHours(1), tokenPath) == "tok-secret-abc", "TokenStore round trip");
            Check(TokenStore.TryLoad("other", TimeSpan.FromHours(1), tokenPath) == null, "TokenStore ignores other username");
            var obtained = TokenStore.TryGetObtainedAtUtc("user1", tokenPath);
            Check(obtained.HasValue && Math.Abs((DateTimeOffset.UtcNow - obtained.Value).TotalMinutes) < 5 &&
                  TokenStore.TryGetObtainedAtUtc("other", tokenPath) == null &&
                  TokenStore.TryGetObtainedAtUtc("", tokenPath) == null,
                "TokenStore exposes token acquisition time for the matching user only");
            var tokenRaw = File.ReadAllText(tokenPath);
            Check(!tokenRaw.Contains("tok-secret-abc"), "TokenStore stores encrypted token (no plaintext)");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        Check(MainLogic.FilterServerTargets(targets, "1.1.1.2", false, Array.Empty<string>()).Count == 1, "MainLogic server search by ip");
        Check(MainLogic.FilterServerTargets(targets, "", true, new[] { "greenland" }).Single().RegionId == "greenland", "MainLogic server favorites filter");

        var resp = new AwgKeyResponse
        {
            PeerIp = "10.107.4.142",
            ServerKey = "c2VydmVyS2V5c2VydmVyS2V5c2VydmVyS2V5c2VydmVyS2V5MQ==",
            ServerIp = "147.90.21.29",
            ServerPort = 1338,
            DnsServers = new List<string> { "10.0.0.243", "10.0.0.242" },
            Obfuscation = new Dictionary<string, string>
            {
                ["jc"] = "5", ["jmin"] = "25", ["jmax"] = "100", ["s1"] = "5", ["s2"] = "3",
                ["h1"] = "1234567891", ["h2"] = "1234567892", ["h3"] = "1234567893", ["h4"] = "1234567894",
            },
        };
        var wp = ConfigBuilder.BuildWireproxy(resp, "cHJpdmF0ZWtleXByaXZhdGVrZXlwcml2YXRla2V5cHJpdmF0ZTE=", 25344);
        Check(wp.Text.Contains("[Socks5]") && wp.Text.Contains("BindAddress = 127.0.0.1:25344"), "Wireproxy config has Socks5 BindAddress");
        Check(!wp.Text.Contains("Table = off") && wp.Text.Contains("AllowedIPs = 0.0.0.0/0"), "Wireproxy config has full AllowedIPs and no Table=off");
        Check(wp.Text.Contains("Jc = 5") && wp.Text.Contains("H4 = 1234567894") && wp.Text.Contains("Endpoint = 147.90.21.29:1338"), "Wireproxy config includes AWG parameters and endpoint");

        var socksReq = Socks5Http.BuildConnectRequest("example.com", 80);
        Check(socksReq.Length == 7 + 11 && socksReq[0] == 5 && socksReq[1] == 1 && socksReq[3] == 3 && socksReq[4] == 11 && socksReq[^2] == 0 && socksReq[^1] == 80, "Socks5 connect request encodes domain and port");
    }

    private static void RunHealthIntegration()
    {
        var resultPath = Environment.GetEnvironmentVariable("PIACONFIG_HEALTH_RESULT_PATH");
        var output = new Dictionary<string, object?>
        {
            ["ran"] = true,
            ["status"] = "failed",
            ["targets"] = 0,
            ["completed"] = 0,
            ["healthy"] = 0,
            ["failed"] = 0,
            ["latenciesMs"] = new List<long>(),
            ["routesUnchanged"] = false,
            ["dnsUnchanged"] = false,
            ["tempClean"] = false,
            ["processesClean"] = false,
            ["errors"] = new List<string>(),
        };
        var errors = (List<string>)output["errors"]!;
        bool ok = true;
        try
        {
            var wireproxy = Environment.GetEnvironmentVariable("PIACONFIG_TEST_WIREPROXY");
            if (string.IsNullOrWhiteSpace(wireproxy) || !File.Exists(wireproxy))
            {
                errors.Add("PIACONFIG_TEST_WIREPROXY not set or missing");
                Check(false, "health integration: wireproxy path available");
                ok = false;
            }
            else
            {
                var list = PiaApi.GetServerListAsync().GetAwaiter().GetResult();
                var targets = ServerHealthLogic.Flatten(list.Regions)
                    .Where(t => string.Equals(t.RegionId, "us_california", StringComparison.OrdinalIgnoreCase))
                    .Take(2)
                    .ToList();
                if (targets.Count == 0) targets = ServerHealthLogic.Flatten(list.Regions).Take(2).ToList();
                Check(targets.Count > 0, "health integration: server targets available");
                output["targets"] = targets.Count;
                if (targets.Count == 0)
                {
                    ok = false;
                }
                else
                {
                    var before = NetworkOps.CaptureState();
                    var tempDir = Path.Combine(Path.GetTempPath(), "PiaConfigHealthTest-" + Guid.NewGuid().ToString("N"));
                    var tester = new HealthTester(wireproxy, tempDir);
                    var results = tester.RunAsync(targets, null, CancellationToken.None, concurrency: 2).GetAwaiter().GetResult();
                    var after = NetworkOps.CaptureState();
                    var latencies = results.Where(r => r.Healthy).Select(r => r.LatencyMs).ToList();
                    output["completed"] = results.Count;
                    output["healthy"] = latencies.Count;
                    output["failed"] = results.Count - latencies.Count;
                    output["latenciesMs"] = latencies;
                    foreach (var failed in results.Where(r => !r.Healthy)) errors.Add(failed.Target.Key + ": " + failed.Error);
                    Check(results.Count == targets.Count, "health integration: all targets tested");
                    Check(latencies.Count >= 1, "health integration: at least one healthy server");
                    Check(results.Where(r => r.Healthy).All(r => r.LatencyMs > 0), "health integration: healthy latency measured");
                    bool routesOk = NetworkOps.SnapshotsEqual(before.Routes, after.Routes);
                    bool dnsOk = NetworkOps.SnapshotsEqual(before.Dns, after.Dns);
                    output["routesUnchanged"] = routesOk;
                    output["dnsUnchanged"] = dnsOk;
                    Check(routesOk, "health integration: system routes unchanged");
                    Check(dnsOk, "health integration: system DNS unchanged");
                    bool tempClean = !Directory.Exists(tempDir) || Directory.GetFiles(tempDir, "*.conf").Length == 0;
                    output["tempClean"] = tempClean;
                    Check(tempClean, "health integration: no temporary conf left");
                    System.Threading.Thread.Sleep(300);
                    bool processesClean = System.Diagnostics.Process.GetProcessesByName("wireproxy-awg").Length == 0;
                    output["processesClean"] = processesClean;
                    Check(processesClean, "health integration: no wireproxy process left");
                    try { Directory.Delete(tempDir, true); } catch { }
                    ok = results.Count == targets.Count && latencies.Count >= 1 &&
                         results.Where(r => r.Healthy).All(r => r.LatencyMs > 0) &&
                         routesOk && dnsOk && tempClean && processesClean;
                }
            }
        }
        catch (Exception ex)
        {
            errors.Add(ex.GetType().Name + ": " + ex.Message);
            Check(false, "health integration exception: " + ex.GetType().Name);
            ok = false;
        }
        output["status"] = ok ? "passed" : "failed";
        if (!string.IsNullOrEmpty(resultPath))
        {
            try
            {
                var dir = Path.GetDirectoryName(resultPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(resultPath, System.Text.Json.JsonSerializer.Serialize(output, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }

    private static void TestSpeedLogic()
    {
        Check(Math.Abs(SpeedTester.ComputeMbps(1_000_000, 1000) - 8.0) < 0.001, "SpeedTester 1 MB in 1s = 8 Mbps");
        Check(Math.Abs(SpeedTester.ComputeMbps(10_000_000, 5000) - 16.0) < 0.001, "SpeedTester 10 MB in 5s = 16 Mbps");
        Check(SpeedTester.ComputeMbps(0, 100) == 0, "SpeedTester zero bytes -> 0 Mbps");
        Check(SpeedTester.ComputeMbps(1000, 0) == 0, "SpeedTester zero elapsed -> 0 Mbps");
        var urls = SpeedTester.BuildDownloadUrls(2_000_000);
        Check(urls.Count >= 3 && urls[0].Contains("speed.cloudflare.com") && urls[0].Contains("2000000"), "SpeedTester primary URL has requested size");
        Check(urls.Any(u => u.Contains("ash-speed.hetzner.com") && u.EndsWith("/100MB.bin")), "SpeedTester has Hetzner 100MB fallback");
        Check(urls.Any(u => u.Contains("speedtest.network.ovh.net") && u.EndsWith("/100Mb.dat")), "SpeedTester has OVH 100MB fallback");
        var largeUrls = SpeedTester.BuildDownloadUrls(200_000_000);
        Check(largeUrls.Any(u => u.EndsWith("/1GB.bin")) && largeUrls.Any(u => u.EndsWith("/1Gb.dat")),
            "SpeedTester offers large-file fallbacks for larger downloads");
        Check(SpeedTester.TryParseSizeMb("20", out var parsedMb) && parsedMb == 20_000_000, "SpeedTester parses MB size");
        Check(SpeedTester.TryParseSizeMb("5.5", out var parsedFractionalMb) && parsedFractionalMb == 5_500_000, "SpeedTester parses fractional MB size");
        Check(SpeedTester.TryParseSizeMb("۱۲", out var parsedPersianMb) && parsedPersianMb == 12_000_000, "SpeedTester parses Persian digits size");
        Check(!SpeedTester.TryParseSizeMb("0", out _) && !SpeedTester.TryParseSizeMb("501", out _) && !SpeedTester.TryParseSizeMb("abc", out _),
            "SpeedTester rejects size outside 1..500 MB and non-numeric values");
        Check(SpeedTester.ClampBytes(0) == SpeedTester.MinDownloadBytes && SpeedTester.ClampBytes(999_000_000_000) == SpeedTester.MaxDownloadBytes,
            "SpeedTester clamps download size to supported bounds");
        Check(SpeedTester.PresetDownloadBytes.SequenceEqual(new[] { 5_000_000L, 10_000_000L, 15_000_000L, 25_000_000L }) &&
              SpeedTester.DefaultDownloadBytes == 15_000_000 &&
              SpeedTester.NormalizePresetBytes(20_000_000) == 15_000_000 &&
              SpeedTester.NormalizePresetBytes(50_000_000) == 25_000_000 &&
              SpeedTester.NormalizePresetBytes(100_000_000) == 25_000_000 &&
              SpeedTester.NormalizePresetBytes(10_000_000) == 10_000_000 &&
              SpeedTester.NormalizePresetBytes(0) == SpeedTester.DefaultDownloadBytes,
            "SpeedTester speed presets are 5/10/15/25 MB and legacy sizes map to nearest");
        Check(SpeedTester.TimeoutForBytes(1_000_000).TotalSeconds >= 30 &&
              SpeedTester.TimeoutForBytes(100_000_000) > SpeedTester.TimeoutForBytes(20_000_000) &&
              SpeedTester.TimeoutForBytes(500_000_000).TotalSeconds <= 300,
            "SpeedTester per-source timeout scales with download size and is bounded");
        var status403 = SpeedTester.DescribeHttpStatus(403, "example.com");
        Check(status403.Contains("HTTP 403") && status403.Contains("example.com") && status403.Contains("محدود"),
            "SpeedTester HTTP errors include status, host and blocked hint");
        var missingWireproxy = new WireproxySpeedTester(5_000_000, Path.Combine(Path.GetTempPath(), "no-such-wireproxy-" + Guid.NewGuid().ToString("N") + ".exe"));
        var missingResult = missingWireproxy.RunAsync(new ServerTarget(), null, CancellationToken.None).GetAwaiter().GetResult();
        Check(!missingResult.Ok && missingResult.Error.Contains("PC-6001"), "WireproxySpeedTester reports missing wireproxy");

        var target = new ServerTarget
        {
            Region = new RegionInfo { Id = "us_california", Name = "US California", Country = "US" },
            Server = new ServerEntry("1.2.3.4", "cn", 1338),
        };
        var connected = new QuickStatus { Connected = true, Region = "us_california", ServerIp = "1.2.3.4" };
        Check(MainLogic.MatchesConnectedServer(target, connected), "SpeedTest selected matches connected server");
        Check(!MainLogic.MatchesConnectedServer(target, new QuickStatus { Connected = false, Region = "us_california", ServerIp = "1.2.3.4" }), "SpeedTest requires connected state");
        Check(!MainLogic.MatchesConnectedServer(target, new QuickStatus { Connected = true, Region = "greenland", ServerIp = "1.2.3.4" }), "SpeedTest region mismatch");
        Check(!MainLogic.MatchesConnectedServer(target, new QuickStatus { Connected = true, Region = "us_california", ServerIp = "9.9.9.9" }), "SpeedTest server IP mismatch");
    }

    private static void RunSpeedIntegration()
    {
        var resultPath = Environment.GetEnvironmentVariable("PIACONFIG_SPEED_RESULT_PATH");
        var output = new Dictionary<string, object?>
        {
            ["ran"] = true,
            ["status"] = "failed",
            ["connected"] = false,
            ["downloadMbps"] = 0.0,
            ["latencyMs"] = 0,
            ["bytesTransferred"] = 0,
            ["elapsedMs"] = 0,
            ["error"] = "",
        };
        bool ok = false;
        try
        {
            var status = new ConnectionManager().GetQuickStatus();
            output["connected"] = status.Connected;
            Check(status.Connected, "speed integration: tunnel is connected");
            long bytes = SpeedTester.DefaultDownloadBytes;
            var bytesEnv = Environment.GetEnvironmentVariable("PIACONFIG_TEST_SPEED_BYTES");
            if (long.TryParse(bytesEnv, out var parsed) && parsed > 0) bytes = parsed;
            var result = new SpeedTester(bytes).RunAsync(null, CancellationToken.None).GetAwaiter().GetResult();
            output["downloadMbps"] = result.DownloadMbps;
            output["latencyMs"] = result.LatencyMs;
            output["bytesTransferred"] = result.BytesTransferred;
            output["elapsedMs"] = result.ElapsedMs;
            output["error"] = result.Error;
            Check(result.Ok, "speed integration: speed test succeeded" + (result.Ok ? "" : " (" + result.Error + ")"));
            Check(result.DownloadMbps > 0 && result.BytesTransferred > 0, "speed integration: positive download speed and bytes");
            Check(result.LatencyMs >= 0 && result.ElapsedMs > 0, "speed integration: latency and elapsed measured");
            ok = status.Connected && result.Ok && result.DownloadMbps > 0 && result.BytesTransferred > 0 && result.ElapsedMs > 0;
        }
        catch (Exception ex)
        {
            output["error"] = ex.GetType().Name + ": " + ex.Message;
            Check(false, "speed integration exception: " + ex.GetType().Name);
            ok = false;
        }
        output["status"] = ok ? "passed" : "failed";
        if (!string.IsNullOrEmpty(resultPath))
        {
            try
            {
                var dir = Path.GetDirectoryName(resultPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(resultPath, System.Text.Json.JsonSerializer.Serialize(output, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }

    private static void TestServerListRefreshLogic()
    {
        Check(MainLogic.FormatLastUpdated(null) == "نامشخص", "ServerList last-updated unknown text");
        var fixedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero);
        var formatted = MainLogic.FormatLastUpdated(fixedTime);
        Check(formatted.Length == 16 && formatted.Contains("-") && formatted.Contains(":"), "ServerList last-updated formatted");
        Check(ServerListCache.FreshLifetime == TimeSpan.FromHours(1), "ServerListCache fresh lifetime is 1 hour");
        Check(ServerListCache.IsFresh(fixedTime, fixedTime.AddMinutes(30)), "ServerListCache fresh cache is used inside lifetime");
        Check(ServerListCache.IsFresh(fixedTime, fixedTime + ServerListCache.FreshLifetime),
            "ServerListCache fresh cache is valid at the lifetime boundary");
        Check(!ServerListCache.IsFresh(fixedTime, fixedTime + ServerListCache.FreshLifetime + TimeSpan.FromSeconds(1)),
            "ServerListCache cache is stale after lifetime");
        Check(!ServerListCache.IsFresh(null, fixedTime), "ServerListCache cache without timestamp is not fresh");
        Check(!ServerListCache.IsFresh(fixedTime, fixedTime.AddMinutes(-10)),
            "ServerListCache far-future timestamp is not treated as fresh");

        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigListCacheTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var cachePath = Path.Combine(dir, "serverlist-v7.json");
        try
        {
            Check(ServerListCache.TryRead(cachePath) == null, "ServerListCache missing file returns null");
            var raw = "{\"regions\":[]}\nSIGNATURE";
            ServerListCache.Write(raw, fixedTime, cachePath);
            var read = ServerListCache.TryRead(cachePath);
            Check(read != null && read.Value.Raw == raw, "ServerListCache round trip raw text");
            var fetched = read.HasValue ? read.Value.FetchedAtUtc : null;
            Check(fetched.HasValue && Math.Abs((fetched.Value - fixedTime).TotalSeconds) < 1, "ServerListCache round trip timestamp");
            Check(File.Exists(ServerListCache.MetaPathFor(cachePath)), "ServerListCache writes meta file");
            File.Delete(ServerListCache.MetaPathFor(cachePath));
            var readNoMeta = ServerListCache.TryRead(cachePath);
            Check(readNoMeta != null && readNoMeta.Value.Raw == raw && readNoMeta.Value.FetchedAtUtc.HasValue, "ServerListCache falls back to file time when meta missing");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
