using System.Globalization;
using System.Text;

namespace KitapCell.Domain;

/// <summary>
/// Arama için metni sadeleştirir: Türkçe kurallarıyla küçük harf, sonra aksanlar ve Türkçe harfler
/// Latin karşılığına (ı→i, ş→s, ğ→g, ü→u, ö→o, ç→c). Böylece "kurk" → "Kürk", "INCE" → "İnce" bulunur.
/// </summary>
public static class TextFold
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var lower = text.ToLower(Turkish).Replace('ı', 'i');
        var decomposed = lower.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastSpace = true;
        foreach (var ch in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                lastSpace = false;
            }
            else if (!lastSpace)
            {
                sb.Append(' ');
                lastSpace = true;
            }
        }
        return sb.ToString().Trim().Normalize(NormalizationForm.FormC);
    }
}
