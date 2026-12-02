namespace AIDispatchLoadPlanner.Services;

/// <summary>
/// Decides between the desktop and mobile layouts from the window width. ViewModels and state are
/// shared, so a resize swaps presentation without losing anything.
/// </summary>
public sealed class LayoutService
{
    /// <summary>Widths at or above this are the desktop layout (dp).</summary>
    public const double DesktopBreakpoint = 900;

    public double Width { get; private set; }
    public bool IsDesktopLayout { get; private set; }

    /// <summary>Raised only when the layout flips, not on every resize.</summary>
    public event EventHandler? LayoutChanged;

    public void UpdateWidth(double width)
    {
        if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0) return;
        Width = width;
        var desktop = width >= DesktopBreakpoint;
        if (desktop == IsDesktopLayout) return;
        IsDesktopLayout = desktop;
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }
}
