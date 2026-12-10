using System.ComponentModel.DataAnnotations;
using e_commerce.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace e_commerce.Models.ViewModels.Account;

// Input rules ("contrôle de saisie") for the account pages.
// Each rule is checked twice: in the browser (jQuery Validation, instant message under the field)
// and on the server (ModelState), because browser checks can be switched off.
// The regular expressions are written so they work the same in C# and in JavaScript.
public static class InputRules
{
    // Letters (with accents), spaces, apostrophes and hyphens; must start with a letter
    public const string Name = @"^[A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ '\-]*$";
    // Letters, digits, dot, underscore, hyphen (a subset of what Identity accepts)
    public const string UserName = @"^[A-Za-z0-9._\-]+$";
    // The number without the country code: 6 to 12 digits, spaces allowed between them (e.g. 20 123 456)
    public const string NationalPhone = @"^[0-9](?:[ ]?[0-9]){5,11}$";
    // Same rules as ASP.NET Identity: lower case, upper case, digit, symbol
    public const string Password = @"^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9])(?=.*[^A-Za-z0-9]).+$";

    public const string PasswordHelp = "At least 8 characters, with an upper-case letter, a lower-case letter, a number and a symbol.";
}

// A checkbox that must be ticked. Checked on the server (IsValid) and in the browser
// (data-val-mustbetrue, wired to jQuery Validation in wwwroot/js/site.js).
public class MustBeTrueAttribute : ValidationAttribute, IClientModelValidator
{
    public override bool IsValid(object? value) => value is true;

    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes["data-val"] = "true";
        context.Attributes["data-val-mustbetrue"] = FormatErrorMessage(context.ModelMetadata.GetDisplayName());
    }
}

public class LoginViewModel
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email is too long.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, ErrorMessage = "Password is too long.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }

    // Set by the controller when the account is not verified yet: shows a "resend the link" shortcut
    public bool ShowResendLink { get; set; }

    // Set by the controller when the account is locked (HTTP 423): the message and the unlock time,
    // so the page can count down ("Try again in 4:12") and keep the button off until then
    public string? LockMessage { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}

public class RegisterViewModel : IValidatableObject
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

    [Required(ErrorMessage = "Username is required.")]
    [StringLength(30, MinimumLength = 3, ErrorMessage = "Username must be 3 to 30 characters.")]
    [RegularExpression(InputRules.UserName, ErrorMessage = "Username can only contain letters, numbers, '.', '_' and '-'.")]
    [Display(Name = "Username")]
    public string UserName { get; set; } = string.Empty;

    // Country of the phone number, chosen in the drop-down (ISO code, e.g. "TN"); Tunisia by default
    [Required(ErrorMessage = "Choose a country.")]
    [Display(Name = "Country code")]
    public string PhoneCountry { get; set; } = Countries.DefaultCode;

    // The number without the country code, e.g. "20 123 456"
    [Required(ErrorMessage = "Phone number is required.")]
    [RegularExpression(InputRules.NationalPhone, ErrorMessage = "Enter 6 to 12 digits, without the country code.")]
    [Display(Name = "Phone number")]
    public string PhoneNumber { get; set; } = string.Empty;

    // What is saved: "+" + country code + digits, e.g. "+21620123456".
    // [ValidateNever]: validation must not read it; PhoneNumber is null when the field was sent empty.
    [ValidateNever]
    public string FullPhoneNumber =>
        $"+{Countries.Find(PhoneCountry)?.DialCode}{new string((PhoneNumber ?? string.Empty).Where(char.IsDigit).ToArray())}";

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email is too long.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [RegularExpression(InputRules.Password, ErrorMessage = InputRules.PasswordHelp)]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [Compare(nameof(Password), ErrorMessage = "The two passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [MustBeTrue(ErrorMessage = "You must accept the terms to create an account.")]
    [Display(Name = "I accept the terms of use and the privacy policy")]
    public bool AcceptTerms { get; set; }

    // Server-only checks (run after the attributes above): the country must be in the list,
    // and the whole number must fit the international limit of 15 digits.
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

// Resend verification link and Forgot password: only an email
public class EmailOnlyViewModel
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email is too long.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;
}

// The page behind the link in the verification email
public class VerifyEmailViewModel
{
    [Required(ErrorMessage = "The verification link is incomplete.")]
    public string Code { get; set; } = string.Empty;
}

// Reset password (link from "forgot password") and restore account (link after repeated lockouts)
public class NewPasswordViewModel
{
    [Required(ErrorMessage = "The link is incomplete.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [RegularExpression(InputRules.Password, ErrorMessage = InputRules.PasswordHelp)]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your new password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "The two passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

// One page for every "message" screen: check your email, done, link expired, access denied...
public class ResultViewModel
{
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public ResultKind Kind { get; set; } = ResultKind.Info;
    public string? PrimaryText { get; set; }
    public string? PrimaryUrl { get; set; }
    public string? SecondaryText { get; set; }
    public string? SecondaryUrl { get; set; }
}

public enum ResultKind { Info, Success, Error, Email }
