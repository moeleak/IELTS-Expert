using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

public sealed partial class PackChooser : UserControl
{
    private readonly AppModel model;
    private readonly Action choose;

    public PackChooser(AppModel model, Action choose)
    {
        this.model = model;
        this.choose = choose;
        InitializeComponent();
        OnlineCard.Visibility = Controls.Visible(model.Library.Online is not null);
        Update.Content = new UpdateLink(model);
    }

    private async void UseOnlinePack(object sender, RoutedEventArgs args) => await model.Library.OpenOnlinePackAsync();

    private void ChooseFile(object sender, RoutedEventArgs args) => choose();
}
