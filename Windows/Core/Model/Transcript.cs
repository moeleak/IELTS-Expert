using System.Text.Json;
using System.Text.Json.Serialization;

namespace IELTSExpert.Core.Model;

/// <summary>A transcript with word timings in milliseconds.</summary>
public sealed record Transcript
{
    public required IReadOnlyList<TranscriptSegment> Segments { get; init; }

    [JsonIgnore]
    public IEnumerable<TranscriptSentence> Sentences => Segments.SelectMany(segment => segment.Sentences);
}

public sealed record TranscriptSegment
{
    public required int Speaker { get; init; }
    public required IReadOnlyList<TranscriptSentence> Sentences { get; init; }
}

public sealed record TranscriptSentence
{
    public required int Index { get; init; }
    public required string Text { get; init; }
    public required int Start { get; init; }
    public required int End { get; init; }
    public required IReadOnlyList<TranscriptWord> Words { get; init; }
}

/// <summary>There are more than 200,000 words in the pack; ["text", start, end] arrays save space.</summary>
[JsonConverter(typeof(TranscriptWordConverter))]
public readonly record struct TranscriptWord(string Text, int Start, int End);

internal sealed class TranscriptWordConverter : JsonConverter<TranscriptWord>
{
    public override TranscriptWord Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray || !reader.Read() || reader.TokenType != JsonTokenType.String) throw new JsonException("expected a word");
        var text = reader.GetString()!;
        var start = Number(ref reader);
        var end = Number(ref reader);
        // Later versions may add more fields.
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) reader.Skip();
        return new TranscriptWord(text, start, end);
    }

    public override void Write(Utf8JsonWriter writer, TranscriptWord value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(value.Text);
        writer.WriteNumberValue(value.Start);
        writer.WriteNumberValue(value.End);
        writer.WriteEndArray();
    }

    private static int Number(ref Utf8JsonReader reader) => reader.Read() && reader.TokenType == JsonTokenType.Number ? reader.GetInt32() : throw new JsonException("expected a time");
}
