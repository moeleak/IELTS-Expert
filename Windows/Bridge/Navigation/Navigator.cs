using CommunityToolkit.Mvvm.ComponentModel;

namespace IELTSExpert.Core;

/// <summary>What the main window shows.</summary>
public sealed partial class Navigator : ObservableObject
{
    [ObservableProperty]
    public partial SidebarSection Section { get; set; }

    /// <summary>A task that fills the window. The sidebar and update notices are hidden while it runs. Null while the library is shown.</summary>
    [ObservableProperty]
    public partial Activity? Activity { get; private set; }

    public void Open(Activity activity) => Activity = activity;

    public void Close() => Activity = null;
}
