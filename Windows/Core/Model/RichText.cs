using System.Text.Json;
using System.Text.Json.Serialization;

namespace IELTSExpert.Core.Model;

[Flags]
public enum InlineStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
}

/// <summary>Inline content: styled text, a line break, or a blank. As JSON: {"text":"…","style":1}, {"blank":3}, {"break":true}.</summary>
[JsonConverter(typeof(InlineConverter))]
public abstract record Inline
{
    private Inline() { }

    public sealed record Text(string Value, InlineStyle Style = InlineStyle.None) : Inline;

    public sealed record LineBreak : Inline;

    public sealed record Blank(int Number) : Inline;
}

/// <summary>A block of text, a table, or a bordered box of a flow chart.</summary>
[JsonConverter(typeof(BlockConverter))]
public abstract record Block
{
    private Block() { }

    public sealed record Text(BlockText Content) : Block;

    public sealed record Table(BlockTable Content) : Block;

    public sealed record Box(IReadOnlyList<Block> Content) : Block;
}

public sealed record BlockText
{
    public required IReadOnlyList<Inline> Inlines { get; init; }
    public required bool Centered { get; init; }
    public required int Indent { get; init; }
    public string? Bullet { get; init; }
}

public sealed record BlockTable
{
    public required bool Bordered { get; init; }
    public required IReadOnlyList<IReadOnlyList<TableCell>> Rows { get; init; }
}

public sealed record TableCell
{
    public required IReadOnlyList<Block> Blocks { get; init; }
    public required bool IsHeader { get; init; }
    public required int ColumnSpan { get; init; }
    public required int RowSpan { get; init; }
}

public static class RichTextExtensions
{
    public static string PlainText(this IEnumerable<Inline> inlines) => string.Concat(inlines.Select(inline => inline switch
    {
        Inline.Text text => text.Value,
        Inline.LineBreak => "\n",
        _ => "____",
    }));

    public static IEnumerable<int> Blanks(this IEnumerable<Inline> inlines) => inlines.OfType<Inline.Blank>().Select(blank => blank.Number);

    /// <summary>The numbers of all blanks in reading order.</summary>
    public static IEnumerable<int> Blanks(this IEnumerable<Block> blocks) => blocks.SelectMany(block => block switch
    {
        Block.Text text => text.Content.Inlines.Blanks(),
        Block.Table table => table.Content.Rows.SelectMany(row => row).SelectMany(cell => cell.Blocks.Blanks()),
        Block.Box box => box.Content.Blanks(),
        _ => [],
    });
}

internal sealed class InlineConverter : JsonConverter<Inline>
{
    public override Inline Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("expected inline content");
        string? text = null;
        int? blank = null;
        var style = 0;
        var isBreak = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString();
            reader.Read();
            // An optional field may be null, which counts as missing.
            if (reader.TokenType == JsonTokenType.Null && name != "break") continue;
            switch (name)
            {
                case "text" when reader.TokenType == JsonTokenType.String: text = reader.GetString(); break;
                case "blank" when reader.TokenType == JsonTokenType.Number: blank = reader.GetInt32(); break;
                case "style" when reader.TokenType == JsonTokenType.Number: style = reader.GetInt32(); break;
                case "text" or "blank" or "style": throw new JsonException($"wrong type of {name}");
                case "break": isBreak = true; reader.Skip(); break;
                default: reader.Skip(); break;
            }
        }
        if (blank is { } number) return new Inline.Blank(number);
        if (text is not null) return new Inline.Text(text, (InlineStyle)style);
        return isBreak ? new Inline.LineBreak() : throw new JsonException("unknown inline content");
    }

    public override void Write(Utf8JsonWriter writer, Inline value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        switch (value)
        {
            case Inline.Text text:
                writer.WriteString("text", text.Value);
                if (text.Style != InlineStyle.None) writer.WriteNumber("style", (int)text.Style);
                break;
            case Inline.LineBreak: writer.WriteBoolean("break", true); break;
            case Inline.Blank blank: writer.WriteNumber("blank", blank.Number); break;
        }
        writer.WriteEndObject();
    }
}

internal sealed class BlockConverter : JsonConverter<Block>
{
    public override Block Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("expected a block");
        Block? block = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString();
            reader.Read();
            if (reader.TokenType == JsonTokenType.Null) continue;
            switch (name)
            {
                case "text": block = new Block.Text(Value<BlockText>(ref reader, options)); break;
                case "table": block = new Block.Table(Value<BlockTable>(ref reader, options)); break;
                case "box": block = new Block.Box(Value<IReadOnlyList<Block>>(ref reader, options)); break;
                default: reader.Skip(); break;
            }
        }
        return block ?? throw new JsonException("unknown block");
    }

    public override void Write(Utf8JsonWriter writer, Block value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        switch (value)
        {
            case Block.Text text: Write(writer, "text", text.Content, options); break;
            case Block.Table table: Write(writer, "table", table.Content, options); break;
            case Block.Box box: Write(writer, "box", box.Content, options); break;
        }
        writer.WriteEndObject();
    }

    private static T Value<T>(ref Utf8JsonReader reader, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize(ref reader, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)options.GetTypeInfo(typeof(T))) ?? throw new JsonException("empty block");

    private static void Write<T>(Utf8JsonWriter writer, string name, T content, JsonSerializerOptions options)
    {
        writer.WritePropertyName(name);
        JsonSerializer.Serialize(writer, content, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)options.GetTypeInfo(typeof(T)));
    }
}
