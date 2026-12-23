using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

internal static class Observing
{
    /// <summary>Keeps a view up to date with a model while it is shown. The view doesn't stay in memory because of it.</summary>
    /// <param name="update">Called with the name of the property that changed, and with null when the view appears.</param>
    public static void Follow(this FrameworkElement view, INotifyPropertyChanged model, Action<string?> update)
    {
        void Changed(object? sender, PropertyChangedEventArgs args) => update(args.PropertyName);
        var isFollowing = false;
        view.Loaded += (_, _) =>
        {
            if (isFollowing) return;
            isFollowing = true;
            model.PropertyChanged += Changed;
            update(null);
        };
        view.Unloaded += (_, _) =>
        {
            // Moving a view reports this after it is loaded again.
            if (view.IsLoaded) return;
            isFollowing = false;
            model.PropertyChanged -= Changed;
        };
    }

    /// <summary>Gives a new control the keyboard. WinUI looks for another control by itself when the last one disappears, so this waits until the change is complete.</summary>
    public static void FocusWhenLoaded(this Control control) => control.Loaded += (_, _) => control.DispatcherQueue.TryEnqueue(() => control.Focus(FocusState.Programmatic));

    /// <summary>Does something with a view as soon as it is on the screen and has its size.</summary>
    public static void WhenReady(this FrameworkElement view, Action perform)
    {
        if (view.IsLoaded && view.ActualHeight > 0)
        {
            perform();
            return;
        }
        void OnSizeChanged(object sender, SizeChangedEventArgs args)
        {
            if (args.NewSize.Height == 0) return;
            view.SizeChanged -= OnSizeChanged;
            // The parents around it are not finished yet.
            view.DispatcherQueue.TryEnqueue(() => perform());
        }
        view.SizeChanged += OnSizeChanged;
    }
}
