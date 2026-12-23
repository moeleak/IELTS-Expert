using IELTSExpert.Core.Localization;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace IELTSExpert.Questions;

/// <summary>A blank in the exam style. It shows the bold question number in the centre while it is empty and doesn't have the cursor.</summary>
public sealed partial class ExamBlank : UserControl
{
    private readonly TextBox input;
    private readonly TextBlock number;
    private readonly ExamTheme theme;
    private bool isComposing;

    public ExamBlank(int number, TextLook look)
    {
        theme = look.Theme ?? throw new ArgumentException("The exam style needs its colours", nameof(look));
        var height = Math.Round(24 * theme.Scale);
        input = new TextBox
        {
            Style = (Style)Application.Current.Resources["ExamTextBoxStyle"],
            FontFamily = look.Font,
            FontSize = look.Size,
            Foreground = theme[color => color.Text],
            Background = theme[color => color.Background],
            BorderBrush = theme[color => color.Control],
            RequestedTheme = theme.ElementTheme,
        };
        this.number = new TextBlock
        {
            Text = $"{number}",
            FontFamily = look.Font,
            FontSize = look.Size,
            FontWeight = FontWeights.Bold,
            Foreground = theme[color => color.Text],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        AutomationProperties.SetAccessibilityView(this.number, AccessibilityView.Raw);
        AutomationProperties.SetAutomationId(input, $"blank-{number}");
        AutomationProperties.SetName(input, L.T("Question %lld", number));
        IsTabStop = false;
        Width = 140 * theme.Scale;
        Height = height;
        Margin = look.InlineMargin(height);
        Content = new Grid { Children = { input, this.number } };

        input.TextChanged += (_, _) =>
        {
            ShowNumber();
            Changed?.Invoke(input.Text);
        };
        input.GotFocus += (_, _) => { ShowNumber(); Focused?.Invoke(); };
        input.LostFocus += (_, _) => ShowNumber();
        // Return chooses a candidate while an input method is composing text.
        input.TextCompositionStarted += (_, _) => isComposing = true;
        input.TextCompositionEnded += (_, _) => isComposing = false;
        input.KeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.Enter || isComposing) return;
            args.Handled = true;
            Submitted?.Invoke();
        };
    }

    public event Action<string>? Changed;
    public event Action? Focused;
    public event Action? Submitted;

    public string Text
    {
        get => input.Text;
        set { if (input.Text != value) input.Text = value; }
    }

    public bool IsCurrent
    {
        set
        {
            input.BorderBrush = theme[color => value ? color.Accent : color.Control];
            input.BorderThickness = new Thickness(value ? 2 : 1);
        }
    }

    public void TakeFocus() => input.Focus(FocusState.Programmatic);

    private void ShowNumber() => number.Visibility = input.Text.Length == 0 && input.FocusState == FocusState.Unfocused ? Visibility.Visible : Visibility.Collapsed;
}
