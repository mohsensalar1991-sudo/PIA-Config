using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PiaConfig;

public readonly record struct HotkeySpec(uint Modifiers, uint VirtualKey, string NormalizedText);

public static class HotkeyLogic
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const string DefaultText = "Ctrl+Alt+Q";

    public static bool TryParse(string? text, out HotkeySpec spec)
    {
        spec = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return false;
        uint modifiers = 0;
        string? keyToken = null;
        foreach (var part in parts)
        {
            string lower = part.ToLowerInvariant();
            switch (lower)
            {
                case "ctrl":
                case "control":
                    modifiers |= ModControl;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "win":
                case "windows":
                    modifiers |= ModWin;
                    break;
                default:
                    if (keyToken is not null) return false;
                    keyToken = part;
                    break;
            }
        }
        if (modifiers == 0 || string.IsNullOrWhiteSpace(keyToken)) return false;
        if (!TryParseKey(keyToken!, out uint virtualKey, out string keyName)) return false;
        string normalized = BuildText(modifiers, keyName);
        spec = new HotkeySpec(modifiers, virtualKey, normalized);
        return true;
    }

    public static string Normalize(string? text)
    {
        return TryParse(text, out var spec) ? spec.NormalizedText : "";
    }

    private static bool TryParseKey(string token, out uint virtualKey, out string keyName)
    {
        virtualKey = 0;
        keyName = "";
        string upper = token.Trim().ToUpperInvariant();
        if (upper.Length == 1)
        {
            char c = upper[0];
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                virtualKey = c;
                keyName = upper;
                return true;
            }
            return false;
        }
        if (upper.Length >= 2 && upper[0] == 'F' &&
            int.TryParse(upper.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int fn) &&
            fn >= 1 && fn <= 24)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            keyName = "F" + fn.ToString(CultureInfo.InvariantCulture);
            return true;
        }
        return false;
    }

    private static string BuildText(uint modifiers, string keyName)
    {
        var parts = new List<string>(5);
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(keyName);
        return string.Join("+", parts);
    }
}

/// <summary>Registers one global hotkey on a window handle and raises Pressed on WM_HOTKEY.</summary>
public sealed class GlobalHotkey : IDisposable
{
    public const int WmHotkey = 0x0312;
    public const uint ModNoRepeat = 0x4000;
    private const int DefaultId = 0x5043;

    public static uint EffectiveModifiers(HotkeySpec spec) => spec.Modifiers | ModNoRepeat;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private IntPtr _handle;
    private int _id;
    private bool _registered;

    public event Action? Pressed;
    public bool IsRegistered => _registered;
    public string LastError { get; private set; } = "";

    public bool TryRegister(IntPtr handle, HotkeySpec spec, int id = DefaultId)
    {
        Unregister();
        LastError = "";
        if (handle == IntPtr.Zero)
        {
            LastError = "window handle is not ready";
            return false;
        }
        _handle = handle;
        _id = id;
        _registered = RegisterHotKey(handle, id, EffectiveModifiers(spec), spec.VirtualKey);
        if (!_registered)
        {
            int code = Marshal.GetLastWin32Error();
            LastError = "RegisterHotKey failed (" + code.ToString(CultureInfo.InvariantCulture) + ": " +
                        new Win32Exception(code).Message + ")";
        }
        return _registered;
    }

    public void Unregister()
    {
        if (_registered && _handle != IntPtr.Zero)
        {
            try { UnregisterHotKey(_handle, _id); } catch { }
        }
        _registered = false;
        _handle = IntPtr.Zero;
        _id = 0;
    }

    public bool HandleMessage(int msg, IntPtr wParam)
    {
        if (msg != WmHotkey || !_registered || wParam.ToInt32() != _id) return false;
        Pressed?.Invoke();
        return true;
    }

    public void Dispose()
    {
        Unregister();
    }
}

public readonly record struct TaskbarProgressInfo(bool Visible, double Value);

public static class TaskbarProgressLogic
{
    public static TaskbarProgressInfo Compute(
        bool enabled,
        bool healthTesting,
        double healthPercent,
        bool speedTesting,
        double speedPercent)
    {
        if (!enabled) return new TaskbarProgressInfo(false, 0);
        if (healthTesting)
        {
            return new TaskbarProgressInfo(true, Math.Clamp(double.IsFinite(healthPercent) ? healthPercent / 100.0 : 0, 0, 1));
        }
        if (speedTesting)
        {
            return new TaskbarProgressInfo(true, Math.Clamp(double.IsFinite(speedPercent) ? speedPercent / 100.0 : 0, 0, 1));
        }
        return new TaskbarProgressInfo(false, 0);
    }
}
