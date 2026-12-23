using System.Collections.ObjectModel;
using IELTSExpert.Core.Library;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace IELTSExpert.Shared;

/// <summary>What the lists of exercises and records have in common.</summary>
internal static class RowList
{
    /// <summary>A row opens with a double-click or Enter, and has a context menu.</summary>
    public static void HandleRows(this ListView list, Action<object> open, Func<object, MenuFlyout> menu)
    {
        list.DoubleTapped += (_, args) => { if (list.RowAt(args.OriginalSource) is { } row) open(row); };
        // The list handles Enter by itself, but does nothing with it. A button in a row keeps it.
        list.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, args) => { if (args.Key == VirtualKey.Enter && args.OriginalSource is ListViewItem item && list.ItemFromContainer(item) is { } row) open(row); }), true);
        list.ContextRequested += (_, args) =>
        {
            if (list.RowAt(args.OriginalSource) is not { } row) return;
            args.Handled = true;
            list.SelectedItem = row;
            if (args.TryGetPosition(list, out var position)) menu(row).ShowAt(list, position);
            else menu(row).ShowAt((FrameworkElement)list.ContainerFromItem(row));
        };
    }

    public static void FocusRows(this ListView list)
    {
        if (list.SelectedItem is { } row && list.ContainerFromItem(row) is Control container) container.Focus(FocusState.Programmatic);
        else list.Focus(FocusState.Programmatic);
    }

    /// <summary>Shows other rows and keeps the selection. The list also keeps its place when little has changed.</summary>
    public static void ShowRows<T, TId>(this ListView list, IReadOnlyList<T> rows, Func<T, TId> id, Func<T, T, bool> areEqual) where T : class where TId : notnull
    {
        var hasSelection = list.SelectedItem is T;
        var selected = list.SelectedItem is T item ? id(item) : default;
        T? Selected(IEnumerable<T> all) => hasSelection ? all.FirstOrDefault(row => EqualityComparer<TId>.Default.Equals(id(row), selected)) : null;
        if (list.ItemsSource is ObservableCollection<T> shown && RowUpdate.TryApply(shown, rows, id, areEqual))
        {
            list.SelectedItem = Selected(shown);
            return;
        }
        list.ItemsSource = new ObservableCollection<T>(rows);
        list.SelectedItem = Selected(rows);
        if (list.SelectedItem is { } visible) list.ScrollIntoView(visible);
    }

    private static object? RowAt(this ListView list, object source)
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is ListViewItem item) return list.ItemFromContainer(item);
        }
        return null;
    }
}
