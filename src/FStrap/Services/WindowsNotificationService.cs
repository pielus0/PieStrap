using System.Drawing;
using System.Windows.Forms;

namespace FStrap.Services;

/// <summary>Shows short Windows notification-area balloons for important launcher events.</summary>
public sealed class WindowsNotificationService : IDisposable
{
    private NotifyIcon? _icon;

    public void Show(string title, string message)
    {
        _icon ??= new NotifyIcon { Icon = SystemIcons.Application, Text = "PieStrap", Visible = true };
        _icon.ShowBalloonTip(6000, title, message, ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.Dispose();
        _icon = null;
    }
}
