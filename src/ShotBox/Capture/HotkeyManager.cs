using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;
using static ShotBox.Native.NativeMethods;

namespace ShotBox.Capture;

/// <summary>전역 단축키. 메시지 전용 창 하나에 RegisterHotKey로 건다.</summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId = 1;

    public HotkeyManager()
    {
        var p = new HwndSourceParameters("shotbox-hotkeys")
        {
            WindowStyle = 0,
            ParentWindow = HWND_MESSAGE,
            Width = 0,
            Height = 0,
        };
        _source = new HwndSource(p);
        _source.AddHook(Hook);
    }

    public bool Register(string gesture, Action action, out string? error)
    {
        if (!TryParse(gesture, out var mods, out var vk, out error)) return false;
        int id = _nextId++;
        if (!RegisterHotKey(_source.Handle, id, mods | MOD_NOREPEAT, vk))
        {
            error = $"'{gesture}' 등록 실패. 다른 프로그램이 이미 쓰고 있을 수 있습니다.";
            return false;
        }
        _actions[id] = action;
        Services.ErrorLog.Trace($"registered id={id} {gesture}");
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var id in _actions.Keys) UnregisterHotKey(_source.Handle, id);
        _actions.Clear();
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            Services.ErrorLog.Trace($"WM_HOTKEY id={(int)wParam}");
            if (_actions.TryGetValue((int)wParam, out var action))
            {
                handled = true;
                action();
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>"Alt+Shift+4", "Ctrl+PrintScreen", "F9" 같은 문자열을 Win32 modifier/vk로 바꾼다.</summary>
    public static bool TryParse(string gesture, out uint mods, out uint vk, out string? error)
    {
        mods = 0; vk = 0; error = null;
        if (string.IsNullOrWhiteSpace(gesture)) { error = "단축키가 비어 있습니다."; return false; }

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) { error = "단축키가 비어 있습니다."; return false; }

        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= MOD_CONTROL; break;
                case "alt": mods |= MOD_ALT; break;
                case "shift": mods |= MOD_SHIFT; break;
                case "win": case "windows": mods |= MOD_WIN; break;
                default: error = $"알 수 없는 보조키 '{parts[i]}'"; return false;
            }
        }

        var key = parts[^1];
        if (key.ToLowerInvariant() is "ctrl" or "control" or "alt" or "shift" or "win" or "windows")
        {
            error = $"'{gesture}': 보조키 뒤에 실제 키가 있어야 합니다(예: Alt+Shift+4).";
            return false;
        }
        if (key.Length == 1 && char.IsDigit(key[0])) vk = (uint)(0x30 + (key[0] - '0'));
        else if (key.Length == 1 && char.IsAsciiLetter(key[0])) vk = (uint)char.ToUpperInvariant(key[0]);
        else if (key.Equals("PrintScreen", StringComparison.OrdinalIgnoreCase) || key.Equals("PrtSc", StringComparison.OrdinalIgnoreCase)) vk = 0x2C;
        else if (key.Length >= 2 && (key[0] == 'F' || key[0] == 'f') && int.TryParse(key[1..], out var fn) && fn is >= 1 and <= 24) vk = (uint)(0x70 + fn - 1);
        else
        {
            try
            {
                var k = (Key?)new KeyConverter().ConvertFromInvariantString(key);
                if (k is null || k == Key.None) { error = $"알 수 없는 키 '{key}'"; return false; }
                vk = (uint)KeyInterop.VirtualKeyFromKey(k.Value);
            }
            catch
            {
                error = $"알 수 없는 키 '{key}'";
                return false;
            }
        }

        bool fKeyOrPrint = vk == 0x2C || (vk >= 0x70 && vk <= 0x87);
        if (mods == 0 && !fKeyOrPrint)
        {
            error = $"'{gesture}': 보조키(Ctrl/Alt/Shift/Win) 없이 일반 키만 쓰면 다른 프로그램 입력을 막습니다.";
            return false;
        }
        return true;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(Hook);
        _source.Dispose();
    }
}
