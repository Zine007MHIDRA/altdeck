using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using ROROROblox.App.Localization;

namespace ROROROblox.App.KeepActive;

/// <summary>
/// The countdown in the corner of the screen. It never takes the focus. F8 is taken only while the
/// countdown is up.
/// </summary>
internal sealed class KeepActiveNotice(Dispatcher dispatcher) : IKeepActiveNotice
{
    private const int HotkeyId = 0x4144;
    private const int WmHotkey = 0x0312;
    private const uint VkF8 = 0x77;

    public Task<bool> CountDownAsync(string accountName, int seconds) =>
        dispatcher.InvokeAsync(() => ShowAsync(accountName, seconds)).Task.Unwrap();

    private static async Task<bool> ShowAsync(string accountName, int seconds)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "WhiteBrush");
        text.SetResourceReference(TextBlock.FontSizeProperty, "BodyFontSize");
        var card = new Border
        {
            Child = text,
            Padding = new Thickness(16, 12, 16, 12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
        };
        card.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CyanBrush");

        var area = SystemParameters.WorkArea;
        var popup = new Popup
        {
            Child = card,
            AllowsTransparency = true,
            Placement = PlacementMode.AbsolutePoint,
            HorizontalOffset = area.Right - 368,
            VerticalOffset = area.Bottom - 96,
        };

        var skipped = new TaskCompletionSource();
        void OnMessage(ref MSG message, ref bool handled)
        {
            if (message.message == WmHotkey && (int)message.wParam == HotkeyId)
            {
                handled = true;
                skipped.TrySetResult();
            }
        }

        var registered = RegisterHotKey(0, HotkeyId, 0, VkF8);
        ComponentDispatcher.ThreadFilterMessage += OnMessage;
        try
        {
            for (var left = seconds; left > 0; left--)
            {
                text.Text = Loc.Format("KeepActive_Countdown", accountName, left);
                popup.IsOpen = true;
                if (await Task.WhenAny(skipped.Task, Task.Delay(1000)) == skipped.Task)
                {
                    return true;
                }
            }

            return skipped.Task.IsCompleted;
        }
        finally
        {
            popup.IsOpen = false;
            ComponentDispatcher.ThreadFilterMessage -= OnMessage;
            if (registered)
            {
                UnregisterHotKey(0, HotkeyId);
            }
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
