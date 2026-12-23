using IELTSExpert.Core.Settings;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace IELTSExpert.Exam.Computer;

/// <summary>Colours and text size of the exam style. Question controls get null in the native appearance and choose their look by it.</summary>
public sealed class ExamTheme(ExamContrast contrast, ExamTextSize size)
{
    private readonly Dictionary<uint, SolidColorBrush> brushes = [];

    public ExamContrast Contrast { get; } = contrast;

    /// <summary>Body text size.</summary>
    public double Points { get; } = (double)size;
    public double Scale => Points / (double)ExamTextSize.Regular;
    public double LineSpacing => Points * 0.35;
    public ElementTheme ElementTheme => Contrast == ExamContrast.BlackOnWhite ? ElementTheme.Light : ElementTheme.Dark;

    public Palette Colors { get; } = contrast switch
    {
        ExamContrast.WhiteOnBlack => Palette.WhiteOnBlack,
        ExamContrast.YellowOnBlack => Palette.YellowOnBlack,
        _ => Palette.BlackOnWhite,
    };

    public static FontFamily Font { get; } = new("Arial");

    /// <summary>Room to click around a button that is only a text.</summary>
    public static Thickness TextButtonPadding { get; } = new(8, 4, 8, 5);

    public SolidColorBrush this[Func<Palette, uint> color]
    {
        get
        {
            var value = color(Colors);
            if (!brushes.TryGetValue(value, out var brush)) brushes[value] = brush = new SolidColorBrush(Color(value));
            return brush;
        }
    }

    // MARK: Controls

    /// <summary>Text in the size of the exam.</summary>
    public TextBlock Label(string text, bool isBold = false, Func<Palette, uint>? color = null, double ratio = 1)
    {
        var label = FixedLabel(text, Points * ratio, isBold, color);
        label.IsTextScaleFactorEnabled = true;
        return label;
    }

    /// <summary>Text that follows neither the text size of the exam nor the one of Windows, such as in the header, which has a fixed height.</summary>
    public TextBlock FixedLabel(string text, double points, bool isBold = false, Func<Palette, uint>? color = null) => new()
    {
        Text = text,
        FontFamily = Font,
        FontSize = points,
        IsTextScaleFactorEnabled = false,
        FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = this[color ?? (palette => palette.Text)],
        VerticalAlignment = VerticalAlignment.Center,
    };

    public FontIcon Icon(string glyph, double points, Func<Palette, uint>? color = null) => new()
    {
        Glyph = glyph,
        FontSize = points,
        Foreground = this[color ?? (palette => palette.Text)],
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A button that only shows its content. It leaves the cursor where it is.</summary>
    public static Button Button(object content, string name, Action clicked, string? id = null)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["ExamPlainButtonStyle"],
            Content = content,
            AllowFocusOnInteraction = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        AutomationProperties.SetName(button, name);
        if (id is not null) AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => clicked();
        return button;
    }

    /// <summary>Changes the background while the pointer is over a control.</summary>
    public void Hover(UIElement control, Func<Palette, uint> color, Action<Brush> paint)
    {
        control.PointerEntered += (_, _) => paint(this[color]);
        control.PointerExited += (_, _) => paint(Transparent);
        control.PointerCanceled += (_, _) => paint(Transparent);
        paint(Transparent);
    }

    /// <summary>Unlike no background at all, this one reacts to the pointer.</summary>
    public static SolidColorBrush Transparent => new(Microsoft.UI.Colors.Transparent);

