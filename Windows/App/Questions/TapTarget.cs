using IELTSExpert.Shared;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace IELTSExpert.Questions;

/// <summary>Something that can be clicked and dragged. A button would keep the pointer for itself, so its content could not be dragged.</summary>
internal partial class TapTarget : UserControl
{
    public TapTarget()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        // A click leaves the cursor in the field where it is.
        AllowFocusOnInteraction = false;
        // Like every button of Windows, also inside a text, whose pointer it would show otherwise.
        ProtectedCursor = Cursors.Arrow;
    }

    /// <summary>A click, which <see cref="OptionDrag"/> tells from dragging, or a key.</summary>
    public Action? Activated { get; set; }

    /// <summary>What a gap contains, for assistive apps. Null for options.</summary>
    public string? Value
    {
        get;
        set
        {
            var old = field;
            field = value;
            if (old != value) FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, old ?? "", value ?? "");
        }
    }

    /// <summary>Whether an option is picked. Null for gaps.</summary>
    public bool? IsPicked
    {
        get;
        set
        {
            var old = field;
            field = value;
            if (old != value) FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, State(old), State(value));
        }
    }

    private static ToggleState State(bool? isPicked) => isPicked == true ? ToggleState.On : ToggleState.Off;

    protected override void OnKeyDown(KeyRoutedEventArgs args)
    {
        base.OnKeyDown(args);
        if (args.Key is not (VirtualKey.Enter or VirtualKey.Space)) return;
        args.Handled = true;
        Activated?.Invoke();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer(TapTarget owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider, IValueProvider, IToggleProvider
    {
        public bool IsReadOnly => true;
        public string Value => owner.Value ?? "";
        public ToggleState ToggleState => State(owner.IsPicked);

        public void Invoke() => owner.Activated?.Invoke();
        public void Toggle() => owner.Activated?.Invoke();
        public void SetValue(string value) => throw new InvalidOperationException("Choose an option instead");

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(TapTarget);

        protected override object? GetPatternCore(PatternInterface patternInterface) => patternInterface switch
        {
            PatternInterface.Invoke => this,
            PatternInterface.Value when owner.Value is not null => this,
            PatternInterface.Toggle when owner.IsPicked is not null => this,
            _ => base.GetPatternCore(patternInterface),
        };
    }
}
