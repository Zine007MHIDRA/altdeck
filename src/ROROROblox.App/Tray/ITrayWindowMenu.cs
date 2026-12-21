namespace ROROROblox.App.Tray;

/// <summary>The tray's two window-grid items. Apart from <c>ITrayService</c>, whose many fakes have no use for them.</summary>
internal interface ITrayWindowMenu
{
    /// <summary>Arrange with the layout used last.</summary>
    event EventHandler? RequestArrangeWindows;
    event EventHandler? RequestPutWindowsBack;
}
