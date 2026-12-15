using System.Text;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Stateless Win32 virtual key normalization and friendly shortcut formatting.
/// Strictly distinguishes numpad keys (with NumLock ON or OFF) from number-row keys and extended navigation keys.
/// </summary>
public static class KeyNormalization
{
    public const int VkBackspace = 0x08;
    public const int VkTab = 0x09;
    public const int VkClear = 0x0C;
    public const int VkReturn = 0x0D;
    public const int VkShift = 0x10;
    public const int VkControl = 0x11;
    public const int VkMenu = 0x12; // Alt
    public const int VkPause = 0x13;
    public const int VkEscape = 0x1B;
    public const int VkSpace = 0x20;
    public const int VkPrior = 0x21; // PageUp
    public const int VkNext = 0x22;  // PageDown
    public const int VkEnd = 0x23;
    public const int VkHome = 0x24;
    public const int VkLeft = 0x25;
    public const int VkUp = 0x26;
    public const int VkRight = 0x27;
    public const int VkDown = 0x28;
    public const int VkInsert = 0x2D;
    public const int VkDelete = 0x2E;

    public const int VkLWin = 0x5B;
    public const int VkRWin = 0x5C;

    public const int VkNumPad0 = 0x60;
    public const int VkNumPad9 = 0x69;
    public const int VkMultiply = 0x6A;
    public const int VkAdd = 0x6B;
    public const int VkSubtract = 0x6D;
    public const int VkDecimal = 0x6E;
    public const int VkDivide = 0x6F;

    public const int VkF1 = 0x70;
    public const int VkF12 = 0x7B;

    public const int VkLShift = 0xA0;
    public const int VkRShift = 0xA1;
    public const int VkLControl = 0xA2;
    public const int VkRControl = 0xA3;
    public const int VkLMenu = 0xA4;
    public const int VkRMenu = 0xA5;

    public const int VkOem1 = 0xBA;      // ;:
    public const int VkOemPlus = 0xBB;   // =+
    public const int VkOemComma = 0xBC;  // ,<
    public const int VkOemMinus = 0xBD;  // -_
    public const int VkOemPeriod = 0xBE; // .>
    public const int VkOem2 = 0xBF;      // /?
    public const int VkOem3 = 0xC0;      // `~
    public const int VkOem4 = 0xDB;      // [{
    public const int VkOem5 = 0xDC;      // \|
    public const int VkOem6 = 0xDD;      // ]}
    public const int VkOem7 = 0xDE;      // '"

