using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

/// <summary>Explains why the question pack can't be opened and what can be done.</summary>
internal sealed partial class PackFailure : UserControl
{
    public PackFailure(AppModel model, string message, Action choose)
    {
        var library = model.Library;
        List<Button> actions = [Controls.Button(L.T("Try Again"), async () => await library.OpenAsync(), isProminent: true, "try-again")];
        if (library.CanChoosePack) actions.Add(Controls.Button(L.T("Choose a File…"), choose, id: "pack-file"));
        if (library.Online is not null && !library.UsesOnlinePack) actions.Add(Controls.Button(L.T("Use the Online Pack"), async () => await library.OpenOnlinePackAsync(), id: "pack-online"));
        Content = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new MessageView("\uE7B8", L.T("Can’t Open Question Pack"), message, actions), new UpdateLink(model) },
        };
    }
}
