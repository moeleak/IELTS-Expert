using System.Text;

namespace IELTSExpert.Core;

/// <summary>
/// The texts of fields with half of an emoji. An input method may hand one over in two steps, but the library only knows whole characters and stores another one instead.
/// Until the rest arrives, the field finds its own text here. Otherwise a view would replace it.
/// </summary>
internal sealed class HalfTexts<TKey> where TKey : notnull
{
    private readonly Dictionary<TKey, (string Typed, string Stored)> texts = [];

    public void Remember(TKey field, string typed)
    {
        var stored = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(typed));
        if (stored == typed) texts.Remove(field);
        else texts[field] = (typed, stored);
    }

    /// <summary>The text of a field as it was typed.</summary>
    /// <param name="stored">Its text in the library.</param>
    public string Typed(TKey field, string stored) => texts.TryGetValue(field, out var text) && text.Stored == stored ? text.Typed : stored;
}
