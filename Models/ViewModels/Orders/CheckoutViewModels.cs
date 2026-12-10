using System.ComponentModel.DataAnnotations;
using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using e_commerce.Services;

namespace e_commerce.Models.ViewModels.Orders;

// What the checkout form sends (field names start with "Form.")
public class CheckoutForm : IValidatableObject
{
    public const int NewAddress = 0;

    // A saved address id, or 0 = "a new address" typed below
    public int? AddressId { get; set; }

    // The new address (only checked when AddressId is 0)
    [Display(Name = "Street and number")] public string? Street { get; set; }
    [Display(Name = "City")] public string? City { get; set; }
    [Display(Name = "Postal code")] public string? PostalCode { get; set; }
    [Display(Name = "Country")] public string Country { get; set; } = "Tunisia";
    [Display(Name = "Use as my default address")] public bool SaveAsDefault { get; set; } = true;

    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    public bool UsesNewAddress => AddressId is null or NewAddress;

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!Enum.IsDefined(PaymentMethod))
            yield return new ValidationResult("Choose how you want to pay.", [nameof(PaymentMethod)]);

        if (!UsesNewAddress) yield break;

        if (string.IsNullOrWhiteSpace(Street))
            yield return new ValidationResult("Street and number are required for the delivery.", [nameof(Street)]);
        else if (Street.Trim().Length > 200)
            yield return new ValidationResult("Street is too long (200 characters max).", [nameof(Street)]);

        if (string.IsNullOrWhiteSpace(City))
            yield return new ValidationResult("City is required.", [nameof(City)]);
        else if (City.Trim().Length > 100)
            yield return new ValidationResult("City is too long (100 characters max).", [nameof(City)]);

        if (string.IsNullOrWhiteSpace(PostalCode))
            yield return new ValidationResult("Postal code is required.", [nameof(PostalCode)]);
        else if (!System.Text.RegularExpressions.Regex.IsMatch(PostalCode.Trim(), @"^[A-Za-z0-9][A-Za-z0-9 \-]{1,18}[A-Za-z0-9]$"))
            yield return new ValidationResult("Enter a valid postal code (e.g. 1002).", [nameof(PostalCode)]);

        if (!Countries.All.Any(c => c.Name == Country))
            yield return new ValidationResult("Choose a country from the list.", [nameof(Country)]);
    }
}

public class CheckoutViewModel
{
    public ShopCart Cart { get; set; } = new(new List<ShopCartLine>());
    public List<Adress> Addresses { get; set; } = new();
    public CheckoutForm Form { get; set; } = new();
    public bool CardAvailable { get; set; }
    public ChargeQuoteDto? CardQuote { get; set; }     // what a card payment costs in EUR
    public string? Phone { get; set; }                 // the courier calls this number
    public string? Email { get; set; }

    // Stock holds taken when the page opened (StockHoldService): per variant, reserved for me or blocked by someone else
    public Dictionary<Guid, CheckoutHold> Holds { get; set; } = new();
    public bool BlockedByOtherCustomer => Holds.Values.Any(h => !h.Reserved);
    public DateTime? ReservedUntil => Holds.Values.Where(h => h.Reserved).Select(h => h.MyUntil).Min();
}
