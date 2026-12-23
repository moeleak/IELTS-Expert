using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IELTSExpert.Shared;

public sealed partial class MessageView : UserControl
{
    public MessageView(string glyph, string title, string message = "", params IEnumerable<ButtonBase> actions)
    {
        InitializeComponent();
        Icon.Glyph = glyph;
        TitleText.Text = title;
        MessageText.Text = message;
        MessageText.Visibility = Controls.Visible(message.Length > 0);
        foreach (var action in actions) ActionPanel.Children.Add(action);
        ActionPanel.Visibility = Controls.Visible(ActionPanel.Children.Count > 0);
    }
}
