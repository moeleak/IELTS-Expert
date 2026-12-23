using Microsoft.UI.Xaml;

namespace IELTSExpert.Text;

/// <summary>
/// Keeps the height of a control between the words up to date. A control in a line has a fixed height, but its text needs more lines when the pane or table cell becomes narrow.
/// </summary>
/// <param name="control">The control in the line.</param>
/// <param name="look">The text around it.</param>
/// <param name="minimum">The height with a single line.</param>
/// <param name="changed">Called after the height has changed.</param>
internal sealed class InlineFit(FrameworkElement control, TextLook look, double minimum, Action changed)
{
    private double needed;
    private bool isWaiting;

    /// <summary>Call this for a new content, and while the control is measured.</summary>
    /// <param name="height">What the content needs with the present width.</param>
    /// <param name="isMeasuring">The height can't change in the middle of a layout, so this waits until it has ended. A table measures its cells several times, and only the last width counts.</param>
    public void Update(double height, bool isMeasuring)
    {
        needed = Math.Max(minimum, Math.Ceiling(height));
        if (needed == control.Height) return;
        if (!isMeasuring) Apply();
        else if (!isWaiting) isWaiting = control.DispatcherQueue.TryEnqueue(Apply);
    }

    private void Apply()
    {
        isWaiting = false;
        if (needed == control.Height) return;
        look.PutInLine(control, needed);
        changed();
    }
}
