using System.Globalization;
using System.Text;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

/// <summary>
/// Turns the municipality's free-text names (districts, property types, waste types) into URL-friendly keys, so
/// users can type them without exact case, Polish characters or punctuation: lower case, diacritics removed (ł → l),
/// every run of anything that isn't a letter or digit (spaces, commas, hyphens, underscores) becomes one <c>_</c>,
/// trimmed. Names match when their keys are equal: whole names, never a part.
/// <c>"Wielkogabaryty, ZSEiE oraz odzież i tekstylia"</c> → <c>wielkogabaryty_zseie_oraz_odziez_i_tekstylia</c>,
/// <c>"nieruchomości zamieszkałe"</c> → <c>nieruchomosci_zamieszkale</c>.
/// </summary>
internal static class NameKey
{
    public static string Of(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var folded = FoldDiacritics(value).ToLowerInvariant();
        var sb = new StringBuilder(folded.Length);
        var pendingSeparator = false;
        foreach (var c in folded)
        {
            if (char.IsLetterOrDigit(c))
            {
                if (pendingSeparator && sb.Length > 0) sb.Append('_');
                sb.Append(c);
                pendingSeparator = false;
            }
            else
            {
                pendingSeparator = true;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Strips accents with Unicode decomposition (the framework's job: ą ć ę ń ó ś ź ż → a c e n o s z z) and maps
    /// ł/Ł, which Unicode does not decompose (the stroke is part of the letter, not a combining mark); keeps case.
    /// Needs ICU: the container uses the <c>-extra</c> Alpine image for it (in globalization-invariant mode
    /// decomposition does nothing; 1.4.0 shipped that way).
    /// </summary>
    public static string FoldDiacritics(string value)
    {
        var decomposed = value.Replace('ł', 'l').Replace('Ł', 'L').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
