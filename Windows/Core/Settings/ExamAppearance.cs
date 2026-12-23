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
