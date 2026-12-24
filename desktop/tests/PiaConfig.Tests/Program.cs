using System.IO;

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PiaConfig.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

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
            Console.WriteLine("FAIL " + name);
        }
    }

    [STAThread]
    private static int Main()
    {
        TestX25519();
        TestConfigBuilder();
        TestServerListParsing();
        TestDpapi();
        TestPsQuote();
        TestCertHostMatch();
        TestNativeServiceQuery();
        TestSettingsStore();
        TestTrayLogic();
        TestTrayIconFactory();
        TestMainLogic();
        TestMainWindowConstruction();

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

    private static void TestSettingsStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PiaConfigTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var defaults = SettingsStore.Load(path);
            Check(defaults.LastRegion == "" && defaults.Favorites.Count == 0, "SettingsStore defaults for missing file");
            var saved = new UiSettings { LastRegion = "us_california", Favorites = new List<string> { "us_california", "greenland" } };
            SettingsStore.Save(saved, path);
            var loaded = SettingsStore.Load(path);
            Check(loaded.LastRegion == "us_california", "SettingsStore saves LastRegion");
            Check(loaded.Favorites.Count == 2 && loaded.Favorites[1] == "greenland", "SettingsStore saves Favorites");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestTrayLogic()
    {
        var disconnected = new QuickStatus();
        var connected = new QuickStatus { Connected = true, Region = "us_california", ExitIp = "147.90.21.111", ServiceExists = true, ServiceRunning = true, StateExists = true };
        var leftover = new QuickStatus { StateExists = true, ServiceRunning = true, Connected = false };

        Check(TrayLogic.StatusText(disconnected, false) == "قطع", "TrayLogic disconnected text");
        Check(TrayLogic.StatusText(connected, false).Contains("us_california") && TrayLogic.StatusText(connected, false).Contains("147.90.21.111"), "TrayLogic connected text");
        Check(TrayLogic.StatusText(disconnected, true).Contains("در حال"), "TrayLogic busy text");
        Check(!TrayLogic.NeedsDisconnectPrompt(disconnected), "TrayLogic no exit prompt when clean");
        Check(TrayLogic.NeedsDisconnectPrompt(connected), "TrayLogic exit prompt when connected");
        Check(TrayLogic.NeedsDisconnectPrompt(leftover), "TrayLogic exit prompt on leftovers");
        Check(TrayLogic.VisualState(connected, false) == TrayVisualState.Connected, "TrayLogic connected visual");
        Check(TrayLogic.VisualState(disconnected, true) == TrayVisualState.Busy, "TrayLogic busy visual");
        Check(TrayLogic.ConnectMenuLabel(new UiSettings()) == "اتصال", "TrayLogic connect label without last region");
        Check(TrayLogic.ConnectMenuLabel(new UiSettings { LastRegion = "greenland" }).Contains("greenland"), "TrayLogic connect label with last region");
        Check(TrayLogic.LastErrorOrDefault(new[] { "first", "last error" }, "fallback") == "last error", "TrayLogic last error picks last line");
        Check(TrayLogic.LastErrorOrDefault(Array.Empty<string>(), "fallback") == "fallback", "TrayLogic last error fallback");
    }

    private static void TestTrayIconFactory()
    {
        foreach (var state in new[] { TrayVisualState.Disconnected, TrayVisualState.Connected, TrayVisualState.Busy })
        {
            try
            {
                using var icon = TrayIconFactory.Create(state);
                Check(icon.Width > 0 && icon.Height > 0, "TrayIconFactory creates icon for " + state);
            }
            catch (Exception ex)
            {
                Check(false, "TrayIconFactory threw " + ex.GetType().Name + " for " + state);
            }
        }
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
    }

    private static void TestMainWindowConstruction()
    {
        try
        {
            var window = new MainWindow();
            Check(window.Title == "PIA Config", "MainWindow constructs with title");
            Check(window.FlowDirection == System.Windows.FlowDirection.RightToLeft, "MainWindow is right-to-left");
        }
        catch (Exception ex)
        {
            Check(false, "MainWindow construction threw " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
