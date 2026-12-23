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
    /// <summary>
    /// The second click is recognised while the button is still down. A row waits until it is released,
    /// because otherwise that would happen above the new screen, which would lose the focus.
    /// </summary>
    private static void HandleDoubleClicks(this ListView list, Action<object> open)
    {
        var isPressed = false;
        object? clicked = null;
        void OpenIfReleased()
        {
            if (isPressed || clicked is not { } row) return;
            clicked = null;
            // After everything else that belongs to this click.
            list.DispatcherQueue.TryEnqueue(() => open(row));
        }
        void Release(object sender, PointerRoutedEventArgs args)
        {
            isPressed = false;
            OpenIfReleased();
        }
        list.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => (isPressed, clicked) = (true, null)), true);
        list.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Release), true);
        list.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(Release), true);
        list.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(Release), true);
        list.DoubleTapped += (_, args) =>
        {
            clicked = list.RowAt(args.OriginalSource);
            OpenIfReleased();
        };
    }

    /// <summary>A row opens with a double-click or Enter, and has a context menu.</summary>
    public static void HandleRows(this ListView list, Action<object> open, Func<object, MenuFlyout> menu)
    {
        list.HandleDoubleClicks(open);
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
