using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GenerationGame.Text
{
    /// <summary>
    /// printf as the tables are written: "%s", "%d", "%.1f", "%-5s", and in English "%2$s" to change the order. A format is only
    /// known at run time (it comes from a table), so this reads it itself. Culture-free: numbers always look the same.
    /// </summary>
    static class Printf
    {
        /// <summary>One conversion of a format: "%-5.1f" or "%2$s".</summary>
        public struct Spec
        {
            /// <summary>The argument it names (%2$s is 1); -1 for the next in order.</summary>
            public int Position;
            public string Flags;
            public char Conversion;
            public int Start;
            public int End;
        }

        const string Conversions = "sdiuxXcfeEgG";

        /// <summary>The conversions of a format in order; "%%" is none, nor is a "%" that starts no conversion ("100%").</summary>
        public static List<Spec> Specs(string format)
        {
            var specs = new List<Spec>();
            for (int i = 0; i < format.Length; ++i)
            {
                if (format[i] != '%')
                    continue;
                if (i + 1 < format.Length && format[i + 1] == '%')
                {
                    ++i;
                    continue;
                }
                var spec = new Spec { Position = -1, Start = i };
                int at = i + 1, number = 0, digits = 0;
                while (at < format.Length && char.IsDigit(format[at]))
                {
                    number = number * 10 + (format[at++] - '0');
                    ++digits;
                }
                if (digits > 0 && at < format.Length && format[at] == '$')
                {
                    spec.Position = number - 1;
                    ++at;
                }
                else
                    at -= digits;
                var flags = new StringBuilder();
                while (at < format.Length && "-+#0123456789.".IndexOf(format[at]) >= 0)
                    flags.Append(format[at++]);
                // The length marks say nothing here: every number goes through as 64 bits or a double.
                while (at < format.Length && "hlzjt".IndexOf(format[at]) >= 0)
                    ++at;
                if (at >= format.Length || Conversions.IndexOf(format[at]) < 0)
                    continue;
                spec.Flags = flags.ToString();
                spec.Conversion = format[at];
                spec.End = at + 1;
                specs.Add(spec);
                i = at;
            }
            return specs;
        }

        /// <summary>What the arguments of a format are by position: 's' words, 'd' a whole number, 'f' a real one.</summary>
        public static string Signature(string format)
        {
            var kinds = new List<char>();
            int next = 0;
            foreach (var spec in Specs(format))
            {
                int at = spec.Position >= 0 ? spec.Position : next++;
                while (kinds.Count <= at)
                    kinds.Add('\0');
                kinds[at] = "feEgG".IndexOf(spec.Conversion) >= 0 ? 'f' : "diuxXc".IndexOf(spec.Conversion) >= 0 ? 'd' : 's';
            }
            var output = new StringBuilder();
            foreach (char kind in kinds)
                output.Append(kind == '\0' ? '?' : kind);
            return output.ToString();
        }

        struct Flags
        {
            public bool Left, Plus, Space, Alternate, Zero;
            public int Width;
            public int Precision; // -1: none

            public static Flags Read(string text)
            {
                var flags = new Flags { Precision = -1 };
                int i = 0;
                for (; i < text.Length && "-+ #0".IndexOf(text[i]) >= 0; ++i)
                    switch (text[i])
                    {
                        case '-': flags.Left = true; break;
                        case '+': flags.Plus = true; break;
                        case ' ': flags.Space = true; break;
                        case '#': flags.Alternate = true; break;
                        case '0': flags.Zero = true; break;
                    }
                for (; i < text.Length && char.IsDigit(text[i]); ++i)
                    flags.Width = flags.Width * 10 + (text[i] - '0');
                if (i < text.Length && text[i] == '.')
                {
                    flags.Precision = 0;
                    for (++i; i < text.Length && char.IsDigit(text[i]); ++i)
                        flags.Precision = flags.Precision * 10 + (text[i] - '0');
                }
                return flags;
            }
        }

        static string Pad(string body, Flags flags, bool numeric)
        {
            if (body.Length >= flags.Width)
                return body;
            if (flags.Left)
                return body.PadRight(flags.Width);
            if (numeric && flags.Zero)
            {
                int sign = body.Length > 0 && (body[0] == '-' || body[0] == '+' || body[0] == ' ') ? 1 : 0;
                if (body.Length > sign + 1 && body[sign] == '0' && (body[sign + 1] == 'x' || body[sign + 1] == 'X'))
                    sign += 2;
                return body.Substring(0, sign) + new string('0', flags.Width - body.Length) + body.Substring(sign);
            }
            return body.PadLeft(flags.Width);
        }

        static string Signed(string digits, bool negative, Flags flags) =>
            (negative ? "-" : flags.Plus ? "+" : flags.Space ? " " : "") + digits;

        public static string Words(string words, string flagText)
        {
            var flags = Flags.Read(flagText);
            if (flags.Precision >= 0 && words.Length > flags.Precision)
                words = words.Substring(0, flags.Precision);
            return Pad(words, flags, false);
        }

        public static string Whole(long value, string flagText, char conversion)
        {
            var flags = Flags.Read(flagText);
            string digits;
            bool negative = false;
            if (conversion == 'x' || conversion == 'X')
            {
                digits = ((ulong)value).ToString(conversion == 'x' ? "x" : "X", CultureInfo.InvariantCulture);
                if (flags.Alternate && value != 0)
                    digits = (conversion == 'x' ? "0x" : "0X") + digits;
            }
            else if (conversion == 'u')
                digits = ((ulong)value).ToString(CultureInfo.InvariantCulture);
            else
            {
                negative = value < 0;
                digits = negative ? (value == long.MinValue ? "9223372036854775808" : (-value).ToString(CultureInfo.InvariantCulture))
                    : value.ToString(CultureInfo.InvariantCulture);
            }
            if (flags.Precision >= 0)
            {
                digits = digits.PadLeft(flags.Precision, '0');
                flags.Zero = false;
            }
            return Pad(Signed(digits, negative, flags), flags, true);
        }

        public static string Real(double value, string flagText, char conversion)
        {
            var flags = Flags.Read(flagText);
            int precision = flags.Precision >= 0 ? flags.Precision : 6;
            bool negative = value < 0 || (value == 0 && double.IsNegative(value));
            double magnitude = Math.Abs(value);
            string digits;
            if (double.IsNaN(value))
            {
                digits = char.IsUpper(conversion) ? "NAN" : "nan";
                negative = false;
            }
            else if (double.IsInfinity(value))
                digits = char.IsUpper(conversion) ? "INF" : "inf";
            else
                switch (conversion)
                {
                    case 'f':
                        digits = Fixed(magnitude, precision, flags.Alternate);
                        break;
                    case 'e':
                    case 'E':
                        digits = Exponent(magnitude, precision, conversion, flags.Alternate);
                        break;
                    default:
                        digits = General(magnitude, precision, conversion == 'G' ? 'E' : 'e', flags.Alternate);
                        break;
                }
            return Pad(Signed(digits, negative, flags), flags, !double.IsNaN(value) && !double.IsInfinity(value));
        }

        static string Fixed(double magnitude, int precision, bool alternate)
        {
            string text = ExactFixed(magnitude, precision);
            return precision == 0 && alternate ? text + "." : text;
        }

        /// <summary>
        /// A non-negative finite double with this many decimals, rounded from its exact binary value, an exact half to even: what C's
        /// printf and Python's '%.*f' give (10.25 to one decimal is "10.2"). Worked out here, not by the runtime's ToString("F"), whose
        /// tie rule differs between .NET and Unity's Mono; story texts must read the same everywhere.
        /// </summary>
        public static string ExactFixed(double value, int precision)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return value.ToString(CultureInfo.InvariantCulture);
            precision = Math.Max(0, Math.Min(precision, 340));
            long bits = BitConverter.DoubleToInt64Bits(Math.Abs(value));
            int rawExponent = (int)((bits >> 52) & 0x7FF);
            long fraction = bits & 0xFFFFFFFFFFFFFL;
            // value = mantissa * 2^exponent exactly.
            System.Numerics.BigInteger mantissa = rawExponent == 0 ? fraction : fraction | (1L << 52);
            int exponent = (rawExponent == 0 ? 1 : rawExponent) - 1075;
            var scaled = mantissa * System.Numerics.BigInteger.Pow(10, precision);
            System.Numerics.BigInteger units;
            if (exponent >= 0)
                units = scaled << exponent;
            else
            {
                units = scaled >> -exponent;
                var rest = scaled - (units << -exponent);
                var half = System.Numerics.BigInteger.One << (-exponent - 1);
                int compare = rest.CompareTo(half);
                if (compare > 0 || (compare == 0 && !units.IsEven))
                    units += 1;
            }
            string digits = units.ToString(CultureInfo.InvariantCulture).PadLeft(precision + 1, '0');
            return precision == 0 ? digits : digits.Substring(0, digits.Length - precision) + "." + digits.Substring(digits.Length - precision);
        }

        static string Exponent(double magnitude, int precision, char letter, bool alternate)
        {
            int exponent = magnitude == 0 ? 0 : (int)Math.Floor(Math.Log10(magnitude));
            double mantissa = magnitude == 0 ? 0 : magnitude / Math.Pow(10, exponent);
            // Rounding may carry the mantissa to 10.
            string head = mantissa.ToString("F" + precision, CultureInfo.InvariantCulture);
            if (head.StartsWith("10", StringComparison.Ordinal))
            {
                ++exponent;
                mantissa /= 10;
                head = mantissa.ToString("F" + precision, CultureInfo.InvariantCulture);
            }
            if (precision == 0 && alternate)
                head += ".";
            return head + letter + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
        }

        static string General(double magnitude, int precision, char letter, bool alternate)
        {
            if (precision == 0)
                precision = 1;
            int exponent;
            if (magnitude == 0)
                exponent = 0;
            else
            {
                // The exponent the %e form would have, after rounding to the precision.
                string e = Exponent(magnitude, precision - 1, 'e', false);
                exponent = int.Parse(e.Substring(e.IndexOf('e') + 1), CultureInfo.InvariantCulture);
            }
            string text = precision > exponent && exponent >= -4
                ? Fixed(magnitude, precision - 1 - exponent, alternate)
                : Exponent(magnitude, precision - 1, letter, alternate);
            if (alternate)
                return text;
            // Trailing zeros go, and a point with nothing after it.
            int mark = text.IndexOf(letter);
            string mantissa = mark >= 0 ? text.Substring(0, mark) : text, tail = mark >= 0 ? text.Substring(mark) : "";
            if (mantissa.IndexOf('.') >= 0)
                mantissa = mantissa.TrimEnd('0').TrimEnd('.');
            return mantissa + tail;
        }

        /// <summary>A real number as the engine writes one plainly: the shortest exact form, and "1.0" rather than "1".</summary>
        public static string Plain(double value)
        {
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            return text.IndexOfAny(new[] { '.', 'E', 'N', 'I' }) >= 0 ? text : text + ".0";
        }
    }
}
