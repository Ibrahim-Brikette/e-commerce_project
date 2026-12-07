using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace e_commerce.Infrastructure;

// "Rose & Oud Intense" -> "rose-oud-intense", used in product URLs: /product/{id}/rose-oud-intense
// (only for readability: the page is found by the id, so a changed name never breaks a link)
public static class Slug
{
    public static string For(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "product";
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        var dash = false;
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue; // é -> e
            if (char.IsLetterOrDigit(c) && c < 128) { sb.Append(char.ToLowerInvariant(c)); dash = false; }
            else if (!dash && sb.Length > 0) { sb.Append('-'); dash = true; }
        }
        var slug = sb.ToString().Trim('-');
        return slug.Length == 0 ? "product" : slug.Length > 80 ? slug[..80].Trim('-') : slug;
    }
}

// The short message at the top of the shop pages after an action ("Added to cart", errors...).
// Kept in TempData, so it survives the redirect after a form.
public static class SiteFlash
{
    private const string TextKey = "SiteFlash";
    private const string KindKey = "SiteFlashKind";
    private const string LinkKey = "SiteFlashLink";
    private const string LinkTextKey = "SiteFlashLinkText";

    public static void Success(ITempDataDictionary temp, string text, string? link = null, string? linkText = null) =>
        Set(temp, "success", text, link, linkText);

    public static void Error(ITempDataDictionary temp, string text) => Set(temp, "error", text, null, null);

    private static void Set(ITempDataDictionary temp, string kind, string text, string? link, string? linkText)
    {
        temp[TextKey] = text;
        temp[KindKey] = kind;
        temp[LinkKey] = link;
        temp[LinkTextKey] = linkText;
    }

    public static (string Text, string Kind, string? Link, string? LinkText)? Read(ITempDataDictionary temp) =>
        temp[TextKey] is string text
            ? (text, temp[KindKey] as string ?? "success", temp[LinkKey] as string, temp[LinkTextKey] as string)
            : null;
}
