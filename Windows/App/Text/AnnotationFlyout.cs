using IELTSExpert.Core.Localization;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Foundation;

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
        // It is below the text also at the bottom of the window, and reaches out of it there.
        flyout = new Flyout { Content = row, FlyoutPresenterStyle = Presenter(new Thickness(4)), ShouldConstrainToRootBounds = false };
        AutomationProperties.SetAutomationId(row, "annotation-popover");
        AutomationProperties.SetName(row, L.T("Note"));
        flyout.ShowAt(text, Options(line, FlyoutShowMode.Transient));
    }

    public void Close() => flyout.Hide();

    internal static FlyoutShowOptions Options(Rect line, FlyoutShowMode mode) => new()
    {
        Placement = FlyoutPlacementMode.Bottom,
        Position = new Point(line.X, line.Bottom),
        // It never covers the line. Only at the bottom of the screen, it goes above it.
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
        var field = new AnswerBox { Answer = note, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Width = 300, Height = 110 };
        ScrollViewer.SetVerticalScrollBarVisibility(field, ScrollBarVisibility.Auto);
        AutomationProperties.SetAutomationId(field, "note-field");
        AutomationProperties.SetName(field, L.T("Note"));

        void Save()
        {
            var trimmed = field.Answer.Trim();
            save(trimmed.Length == 0 ? null : trimmed);
        }

        var saveButton = new Button { Content = L.T("Save"), Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(saveButton, "note-save");
        saveButton.Click += (_, _) => Save();
        // With Ctrl+Enter. An accelerator would come after the one that submits the exercise.
        field.Submitted += Save;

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
            ShouldConstrainToRootBounds = false,
        };
        field.ShowTextCursorInOwnWindow();
        flyout.Opened += (_, _) => field.Focus(FocusState.Programmatic);
        flyout.Closed += (_, _) => Closed?.Invoke();
        flyout.ShowAt(text, AnnotationFlyout.Options(line, FlyoutShowMode.Standard));
    }

    public event Action? Closed;

    public void Close() => flyout.Hide();
}
