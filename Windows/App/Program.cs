using IELTSExpert.Core;
using IELTSExpert.Core.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace IELTSExpert;

public static class Program
{
    public static LaunchOptions Options { get; } = new(Environment.GetCommandLineArgs()[1..], acceptsOptions: BuildInfo.IsPreview);

    [STAThread]
    private static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App();
        });
    }
}
