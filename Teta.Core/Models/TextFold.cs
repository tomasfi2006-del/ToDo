using System.Globalization;
using System.Text;

namespace Teta.Models;

/// <summary>Text compared the way people read it: "Loiça" finds "loica" and "Casa" clashes with "casá".</summary>
public static class TextFold
{
    /// <summary>Lower case and without accents.</summary>
    public static string Fold(string text)
    {
        if (Ascii.IsValid(text))
            return text.ToLowerInvariant();

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                folded.Append(char.ToLowerInvariant(c));
        return folded.ToString().Normalize(NormalizationForm.FormC);
    }
}
