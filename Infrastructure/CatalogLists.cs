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
    public static readonly string[] Concentrations =
        { "Parfum", "Eau de Parfum", "Eau de Toilette", "Eau de Cologne", "Eau Fraîche" };
    public static readonly string[] Seasons = { "Spring", "Summer", "Autumn", "Winter" };

    // A product is "New" (badge on the card, "New in" filter) for this many days after it was created
    public const int NewForDays = 30;

    // "Bergamot, Pink pepper" -> ["Bergamot", "Pink pepper"]: notes and seasons are saved as comma-separated text
    public static IEnumerable<string> SplitList(string? text) =>
        (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
