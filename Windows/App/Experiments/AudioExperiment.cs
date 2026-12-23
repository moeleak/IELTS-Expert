using System.Globalization;
using IELTSExpert.Audio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace IELTSExpert.Experiments;

/// <summary>Tries out the speed, seeking and exact stopping of the sound. The built-in sound is a scale with one note per second.</summary>
public sealed partial class AudioExperiment : UserControl
{
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap }, log = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Slider position = new() { Minimum = 0, StepFrequency = 0.01, Width = 480 };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(10) };
    private MediaPlayerOutput? output;
    private double? stop;
    private bool isShowing;

    public AudioExperiment()
    {
        AutomationProperties.SetAutomationId(status, "experiment-status");
        AutomationProperties.SetAutomationId(log, "experiment-log");
        AutomationProperties.SetName(position, "Position");
        var speeds = new ComboBox { ItemsSource = new[] { 0.5, 0.75, 1, 1.25, 1.5, 2 }, Header = "Speed" };
        speeds.SelectionChanged += (_, _) => { if (output is not null) output.Rate = (double)speeds.SelectedItem; };
        position.ValueChanged += (_, args) => { if (!isShowing && output is not null) output.Position = args.NewValue; };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Button("Play", "play", () => Play(null)),
                Button("Pause", "pause", () => output?.Pause()),
                Button("Play second 2 to 4", "play-part", () => { if (output is not null) output.Position = 2; Play(4); }),
                Button("Open an MP3 file…", "open", async () => await OpenAsync()),
            },
        };
        Content = new StackPanel { Padding = new Thickness(24), Spacing = 16, Children = { buttons, position, speeds, status, log } };
        timer.Tick += (_, _) => Tick();
        Unloaded += (_, _) => { timer.Stop(); output?.Dispose(); };
        Load(CreateScale());
        speeds.SelectedIndex = 2;
        timer.Start();
    }

    private static Button Button(string title, string id, Action action)
    {
        var button = new Button { Content = title };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => action();
        return button;
    }

    private void Load(byte[] data)
    {
        output?.Dispose();
        output = new MediaPlayerOutput(data);
        position.Maximum = output.Duration;
        output.Ended += () => log.Text = "ended";
        output.Failed += reason => log.Text = $"failed: {reason}";
        log.Text = string.Create(CultureInfo.InvariantCulture, $"duration {output.Duration:0.000} s, known before playing");
    }

    private void Play(double? until)
    {
        stop = until;
        output?.Play();
    }

    private void Tick()
    {
        if (output is null) return;
        var now = output.Position;
        if (stop is { } end && now >= end)
        {
            output.Pause();
            stop = null;
            log.Text = string.Create(CultureInfo.InvariantCulture, $"stopped {(now - end) * 1000:0} ms after the end of the part");
        }
        isShowing = true;
        position.Value = now;
        isShowing = false;
        status.Text = string.Create(CultureInfo.InvariantCulture, $"{now:0.00} / {output.Duration:0.00} s");
    }

    private async Task OpenAsync()
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId) { FileTypeFilter = { ".mp3", ".wav" } };
        if (await picker.PickSingleFileAsync() is not { } file) return;
        try { Load(await File.ReadAllBytesAsync(file.Path)); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { log.Text = error.Message; }
    }

    /// <summary>Eight seconds of sound: the notes of C major, each with a short gap at the end.</summary>
    private static byte[] CreateScale()
    {
        const int frequency = 44_100;
        double[] notes = [261.63, 293.66, 329.63, 349.23, 392.00, 440.00, 493.88, 523.25];
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        var size = notes.Length * frequency * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + size);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(frequency);
        writer.Write(frequency * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
        foreach (var note in notes)
        {
            for (var index = 0; index < frequency; index++)
            {
                var time = index / (double)frequency;
                var volume = Math.Clamp(Math.Min(time / 0.02, (0.9 - time) / 0.05), 0, 1);
                writer.Write((short)(Math.Sin(2 * Math.PI * note * time) * volume * 8000));
            }
        }
        writer.Flush();
        return data.ToArray();
    }
}
