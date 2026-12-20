using System.Globalization;
using System.Text;

namespace ScriptFoundry;

public static class ScriptLiteralHelpers
{
    public static string ToStringLiteral(string value)
    {
        var literal = new StringBuilder(value.Length + 2);
        literal.Append('"');
        for (var index = 0; index < value.Length; index++)
        {
            index = AppendCharacterAt(literal, value, index);
        }

        literal.Append('"');
        return literal.ToString();
    }

    private static int AppendCharacterAt(StringBuilder literal, string value, int index)
    {
        var character = value[index];
        var isSurrogate = CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.Surrogate;
        if (isSurrogate)
        {
            return AppendSurrogateAt(literal, value, index);
        }

        var replacement = ReplacementOf(character);
        if (replacement != null)
        {
            literal.Append(replacement);
        }
        else if (NeedsEscaping(CharUnicodeInfo.GetUnicodeCategory(character)))
        {
            literal.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
        }
        else
        {
            literal.Append(character);
        }

        return index;
    }

    private static int AppendSurrogateAt(StringBuilder literal, string value, int index)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(value, index);
        if (category == UnicodeCategory.Surrogate)
        {
            literal.Append("\\u").Append(((int)value[index]).ToString("x4", CultureInfo.InvariantCulture));
            return index;
        }

        if (NeedsEscaping(category))
        {
            literal.Append("\\U").Append(char.ConvertToUtf32(value, index).ToString("x8", CultureInfo.InvariantCulture));
            return index + 1;
        }

        literal.Append(value[index]);
        literal.Append(value[index + 1]);
        return index + 1;
    }

    private static string? ReplacementOf(char character)
    {
        switch (character)
        {
            case '\0':
                return "\\0";
            case '\a':
                return "\\a";
            case '\b':
                return "\\b";
            case '\f':
                return "\\f";
            case '\n':
                return "\\n";
            case '\r':
                return "\\r";
            case '\t':
                return "\\t";
            case '\v':
                return "\\v";
            case '\\':
                return "\\\\";
            case '"':
                return "\\\"";
            default:
                return null;
        }
    }

    private static bool NeedsEscaping(UnicodeCategory category)
    {
        switch (category)
        {
            case UnicodeCategory.Control:
            case UnicodeCategory.OtherNotAssigned:
            case UnicodeCategory.ParagraphSeparator:
            case UnicodeCategory.LineSeparator:
            case UnicodeCategory.Surrogate:
                return true;
            default:
                return false;
        }
    }
}
