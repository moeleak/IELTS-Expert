using IELTSExpert.Core;
using IELTSExpert.Settings;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

/// <summary>For the pages without a sidebar. A new question pack may need a newer app before it can be opened.</summary>
internal sealed partial class UpdateLink : HyperlinkButton
{
    public UpdateLink(AppModel model)
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        Click += (_, _) => App.Current.ShowSettings(model, SettingsPage.General);
        this.Follow(model.Updates, _ =>
        {
            var update = model.Updates.AppUpdate;
            Visibility = Controls.Visible(update is not null);
            if (update is null) return;
            Content = L.T("Update to IELTS Expert %@", update.Version);
        });
    }
}
