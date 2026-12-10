using System.Text.RegularExpressions;
using e_commerce.Models.Entities.Enums;

namespace e_commerce.Infrastructure;

// Fixed choices shown in the product forms. Change a list here and every form follows.
public static class CatalogLists
{
    // Clothing
    public static readonly string[] ClothingSizes = { "XS", "S", "M", "L", "XL", "XXL" };
    public static readonly string[] Fits = { "Slim", "Regular", "Relaxed", "Oversized" };

    // Fragrance
    public static readonly string[] BottleSizes = { "30 ml", "50 ml", "75 ml", "100 ml", "150 ml" };
    public static readonly string[] FragranceFamilies =
        { "Floral", "Woody", "Amber (Oriental)", "Fresh", "Citrus", "Gourmand", "Aromatic", "Chypre", "Fougère", "Aquatic" };
    // A fragrance can belong to 1 to 3 families, saved as comma-separated text ("Woody, Floral"), like seasons
    public const int MaxFragranceFamilies = 3;
    public static readonly string[] Concentrations =
        { "Parfum", "Eau de Parfum", "Eau de Toilette", "Eau de Cologne", "Eau Fraîche" };
    public static readonly string[] Seasons = { "Spring", "Summer", "Autumn", "Winter" };

    // A product is "New" (badge on the card, "New in" filter) for this many days after it was created
    public const int NewForDays = 30;

    // "Bergamot, Pink pepper" -> ["Bergamot", "Pink pepper"]: notes and seasons are saved as comma-separated text
    public static IEnumerable<string> SplitList(string? text) =>
        (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // "6% viscose / 57% polyester / 37% cotton" -> ["Viscose", "Polyester", "Cotton"]: one fibre per item.
    // Fibres are separated by "/", "+" or "," (a comma between two digits, as in "57,5%", is a decimal comma);
    // a percentage before or after the fibre is removed. Each fibre appears once, with a capital first letter.
    public static IEnumerable<string> SplitMaterial(string? text) =>
        MaterialSeparator.Split(text ?? string.Empty)
            .Select(part => Percentage.Replace(part, " ").Trim())
            .Where(part => part.Length > 0)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..])
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static readonly Regex MaterialSeparator = new(@"\s*(?:/|\+|,(?!\d))\s*", RegexOptions.Compiled);
    private static readonly Regex Percentage = new(@"\d+(?:[.,]\d+)?\s*%", RegexOptions.Compiled);

    // "woody ,  Floral" -> "Woody, Floral": every family must be in FragranceFamilies (any case), 1 to 3 of them.
    // Throws ArgumentException (HTTP 400) with a clear message otherwise.
    public static string NormalizeFamilies(string? text)
    {
        var parts = SplitList(text).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (parts.Count == 0) throw new ArgumentException("Give at least one fragrance family.");
        if (parts.Count > MaxFragranceFamilies)
            throw new ArgumentException($"A fragrance can have at most {MaxFragranceFamilies} families.");
        var known = parts.Select(p => FragranceFamilies.FirstOrDefault(f => f.Equals(p, StringComparison.OrdinalIgnoreCase))).ToList();
        if (known.Any(k => k is null))
            throw new ArgumentException($"Unknown fragrance family: {string.Join(", ", parts.Where((p, i) => known[i] is null))}. "
                                        + $"Allowed: {string.Join(", ", FragranceFamilies)}.");
        return string.Join(", ", known);
    }

    // Natural order of sizes for display: XS, S, M, L, XL, XXL, then numbers (38, 40 / 30 ml, 50 ml), then the rest
    public static int SizeRank(string? size)
    {
        if (string.IsNullOrWhiteSpace(size)) return 10_000;
        var index = Array.FindIndex(ClothingSizes, s => s.Equals(size.Trim(), StringComparison.OrdinalIgnoreCase));
        if (index >= 0) return index;
        var digits = new string(size.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
        return decimal.TryParse(digits, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? 100 + (int)Math.Min(n, 9_000)
            : 9_500;
    }

    // How each product type is described in the forms
    public static string Label(ProductType type) => type switch
    {
        ProductType.Clothing => "Clothing",
        ProductType.Fragrance => "Fragrance",
        _ => "Other"
    };

    public static string Hint(ProductType type) => type switch
    {
        ProductType.Clothing => "Sizes × colours. Details: material and fit.",
        ProductType.Fragrance => "Bottle sizes, each with its own price if needed. Details: family, notes, concentration, season.",
        _ => "No sizes: one stock number (or a few colours). No extra details."
    };
}

// Prices are shown in Tunisian dinars, with 3 decimals: 49.900 TND
public static class Money
{
    public const string Currency = "TND";
    public static string Format(decimal amount) =>
        amount.ToString("#,##0.000", System.Globalization.CultureInfo.InvariantCulture) + " " + Currency;
}
