using System.ComponentModel;
using Microsoft.UI.Xaml;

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
}
