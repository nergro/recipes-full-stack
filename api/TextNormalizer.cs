using System.Globalization;
using System.Text;

namespace Recipes.Api;

public static class TextNormalizer
{
    public static string ForSearch(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return string.Empty;
        }

        var chars = s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        var normalized = string.Concat(chars).ToLowerInvariant();


        return normalized;
    }
}