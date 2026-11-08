namespace KitapCell.Application.Catalog;

/// <summary>ISBN-10 / ISBN-13 doğrulama ve ISBN-13'e çevirme.</summary>
public static class Isbn
{
    /// <summary>Tire ve boşlukları atar; geçerliyse ISBN-13 döner, değilse null.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var s = new string(input.Where(c => char.IsDigit(c) || c is 'X' or 'x').ToArray()).ToUpperInvariant();
        return s.Length switch
        {
            13 when IsValid13(s) => s,
            10 when IsValid10(s) => To13(s),
            _ => null
        };
    }

    public static bool IsValid13(string s)
    {
        if (s.Length != 13 || !s.All(char.IsDigit)) return false;
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (s[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return (10 - sum % 10) % 10 == s[12] - '0';
    }

    public static bool IsValid10(string s)
    {
        if (s.Length != 10 || !s[..9].All(char.IsDigit)) return false;
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (s[i] - '0') * (10 - i);
        var check = s[9] == 'X' ? 10 : char.IsDigit(s[9]) ? s[9] - '0' : -1;
        return check >= 0 && (sum + check) % 11 == 0;
    }

    public static string To13(string isbn10)
    {
        var core = "978" + isbn10[..9];
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (core[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return core + (10 - sum % 10) % 10;
    }
}
