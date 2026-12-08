using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal static class SqliteValueConverter
{
    public static string FormatGuid(Guid value) => value.ToString("D");

    public static object FormatNullableGuid(Guid? value) =>
        value.HasValue ? FormatGuid(value.Value) : DBNull.Value;

    public static Guid ParseGuid(string value) => Guid.ParseExact(value, "D");

    public static Guid? GetNullableGuid(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ParseGuid(reader.GetString(ordinal));

    public static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    public static object FormatNullableTimestamp(DateTimeOffset? value) =>
        value.HasValue ? FormatTimestamp(value.Value) : DBNull.Value;

    public static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    public static DateTimeOffset? GetNullableTimestamp(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ParseTimestamp(reader.GetString(ordinal));

    public static string? GetNullableString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    public static int? GetNullableInt32(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);

    public static double? GetNullableDouble(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetDouble(ordinal);

    public static object ToDbValue(object? value) => value ?? DBNull.Value;

    public static string SerializeStringList(IReadOnlyList<string> values) =>
        JsonSerializer.Serialize(values);

    public static IReadOnlyList<string> DeserializeStringList(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        List<string>? parsed = JsonSerializer.Deserialize<List<string>>(json);
        return parsed ?? [];
    }

    public static byte[] EncodeEmbedding(float[] embedding)
    {
        byte[] bytes = new byte[embedding.Length * sizeof(float)];
        for (int i = 0; i < embedding.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float), sizeof(float)), embedding[i]);
        }

        return bytes;
    }

    public static float[] DecodeEmbedding(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length % sizeof(float) != 0)
        {
            return [];
        }

        int count = bytes.Length / sizeof(float);
        float[] vector = new float[count];
        for (int i = 0; i < count; i++)
        {
            vector[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * sizeof(float), sizeof(float)));
        }

        return vector;
    }
}
