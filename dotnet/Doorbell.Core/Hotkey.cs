using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Doorbell.Core
{
    /// <summary>A global hotkey parsed from an Electron accelerator string ("Shift+T", "Alt+PrintScreen").</summary>
    public struct Hotkey
    {
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

        public uint Modifiers;
        public Keys Key;

        static readonly Dictionary<string, uint> Mods = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["Ctrl"] = MOD_CONTROL, ["Control"] = MOD_CONTROL, ["CommandOrControl"] = MOD_CONTROL, ["CmdOrCtrl"] = MOD_CONTROL,
            ["Shift"] = MOD_SHIFT, ["Alt"] = MOD_ALT, ["Option"] = MOD_ALT,
            ["Super"] = MOD_WIN, ["Win"] = MOD_WIN, ["Meta"] = MOD_WIN,
        };

        static readonly Dictionary<string, Keys> Named = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase)
        {
            ["PrintScreen"] = Keys.PrintScreen, ["PrtSc"] = Keys.PrintScreen, ["Space"] = Keys.Space,
            ["Tab"] = Keys.Tab, ["Enter"] = Keys.Enter, ["Return"] = Keys.Enter, ["Esc"] = Keys.Escape, ["Escape"] = Keys.Escape,
            ["Insert"] = Keys.Insert, ["Delete"] = Keys.Delete, ["Home"] = Keys.Home, ["End"] = Keys.End,
            ["PageUp"] = Keys.PageUp, ["PageDown"] = Keys.PageDown,
            ["Up"] = Keys.Up, ["Down"] = Keys.Down, ["Left"] = Keys.Left, ["Right"] = Keys.Right,
        };

        public static bool TryParse(string accel, out Hotkey hk)
        {
            hk = default(Hotkey);
            if (string.IsNullOrWhiteSpace(accel)) return false;
            var parts = accel.Split('+');
            uint mods = 0;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                uint m;
                if (!Mods.TryGetValue(parts[i].Trim(), out m)) return false;
                mods |= m;
            }
            Keys key;
            if (!TryKey(parts[parts.Length - 1].Trim(), out key)) return false;
            hk = new Hotkey { Modifiers = mods, Key = key };
            return true;
        }

        static bool TryKey(string s, out Keys key)
        {
            key = Keys.None;
            if (s.Length == 0) return false;
            if (Named.TryGetValue(s, out key)) return true;
            if (s.Length == 1 && char.IsLetter(s[0])) { key = (Keys)char.ToUpperInvariant(s[0]); return true; }
            if (s.Length == 1 && char.IsDigit(s[0])) { key = Keys.D0 + (s[0] - '0'); return true; }
            int n;
            if ((s[0] == 'F' || s[0] == 'f') && int.TryParse(s.Substring(1), out n) && n >= 1 && n <= 24)
            {
                key = Keys.F1 + (n - 1);
                return true;
            }
            return false;
        }

        public override string ToString() => $"{Modifiers:X}+{Key}";
    }
}
