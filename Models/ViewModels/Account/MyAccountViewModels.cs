using System.ComponentModel.DataAnnotations;
using e_commerce.Infrastructure;
using e_commerce.Models.Entities;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace e_commerce.Models.ViewModels.Account;

// "My account" pages (/account/...): profile, password, addresses. Same rules as the register form.

public class ProfileForm : IValidatableObject
{
    [Required(ErrorMessage = "First name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "First name must be 2 to 50 characters.")]
    [RegularExpression(InputRules.Name, ErrorMessage = "First name can only contain letters, spaces, ' and -.")]
    [Display(Name = "First name")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Last name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Last name must be 2 to 50 characters.")]
    [RegularExpression(InputRules.Name, ErrorMessage = "Last name can only contain letters, spaces, ' and -.")]
    [Display(Name = "Last name")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Choose a country.")]
    [Display(Name = "Country code")]
    public string PhoneCountry { get; set; } = Countries.DefaultCode;

    [Required(ErrorMessage = "Phone number is required.")]
    [RegularExpression(InputRules.NationalPhone, ErrorMessage = "Enter 6 to 12 digits, without the country code.")]
    [Display(Name = "Phone number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [ValidateNever]
    public string FullPhoneNumber =>
        $"+{Countries.Find(PhoneCountry)?.DialCode}{new string((PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray())}";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var country = Countries.Find(PhoneCountry);
        if (country is null)
        {
            yield return new ValidationResult("Choose a country from the list.", [nameof(PhoneCountry)]);
            yield break;
        }
        var digits = PhoneNumber?.Count(char.IsDigit) ?? 0;
        if (digits > 0 && country.DialCode.Length + digits > 15)
            yield return new ValidationResult("This number is too long for the chosen country.", [nameof(PhoneNumber)]);
    }
}

public class PasswordForm
{
    [Required(ErrorMessage = "Enter your current password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a new password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [RegularExpression(InputRules.Password, ErrorMessage = InputRules.PasswordHelp)]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm the new password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "The two passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ProfilePageViewModel
{
    public string? Email { get; set; }
    public bool EmailConfirmed { get; set; }
    public string? UserName { get; set; }
    public ProfileForm Profile { get; set; } = new();
    public PasswordForm Password { get; set; } = new();
}

public class AddressForm
{
    public int? Id { get; set; }   // null = new address

    [Required(ErrorMessage = "Street and number are required.")]
    [StringLength(200, ErrorMessage = "Street is too long (200 characters max).")]
    [Display(Name = "Street and number")]
    public string? Street { get; set; }

    [Required(ErrorMessage = "City is required.")]
    [StringLength(100, ErrorMessage = "City is too long (100 characters max).")]
    [Display(Name = "City")]
    public string? City { get; set; }

    [Required(ErrorMessage = "Postal code is required.")]
    [RegularExpression(@"^[A-Za-z0-9][A-Za-z0-9 \-]{1,18}[A-Za-z0-9]$", ErrorMessage = "Enter a valid postal code (e.g. 1002).")]
    [Display(Name = "Postal code")]
    public string? PostalCode { get; set; }

    [Required(ErrorMessage = "Choose a country.")]
    [Display(Name = "Country")]
    public string Country { get; set; } = "Tunisia";

    [Display(Name = "Use as my default address")]
    public bool IsDefault { get; set; }

    public static AddressForm From(Adress a) => new()
    {
        Id = a.Id, Street = a.Street, City = a.City, PostalCode = a.PostalCode, Country = a.Country, IsDefault = a.IsDefault
    };

    public Adress ToEntity() => new()
    {
        Street = Street?.Trim(), City = City!.Trim(), PostalCode = PostalCode!.Trim(), Country = Country, IsDefault = IsDefault
    };
}
