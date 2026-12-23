using IELTSExpert.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace IELTSExpert.Text;

/// <summary>The actions for a selection in the native appearance; the exam style uses ExamPopover.</summary>
internal sealed class AnnotationFlyout : IClosable
{
    private readonly Flyout flyout;

    public AnnotationFlyout(IReadOnlyList<AnnotationAction> actions, FrameworkElement text, Rect line)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var action in actions)
        {
            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { new FontIcon { Glyph = Glyph(action.Kind), FontSize = 14 }, new TextBlock { Text = action.Title } },
                },
                Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                // The text keeps the focus, because its selection is only visible then.
                AllowFocusOnInteraction = false,
            };
            AutomationProperties.SetAutomationId(button, action.Id);
            AutomationProperties.SetName(button, action.Title);
            button.Click += (_, _) => action.Perform();
            row.Children.Add(button);
        }
        flyout = new Flyout { Content = row, FlyoutPresenterStyle = Presenter(new Thickness(4)) };
        AutomationProperties.SetAutomationId(row, "annotation-popover");
        AutomationProperties.SetName(row, L.T("Note"));
        flyout.ShowAt(text, Options(line, FlyoutShowMode.Transient));
    }

    public void Close() => flyout.Hide();

    internal static FlyoutShowOptions Options(Rect line, FlyoutShowMode mode) => new()
    {
        Placement = FlyoutPlacementMode.Bottom,
        Position = new Point(line.X, line.Bottom),
        // The flyout goes above the line when there is not enough room below.
        ExclusionRect = line,
        ShowMode = mode,
    };

    internal static Style Presenter(Thickness padding) => new(typeof(FlyoutPresenter))
    {
        BasedOn = (Style)Application.Current.Resources["DefaultFlyoutPresenterStyle"],
        Setters =
        {
            new Setter(Control.PaddingProperty, padding),
            new Setter(FrameworkElement.MinWidthProperty, 0.0),
            new Setter(FrameworkElement.MinHeightProperty, 0.0),
        },
    };

    private static string Glyph(AnnotationActionKind kind) => kind switch
    {
        AnnotationActionKind.Note => "\uE70F",
        AnnotationActionKind.Highlight => "\uE7E6",
        _ => "\uE74D",
    };
}

/// <summary>The panel for writing a note in the native appearance.</summary>
internal sealed class NoteFlyout : IClosable
{
    private readonly Flyout flyout;

    public NoteFlyout(string note, FrameworkElement text, Rect line, Action<string?> save, Action? delete)
    {
        var field = new TextBox { Text = note, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Width = 300, Height = 110 };
        ScrollViewer.SetVerticalScrollBarVisibility(field, ScrollBarVisibility.Auto);
        AutomationProperties.SetAutomationId(field, "note-field");
        AutomationProperties.SetName(field, L.T("Note"));

        void Save()
        {
            var trimmed = field.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
            save(trimmed.Length == 0 ? null : trimmed);
        }

        var saveButton = new Button { Content = L.T("Save"), Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(saveButton, "note-save");
        saveButton.Click += (_, _) => Save();
        var accelerator = new KeyboardAccelerator { Key = VirtualKey.Enter, Modifiers = VirtualKeyModifiers.Control };
        accelerator.Invoked += (_, args) => { args.Handled = true; Save(); };
        saveButton.KeyboardAccelerators.Add(accelerator);

        var buttons = new Grid { Children = { saveButton } };
        if (delete is not null)
        {
            var deleteButton = new Button { Content = L.T("Delete") };
            AutomationProperties.SetAutomationId(deleteButton, "note-delete");
            deleteButton.Click += (_, _) => delete();
            buttons.Children.Add(deleteButton);
        }
        flyout = new Flyout
        {
            Content = new StackPanel { Spacing = 10, Children = { new TextBlock { Text = L.T("Note"), Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] }, field, buttons } },
            FlyoutPresenterStyle = AnnotationFlyout.Presenter(new Thickness(14)),
        };
        flyout.Opened += (_, _) => field.Focus(FocusState.Programmatic);
        flyout.Closed += (_, _) => Closed?.Invoke();
        flyout.ShowAt(text, AnnotationFlyout.Options(line, FlyoutShowMode.Standard));
    }

    public event Action? Closed;

    public void Close() => flyout.Hide();
}
