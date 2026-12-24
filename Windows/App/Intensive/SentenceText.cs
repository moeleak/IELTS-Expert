using IELTSExpert.Core;
using IELTSExpert.Shared;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace IELTSExpert.Intensive;

/// <summary>A sentence of the transcript. It marks the word that is spoken, and tells which word was clicked.</summary>
internal sealed partial class SentenceText : UserControl
{
    private readonly RichTextBlock block = new() { IsTextSelectionEnabled = false, TextWrapping = TextWrapping.Wrap, Style = Styles.Find("SentenceTextStyle") };
    private readonly Run run;
    private readonly SentenceWords words;
    private int? spoken;

    /// <param name="clicked">Gets the position of the word that was clicked, if there is one.</param>
    public SentenceText(TranscriptSentence sentence, Action<int?> clicked)
    {
        IsTabStop = false;
        words = new SentenceWords(sentence);
        run = new Run { Text = sentence.Text };
        block.Blocks.Add(new Paragraph { Inlines = { run } });
        Content = block;
        AutomationProperties.SetAutomationId(block, $"sentence-{sentence.Index}");
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
        block.Tapped += (_, args) => clicked(words.WordAt(block.GetPositionFromPoint(args.GetPosition(block)).Offset - run.ContentStart.Offset));
        ActualThemeChanged += (_, _) => Paint();
    }

    public double TextSize { set => block.FontSize = value; }

    /// <summary>Marks the word that is spoken at a time in seconds. This doesn't change the layout.</summary>
    public void ShowWord(double? seconds)
    {
        var word = seconds is { } now ? words.SpokenAt(now) : null;
        if (spoken == word) return;
        spoken = word;
        Paint();
    }

    private void Paint()
    {
        block.TextHighlighters.Clear();
        if (spoken is not { } word || words.RangeOf(word) is not { } range) return;
        // Text without selection doesn't need the colour of the selection, so the style uses it for the word. Without a foreground the word would become black.
        block.TextHighlighters.Add(new TextHighlighter { Background = block.SelectionHighlightColor, Foreground = block.Foreground, Ranges = { new TextRange(range.Start, range.Length) } });
    }
}
