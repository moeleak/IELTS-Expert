using IELTSExpert.Core.Localization;

namespace IELTSExpert.Core.Settings;

/// <summary>The appearance of the exam screens, chosen in Settings. It only affects answering; reviews always use the native appearance.</summary>
public enum ExamAppearance
{
    /// <summary>Follows the computer-delivered IELTS.</summary>
    Computer,

    /// <summary>Uses the controls of Windows.</summary>
    Native,
}

/// <summary>The three text sizes of the exam options; the value is the body size.</summary>
public enum ExamTextSize
{
    Regular = 16,
    Large = 19,
    ExtraLarge = 22,
}

/// <summary>The three colour schemes of the exam options.</summary>
public enum ExamContrast
{
    BlackOnWhite,
    WhiteOnBlack,
    YellowOnBlack,
}

public static class ExamSettings
{
    extension(ExamAppearance appearance)
    {
        public string Label => appearance == ExamAppearance.Computer ? L.T("Computer-Delivered IELTS") : L.T("Windows");

        public string Summary => appearance == ExamAppearance.Computer
            ? L.T("Follows the layout, colours and controls of the computer-delivered IELTS. Reviews use the Windows style.")
            : L.T("Uses standard Windows controls and follows the light or dark mode of Windows.");
    }

    // The exam options are English in every language.

    extension(ExamTextSize size)
    {
        public string Label => size switch
        {
            ExamTextSize.Regular => "Regular",
            ExamTextSize.Large => "Large",
            _ => "Extra large",
        };

        public ExamTextSize Stepped(int offset)
        {
            var all = Enum.GetValues<ExamTextSize>();
            return all[Math.Clamp(Array.IndexOf(all, size) + offset, 0, all.Length - 1)];
        }
    }

    extension(ExamContrast contrast)
    {
        public string Label => contrast switch
        {
            ExamContrast.BlackOnWhite => "Black on white",
            ExamContrast.WhiteOnBlack => "White on black",
            _ => "Yellow on black",
        };
    }
}