    private static readonly HashSet<string> NumpadKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "NumPad0", "NumPad1", "NumPad2", "NumPad3", "NumPad4",
        "NumPad5", "NumPad6", "NumPad7", "NumPad8", "NumPad9",
        "Decimal", "Add", "Subtract", "Multiply", "Divide", "NumPadEnter"
    };

    private static readonly HashSet<string> TypingOrNavKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9",
        "Space", "Tab", "Enter", "Backspace", "Escape",
        "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
        "Up", "Down", "Left", "Right",
        "OemSemicolon", "OemPlus", "OemComma", "OemMinus", "OemPeriod",
        "OemQuestion", "OemTilde", "OemOpenBrackets", "OemPipe", "OemCloseBrackets", "OemQuotes"
    };

    public static bool IsModifierVirtualKey(int vkCode) => vkCode is
        VkShift or VkLShift or VkRShift or
        VkControl or VkLControl or VkRControl or
        VkMenu or VkLMenu or VkRMenu or
        VkLWin or VkRWin;

    public static string? NormalizeVirtualKey(int vkCode, bool isExtended)
    {
        if (IsModifierVirtualKey(vkCode))
        {
            return null;
        }

        // Number row 0..9 (strictly distinct from NumPad0..9)
        if (vkCode is >= 0x30 and <= 0x39)
        {
            return $"D{vkCode - 0x30}";
        }

        // Letters A..Z
        if (vkCode is >= 0x41 and <= 0x5A)
        {
            return ((char)vkCode).ToString();
        }

        // Numpad 0..9 (NumLock ON)
        if (vkCode is >= VkNumPad0 and <= VkNumPad9)
        {
            return $"NumPad{vkCode - VkNumPad0}";
        }

        // Function keys F1..F12
        if (vkCode is >= VkF1 and <= VkF12)
        {
            return $"F{vkCode - VkF1 + 1}";
        }

        return vkCode switch
        {
            VkMultiply => "Multiply",
            VkAdd => "Add",
            VkSubtract => "Subtract",
            VkDecimal => "Decimal",
            VkDivide => "Divide",

            // Enter: extended flag distinguishes NumPad Enter from main Enter
            VkReturn => isExtended ? "NumPadEnter" : "Enter",

            // Navigation vs NumLock-OFF physical numpad keys:
            // Dedicated navigation cluster sets LLKHF_EXTENDED = true; numpad keys with NumLock OFF do not.
            VkInsert => isExtended ? "Insert" : "NumPad0",
            VkEnd => isExtended ? "End" : "NumPad1",
            VkDown => isExtended ? "Down" : "NumPad2",
            VkNext => isExtended ? "PageDown" : "NumPad3",
            VkLeft => isExtended ? "Left" : "NumPad4",
            VkClear => "NumPad5", // NumPad 5 with NumLock OFF sends VK_CLEAR (non-extended)
            VkRight => isExtended ? "Right" : "NumPad6",
            VkHome => isExtended ? "Home" : "NumPad7",
            VkUp => isExtended ? "Up" : "NumPad8",
            VkPrior => isExtended ? "PageUp" : "NumPad9",
            VkDelete => isExtended ? "Delete" : "Decimal",

            VkSpace => "Space",
            VkTab => "Tab",
            VkEscape => "Escape",
            VkBackspace => "Backspace",
            VkPause => "Pause",

            VkOem1 => "OemSemicolon",
            VkOemPlus => "OemPlus",
            VkOemComma => "OemComma",
            VkOemMinus => "OemMinus",
            VkOemPeriod => "OemPeriod",
            VkOem2 => "OemQuestion",
            VkOem3 => "OemTilde",
            VkOem4 => "OemOpenBrackets",
            VkOem5 => "OemPipe",
            VkOem6 => "OemCloseBrackets",
            VkOem7 => "OemQuotes",

            _ => null
        };
    }

    public static bool IsNumpadKey(string key) =>
        !string.IsNullOrWhiteSpace(key) && NumpadKeys.Contains(key);

    public static bool IsFunctionKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || !key.StartsWith('F'))
        {
            return false;
        }

        return int.TryParse(key[1..], out int num) && num is >= 1 and <= 12;
    }

    public static bool IsTypingOrNavigationKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        if (key.Length == 1 && key[0] is >= 'A' and <= 'Z')
        {
            return true;
        }

        return TypingOrNavKeys.Contains(key);
    }

    public static string BuildChordKey(string key, ShortcutModifiers modifiers) =>
        $"{(int)modifiers}:{key.Trim().ToUpperInvariant()}";

    public static string FormatDisplayText(string key, ShortcutModifiers modifiers)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        if (modifiers.HasFlag(ShortcutModifiers.Ctrl))
        {
            sb.Append("Ctrl+");
        }
        if (modifiers.HasFlag(ShortcutModifiers.Alt))
        {
            sb.Append("Alt+");
        }
        if (modifiers.HasFlag(ShortcutModifiers.Shift))
        {
            sb.Append("Shift+");
        }
        if (modifiers.HasFlag(ShortcutModifiers.Win))
        {
            sb.Append("Win+");
        }

        sb.Append(FormatKeyLabel(key));
        return sb.ToString();
    }

    public static string FormatKeyLabel(string key)
    {
        if (key.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && key.Length == 7 && char.IsDigit(key[6]))
        {
            return $"Num {key[6]}";
        }

        if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]))
        {
            return key[1].ToString();
        }

        return key switch
        {
            "Decimal" => "Num .",
            "Add" => "Num +",
            "Subtract" => "Num -",
            "Multiply" => "Num *",
            "Divide" => "Num /",
            "NumPadEnter" => "Num Enter",
            "OemSemicolon" => ";",
            "OemPlus" => "=",
            "OemComma" => ",",
            "OemMinus" => "-",
            "OemPeriod" => ".",
            "OemQuestion" => "/",
            "OemTilde" => "`",
            "OemOpenBrackets" => "[",
            "OemPipe" => "\\",
            "OemCloseBrackets" => "]",
            "OemQuotes" => "'",
            _ => key
        };
    }
}
