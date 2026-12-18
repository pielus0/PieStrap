using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PieStrap.Services;
using Forms = System.Windows.Forms;
using System.Runtime.InteropServices;

namespace PieStrap;

public partial class TrayMenuWindow : Window
{
    private readonly Action _openApp;
    private readonly Action _closeRoblox;
    private readonly DispatcherTimer _outsideClickTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool _leftButtonWasDown;
    private bool _rightButtonWasDown;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    public TrayMenuWindow(bool isRobloxRunning, string status, string? gameTitle, string? serverCountry,
        string playTime, string flags, string memory, string openLabel, string closeLabel,
        Action openApp, Action closeRoblox)
    {
        InitializeComponent();
        _openApp = openApp;
        _closeRoblox = closeRoblox;
        UpdateState(isRobloxRunning, status, gameTitle, serverCountry, playTime, flags, memory, openLabel, closeLabel);

        Deactivated += (_, _) => Close();
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) Close();
        };
        _outsideClickTimer.Tick += (_, _) => CheckForOutsideClick();
        Closed += (_, _) => _outsideClickTimer.Stop();
        Loaded += (_, _) =>
        {
            PlaceNearPointer();
            _outsideClickTimer.Start();
            var entrance = new Storyboard();
            var opacity = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
            Storyboard.SetTarget(opacity, RootCard);
            Storyboard.SetTargetProperty(opacity, new PropertyPath(UIElement.OpacityProperty));
            entrance.Children.Add(opacity);

            var slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(170))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(slide, EntranceOffset);
            Storyboard.SetTargetProperty(slide, new PropertyPath(TranslateTransform.YProperty));
            entrance.Children.Add(slide);
            entrance.Begin();
        };

        PlaceNearPointer();
    }

    public void UpdateState(bool isRobloxRunning, string status, string? gameTitle, string? serverCountry,
        string playTime, string flags, string memory, string openLabel, string closeLabel)
    {
        StatusText.Text = status;
        StatusDot.Fill = new SolidColorBrush(isRobloxRunning
            ? Color.FromRgb(0x58, 0xD6, 0x92)
            : Color.FromRgb(0x7B, 0x82, 0x91));
        GameCard.Visibility = isRobloxRunning && !string.IsNullOrWhiteSpace(gameTitle)
            ? Visibility.Visible
            : Visibility.Collapsed;
        GameText.Text = gameTitle;
        ServerCountryText.Text = string.IsNullOrWhiteSpace(serverCountry)
            ? string.Empty
            : UiLocalization.FormatKey("Tray_ServerCountry", serverCountry);
        ServerCountryText.Visibility = isRobloxRunning && !string.IsNullOrWhiteSpace(serverCountry)
            ? Visibility.Visible
            : Visibility.Collapsed;
        PlayTimeText.Text = playTime;
        FlagsText.Text = flags;
        MemoryText.Text = memory;
        OpenButton.Content = openLabel;
        CloseRobloxButton.Content = closeLabel;
        CloseRobloxButton.Visibility = isRobloxRunning ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CheckForOutsideClick()
    {
        var leftDown = (GetAsyncKeyState(0x01) & 0x8000) != 0;
        var rightDown = (GetAsyncKeyState(0x02) & 0x8000) != 0;
        var clicked = (leftDown && !_leftButtonWasDown) || (rightDown && !_rightButtonWasDown);
        _leftButtonWasDown = leftDown;
        _rightButtonWasDown = rightDown;

        if (!clicked || !GetCursorPos(out var cursor)) return;
        try
        {
            var point = PointFromScreen(new System.Windows.Point(cursor.X, cursor.Y));
            if (point.X < 0 || point.Y < 0 || point.X > ActualWidth || point.Y > ActualHeight)
                Close();
        }
        catch (InvalidOperationException)
        {
            Close();
        }
    }

    private void PlaceNearPointer()
    {
        var pointer = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(pointer);
        var dpi = VisualTreeHelper.GetDpi(Application.Current.MainWindow ?? this);
        var scaleX = dpi.DpiScaleX <= 0 ? 1 : dpi.DpiScaleX;
        var scaleY = dpi.DpiScaleY <= 0 ? 1 : dpi.DpiScaleY;
        var area = screen.WorkingArea;
        var menuHeight = ActualHeight > 0 ? ActualHeight : 300;
        var left = pointer.X / scaleX - Width + 12;
        var pointerTop = pointer.Y / scaleY;
        var top = pointerTop - menuHeight - 10;
        if (top < area.Top / scaleY) top = pointerTop + 10;
        var minLeft = area.Left / scaleX;
        var maxLeft = area.Right / scaleX - Width;
        var minTop = area.Top / scaleY;
        var maxTop = area.Bottom / scaleY - menuHeight;

        Left = Math.Clamp(left, minLeft, Math.Max(minLeft, maxLeft));
        Top = Math.Clamp(top, minTop, Math.Max(minTop, maxTop));
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _openApp();
    }

    private void CloseRobloxButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _closeRoblox();
    }
}