    private static Color Color(uint value) => Windows.UI.Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);

    /// <summary>The same colours as in ExamTheme.swift of the Mac app.</summary>
    public sealed record Palette
    {
        public required uint Background { get; init; }
        public required uint Text { get; init; }
        public required uint Navigation { get; init; }
        public required uint Faint { get; init; }
        public required uint Brand { get; init; }
        public required uint Banner { get; init; }
        public required uint BannerBorder { get; init; }
        public required uint Hairline { get; init; }
        /// <summary>The blue frame around the current question.</summary>
        public required uint Accent { get; init; }
        public required uint Selected { get; init; }
        public required uint Hover { get; init; }
        public required uint Mark { get; init; }
        /// <summary>Borders of text fields and the split handle.</summary>
        public required uint Control { get; init; }
        /// <summary>The frame around the writing area.</summary>
        public required uint Essay { get; init; }
        public required uint EssayFocused { get; init; }
        public required uint Chip { get; init; }
        public required uint Button { get; init; }
        public required uint ButtonText { get; init; }
        public required uint PreviousButton { get; init; }
        public required uint DisabledButton { get; init; }
        public required uint Submit { get; init; }
        /// <summary>The line above a question number, which changes colour once answered.</summary>
        public required uint Track { get; init; }
        public required uint Answered { get; init; }
        public required uint Highlight { get; init; }
        public required uint Note { get; init; }
        public required uint AnnotatedText { get; init; }
        public required uint Selection { get; init; }
        public required uint SelectionText { get; init; }
        /// <summary>The box with Note and Highlight.</summary>
        public required uint PopoverFrame { get; init; }
        public required uint PopoverText { get; init; }
        public required uint PopoverHover { get; init; }
        /// <summary>The frame around a list of options, and the notes panel.</summary>
        public required uint Card { get; init; }
        public required uint Sidebar { get; init; }
        public required uint NoteField { get; init; }
        public required uint NoteFieldFocused { get; init; }
        public required uint Link { get; init; }

        public static readonly Palette BlackOnWhite = new()
        {
            Background = 0xFFFFFF, Text = 0x000000, Navigation = 0x333333, Faint = 0x757575, Brand = 0xD7182A,
            Banner = 0xF1F2EC, BannerBorder = 0xD5D5D5, Hairline = 0xC4C4C4, Accent = 0x418EC8, Selected = 0xBBD8F0,
            Hover = 0xE3E3E3, Mark = 0x0B6FEA, Control = 0x535353, Essay = 0x595959, EssayFocused = 0x007AF5,
            Chip = 0x919191, Button = 0x000000, ButtonText = 0xFFFFFF, PreviousButton = 0x4A4A4A, DisabledButton = 0xDDDDDD,
            Submit = 0xEFEFEF, Track = 0xD7D7D7, Answered = 0x358E14, Highlight = 0x7D4A5A, Note = 0x1E46BE,
            AnnotatedText = 0xFFFFFF, Selection = 0x084BAF, SelectionText = 0xFFFFFF, PopoverFrame = 0x737373, PopoverText = 0x737373,
            PopoverHover = 0x202020, Card = 0xC1C1C1, Sidebar = 0xE8E8E8, NoteField = 0x949494, NoteFieldFocused = 0x4B90C5,
            Link = 0x004080,
        };

        public static readonly Palette WhiteOnBlack = new()
        {
            Background = 0x000000, Text = 0xFFFFFF, Navigation = 0xCCCCCC, Faint = 0x8A8A8A, Brand = 0xFFFFFF,
            Banner = 0x000000, BannerBorder = 0xD5D5D5, Hairline = 0x3B3B3B, Accent = 0xBE7139, Selected = 0x44270F,
            Hover = 0x1C1C1C, Mark = 0xF49015, Control = 0xACACAC, Essay = 0xA6A6A6, EssayFocused = 0xFF850A,
            Chip = 0x919191, Button = 0xFFFFFF, ButtonText = 0x000000, PreviousButton = 0xB5B5B5, DisabledButton = 0x515151,
            Submit = 0x101010, Track = 0x4A4A4A, Answered = 0xCA71EB, Highlight = 0xFFFF99, Note = 0x3CFFFF,
            AnnotatedText = 0x000000, Selection = 0xE38C08, SelectionText = 0x000000, PopoverFrame = 0x8C8C8C, PopoverText = 0x8C8C8C,
            PopoverHover = 0xDFDFDF, Card = 0x3E3E3E, Sidebar = 0x171717, NoteField = 0xACACAC, NoteFieldFocused = 0xB46F3A,
            Link = 0xFFFFFF,
        };

        public static readonly Palette YellowOnBlack = new()
        {
            Background = 0x000000, Text = 0xFFFF00, Navigation = 0xFFFF00, Faint = 0xC1C1C1, Brand = 0xFFFF00,
            Banner = 0x000000, BannerBorder = 0xD5D5D5, Hairline = 0x666666, Accent = 0x00FFFF, Selected = 0x002B2B,
            Hover = 0x1F1F00, Mark = 0x00FFFF, Control = 0xFFFF00, Essay = 0xFFFF00, EssayFocused = 0x00FFFF,
            Chip = 0xC1C1C1, Button = 0xFFFF00, ButtonText = 0x000000, PreviousButton = 0xB3B300, DisabledButton = 0x515151,
            Submit = 0x404000, Track = 0x808000, Answered = 0xFF0DFF, Highlight = 0xB3B3B3, Note = 0x3CFFFF,
            AnnotatedText = 0x000000, Selection = 0xE38C08, SelectionText = 0x000000, PopoverFrame = 0xFFFF00, PopoverText = 0xB3B300,
            PopoverHover = 0xFFFF00, Card = 0xC1C1C1, Sidebar = 0x1A1A1A, NoteField = 0xFFFF00, NoteFieldFocused = 0x878317,
            Link = 0xFFFF00,
        };
    }
}
