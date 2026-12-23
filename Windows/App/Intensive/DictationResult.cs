using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Documents;
using Windows.UI.Text;

namespace IELTSExpert.Intensive;

/// <summary>What was typed, compared with the sentence: missing words are red and underlined, words that were not said are crossed out.</summary>
internal sealed partial class DictationResult : UserControl
{
    public DictationResult(IReadOnlyList<DictationWord> words, double size, Action retry)
    {
        IsTabStop = false;
        // Parts of a text have no styles, so they take their colours from these invisible ones. They follow a change between light and dark.
        TextBlock missed = new() { Style = Styles.Find("WrongTextStyle"), Visibility = Visibility.Collapsed }, extra = new() { Style = Styles.Find("SecondaryTextStyle"), Visibility = Visibility.Collapsed };
        var paragraph = new Paragraph();
        foreach (var (text, state) in words)
        {
            if (paragraph.Inlines.Count > 0) paragraph.Inlines.Add(new Run { Text = " " });
            var run = new Run { Text = text };
            if (state != DictationState.Correct)
            {
                run.TextDecorations = state == DictationState.Missed ? TextDecorations.Underline : TextDecorations.Strikethrough;
                BindingOperations.SetBinding(run, TextElement.ForegroundProperty, new Binding { Source = state == DictationState.Missed ? missed : extra, Path = new PropertyPath("Foreground") });
            }
            paragraph.Inlines.Add(run);
        }
        var block = new RichTextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, IsTabStop = false };
        // WinUI can't measure an empty paragraph.
        if (paragraph.Inlines.Count > 0) block.Blocks.Add(paragraph);

        var amount = new TextBlock { Text = L.T("%lld / %lld words correct", words.Count(word => word.State == DictationState.Correct), words.Count(word => word.State != DictationState.Extra)), Style = Styles.Find("SecondaryTextStyle"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(amount, "dictation-result");
        var rewrite = new HyperlinkButton { Content = L.T("Rewrite"), FontSize = 12, Padding = new Thickness(6, 3, 6, 4) };
        rewrite.Click += (_, _) => retry();
        AutomationProperties.SetAutomationId(rewrite, "dictation-retry");
        Content = new StackPanel
        {
            Spacing = 2,
            Children = { missed, extra, block, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { amount, rewrite } } },
        };
    }
}
