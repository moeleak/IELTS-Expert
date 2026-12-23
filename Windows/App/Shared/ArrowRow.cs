using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace IELTSExpert.Shared;

/// <summary>Makes a row of controls one tab stop, in which the arrow keys go from one to the next. WinUI can't do this for radio buttons that ask before they change.</summary>
internal sealed class ArrowRow
{
    private IReadOnlyList<Control> controls = [];

    public ArrowRow(UIElement row) => row.PreviewKeyDown += (_, args) =>
    {
        var index = controls.Index().FirstOrDefault(item => ReferenceEquals(item.Item, args.OriginalSource), (-1, null!)).Index;
        if (index < 0) return;
        int? target = args.Key switch
        {
            VirtualKey.Left or VirtualKey.Up => index - 1,
            VirtualKey.Right or VirtualKey.Down => index + 1,
            VirtualKey.Home => 0,
            VirtualKey.End => controls.Count - 1,
            _ => null,
        };
        if (target is not { } next) return;
        // At the ends, too, because the button would look for others by itself.
        args.Handled = true;
        if (next < 0 || next >= controls.Count || next == index) return;
        controls[next].IsTabStop = true;
        controls[next].Focus(FocusState.Keyboard);
        controls[index].IsTabStop = false;
    };

    /// <param name="controls">From left to right.</param>
    /// <param name="current">Gets the focus when someone tabs into the row. Null for the first one.</param>
    public void Show(IReadOnlyList<Control> controls, Control? current)
    {
        this.controls = controls;
        var stop = controls.FirstOrDefault(control => control.FocusState != FocusState.Unfocused) ?? current ?? controls.FirstOrDefault();
        foreach (var control in controls) control.IsTabStop = control == stop;
    }
}
