namespace IELTSExpert.Core;

/// <summary>Day and time in the time zone of the computer and in the interface language.</summary>
public static class Dates
{
    public static string ShortDate(DateTime date) => date.ToLocalTime().ToString("g", L.Culture);

    public static string LongDate(DateTime date) => date.ToLocalTime().ToString("f", L.Culture);
}
