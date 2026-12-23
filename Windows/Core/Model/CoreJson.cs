using System.Text.Json;
using System.Text.Json.Serialization;
using IELTSExpert.Core.Source;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Model;

/// <summary>
/// Reading and writing of JSON. A missing field or an unexpected null is an error, as in the Swift code: a question that lost its answers must not look like one without answers.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    // The "type" of a question group isn't its first field.
    AllowOutOfOrderMetadataProperties = true)]
[JsonSerializable(typeof(PackManifest))]
[JsonSerializable(typeof(Catalog))]
[JsonSerializable(typeof(ExamUnit))]
[JsonSerializable(typeof(Transcript))]
[JsonSerializable(typeof(WritingTask))]
[JsonSerializable(typeof(SpellingSet))]
[JsonSerializable(typeof(RecallDocument))]
[JsonSerializable(typeof(PackRelease))]
[JsonSerializable(typeof(AppRelease))]
[JsonSerializable(typeof(BlockText))]
[JsonSerializable(typeof(BlockTable))]
[JsonSerializable(typeof(IReadOnlyList<Block>))]
[JsonSerializable(typeof(Dictionary<int, string>))]
[JsonSerializable(typeof(List<int>))]
[JsonSerializable(typeof(List<string>))]
public sealed partial class CoreJson : JsonSerializerContext
{
    /// <summary>Reads a value, or returns null when the data doesn't have the expected form.</summary>
    public static T? Read<T>(ReadOnlySpan<byte> json) where T : class
    {
        try { return JsonSerializer.Deserialize(json, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)Default.GetTypeInfo(typeof(T))!); }
        // A missing type of a question group is reported as "not supported", and numbers in the wrong format as the other two.
        catch (Exception error) when (error is JsonException or NotSupportedException or FormatException or InvalidOperationException) { return null; }
    }

    public static byte[] Write<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)Default.GetTypeInfo(typeof(T))!);
}

/// <summary>Enumerations are written like in Swift: singleChoice.</summary>
public sealed class CamelCaseEnumConverter<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) where T : struct, Enum;
