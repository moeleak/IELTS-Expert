using IELTSExpert.Core.Localization;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Intensive;

/// <summary>Where the current sentence is written during a dictation. It takes the cursor when it appears.</summary>
internal sealed partial class DictationField : UserControl
{
    private readonly AnswerBox box;

    public DictationField(string text, double size, Action<string> changed, Action check)
    {
        IsTabStop = false;
        var prompt = L.T("Type what you hear, then press Enter to check");
        box = new AnswerBox { Answer = text, FontSize = size, TextWrapping = TextWrapping.Wrap, PlaceholderText = prompt };
        AutomationProperties.SetAutomationId(box, "dictation-field");
        AutomationProperties.SetName(box, prompt);
        box.TextChanged += (_, _) => changed(box.Answer);
        void Check()
        {
            // The field reports its text a moment after typing.
            changed(box.Answer);
            check();
        }
        box.Submitted += Check;
        box.Loaded += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectionStart = box.Text.Length;
        };
        var button = Controls.Button(L.T("Check"), Check, id: "dictation-check");
        button.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(button, 1);
        Content = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { box, button } };
    }

    public double TextSize { set => box.FontSize = value; }
}
