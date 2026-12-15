using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>Точная сумма десятичных весов, в том числе за пределами диапазона decimal.</summary>
[JsonConverter(typeof(GraphWeightJsonConverter))]
public readonly record struct GraphWeight(BigInteger Units) : IComparable<GraphWeight>
{
    private const int Scale = 28;
    private static readonly BigInteger Factor = BigInteger.Pow(10, Scale);

    public static implicit operator GraphWeight(decimal value)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);
        int scale = (bits[3] >> 16) & 0xFF;
        BigInteger units = ((BigInteger)(uint)bits[2] << 64)
            | ((BigInteger)(uint)bits[1] << 32)
            | (uint)bits[0];
        units *= BigInteger.Pow(10, Scale - scale);
        return new(bits[3] < 0 ? -units : units);
    }

    public static GraphWeight operator +(GraphWeight left, GraphWeight right) => new(left.Units + right.Units);
    public int CompareTo(GraphWeight other) => Units.CompareTo(other.Units);

    public override string ToString()
    {
        var whole = BigInteger.DivRem(BigInteger.Abs(Units), Factor, out var fraction);
        string sign = Units.Sign < 0 ? "-" : "";
        string digits = whole.ToString(CultureInfo.InvariantCulture);
        return fraction.IsZero
            ? sign + digits
            : sign + digits + "." + fraction.ToString("D28", CultureInfo.InvariantCulture).TrimEnd('0');
    }

    internal static GraphWeight ParseJsonNumber(string number)
    {
        int exponentAt = number.AsSpan().IndexOfAny('e', 'E');
        string mantissa = exponentAt < 0 ? number : number[..exponentAt];
        int exponent = 0;
        if (exponentAt >= 0 &&
            (!int.TryParse(number.AsSpan(exponentAt + 1), NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out exponent) || exponent is < -100 or > 100))
            throw new JsonException("Недопустимый показатель степени веса остова.");

        int separator = mantissa.IndexOf('.');
        int fractionLength = separator < 0 ? 0 : mantissa.Length - separator - 1;
        string digits = separator < 0 ? mantissa : mantissa.Remove(separator, 1);
        if (digits.Length > 120 || !BigInteger.TryParse(digits, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var units))
            throw new JsonException("Недопустимый вес остова.");

        int shift = Scale + exponent - fractionLength;
        if (shift >= 0)
            return new(units * BigInteger.Pow(10, shift));
        units = BigInteger.DivRem(units, BigInteger.Pow(10, -shift), out var remainder);
        if (!remainder.IsZero)
            throw new JsonException("Вес остова нельзя представить с точностью весов рёбер.");
        return new(units);
    }
}

public sealed class GraphWeightJsonConverter : JsonConverter<GraphWeight>
{
    public override GraphWeight Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number)
            throw new JsonException("Вес остова должен быть числом.");
        using var number = JsonDocument.ParseValue(ref reader);
        return GraphWeight.ParseJsonNumber(number.RootElement.GetRawText());
    }

    public override void Write(Utf8JsonWriter writer, GraphWeight value, JsonSerializerOptions options) =>
        writer.WriteRawValue(value.ToString());
}
