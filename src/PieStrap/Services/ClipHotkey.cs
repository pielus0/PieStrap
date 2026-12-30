using System.Runtime.InteropServices;
using System.Windows.Input;

namespace PieStrap.Services;

/// <summary>Klip kısayolu; ayarlarda "Ctrl+F8" biçiminde durur.</summary>
internal sealed record ClipHotkey(ModifierKeys Modifiers, Key Key)
{
    public const int Message = 0x0312;
    public static readonly ClipHotkey Default = new(ModifierKeys.Control, Key.F8);

    /// <summary>Kullanıcı istediği tuşu seçebilir. Dışarıda kalanlar: Esc (seçimden vazgeçer), Windows'a ayrılmış F12 ve Alt+F4, tek başına Ctrl/Alt/Shift/Win.</summary>
    public bool IsValid => (Modifiers, Key) != (ModifierKeys.Alt, Key.F4) && !IsModifier(Key) && Enum.IsDefined(Key) &&
        Key is not (Key.Escape or Key.F12) && KeyInterop.VirtualKeyFromKey(Key) != 0;

    /// <summary>Yazı yazarken de basılan bir tuş: yalnızca Roblox öndeyken kısayol sayılır, yoksa başka uygulamalarda yazılamazdı.</summary>
    public bool OnlyInGame => (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 &&
        Key is not (>= Key.F1 and <= Key.F24 or Key.Insert or Key.Pause or Key.Scroll);

    public static bool IsModifier(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    /// <summary>Ekranda gösterilen hâli; noktalama tuşları klavye düzenindeki karakterle yazılır.</summary>
    public string Display
    {
        get
        {
            var text = ToString();
            var name = text[(text.LastIndexOf('+') + 1)..];
            var shown = Key switch
            {
                Key.PageUp => "Page Up", Key.PageDown => "Page Down", Key.Return => "Enter", Key.Back => "Backspace", Key.Capital => "Caps Lock",
                _ => name,
            };
            if (name.StartsWith("Oem", StringComparison.Ordinal) &&
                (char)(MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(Key), 2) & 0xFFFF) is var character && character > ' ')
                shown = char.ToUpper(character).ToString();
            return text[..^name.Length].Replace("+", " + ") + shown;
        }
    }

    public static ClipHotkey Parse(string? text)
    {
        var modifiers = ModifierKeys.None;
        var key = Key.None;
        foreach (var part in (text ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "Ctrl") modifiers |= ModifierKeys.Control;
            else if (part == "Alt") modifiers |= ModifierKeys.Alt;
            else if (part == "Shift") modifiers |= ModifierKeys.Shift;
            else if (!Enum.TryParse(part.Length == 1 && char.IsDigit(part[0]) ? "D" + part : part, out key)) return Default;
        }
        var hotkey = new ClipHotkey(modifiers, key);
        return hotkey.IsValid ? hotkey : Default;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        parts.Add(Key is >= Key.D0 and <= Key.D9 ? ((int)(Key - Key.D0)).ToString() : Key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>Başka bir uygulama aynı kısayolu kullanıyorsa false döner.</summary>
    public bool Register(IntPtr window, int id) =>
        RegisterHotKey(window, id, (uint)Modifiers | 0x4000 /* basılı tutunca tekrarlama */, (uint)KeyInterop.VirtualKeyFromKey(Key));

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
}
