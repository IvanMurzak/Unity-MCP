/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Globalization;
using System.Text.Json;
using com.IvanMurzak.ReflectorNet.Json;

namespace com.IvanMurzak.Unity.MCP.Runtime.Utils
{
    // The shortest text that reads back as the same number: System.Text.Json writes 1.23456f as 1.23456001 on Unity's Mono and
    // IL2CPP runtimes, which have no shortest "R" format. Text and NaN are McpPlugin's converter's.

    internal sealed class ExactSingleJsonConverter : SingleJsonConverter
    {
        // McpPlugin's compares the text as a double: 3.4028235E+38, the shortest text of the largest float, is more than it.
        public override object? Read(ref Utf8JsonReader reader, System.Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.Number && reader.TryGetSingle(out var number) && !float.IsInfinity(number)
                ? IsMinusZero(ref reader, number) ? -0f : number : base.Read(ref reader, typeToConvert, options);

        // Mono's parser gives 0.
        internal static bool IsMinusZero(ref Utf8JsonReader reader, double number) =>
            number == 0 && !reader.HasValueSequence && reader.ValueSpan.Length > 0 && reader.ValueSpan[0] == (byte)'-';

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            var number = (float)value;
            if (float.IsNaN(number) || float.IsInfinity(number)) base.Write(writer, value, options);
            else writer.WriteRawValue(number == 0 && float.IsNegative(number) ? "-0" : Shortest(number)); // these runtimes write 0
        }

        private static string Shortest(float value)
        {
            for (int digits = System.Math.Abs(value) < 1.17549435E-38f ? 1 : 6; digits < 9; digits++) // fewer only below the normal floats
            {
                var text = value.ToString("G" + digits, CultureInfo.InvariantCulture);
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back.Equals(value)) return text;
            }
            return value.ToString("G9", CultureInfo.InvariantCulture);
        }
    }

    internal sealed class ExactDoubleJsonConverter : DoubleJsonConverter
    {
        public override object? Read(ref Utf8JsonReader reader, System.Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out var number) && ExactSingleJsonConverter.IsMinusZero(ref reader, number)
                ? -0.0 : base.Read(ref reader, typeToConvert, options);

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            var number = (double)value;
            if (double.IsNaN(number) || double.IsInfinity(number)) base.Write(writer, value, options);
            else writer.WriteRawValue(number == 0 && double.IsNegative(number) ? "-0" : Shortest(number));
        }

        private static string Shortest(double value)
        {
            for (int digits = System.Math.Abs(value) < 2.2250738585072014E-308 ? 1 : 15; digits < 17; digits++)
            {
                var text = value.ToString("G" + digits, CultureInfo.InvariantCulture);
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back.Equals(value)) return text;
            }
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
    }
}
