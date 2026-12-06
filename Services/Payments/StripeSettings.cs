namespace e_commerce.Services.Payments;

// "Stripe" section of the configuration. Put the two keys in user-secrets, never in appsettings.json:
//   dotnet user-secrets set "Stripe:SecretKey" "sk_test_..."
//   dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..."
public class StripeSettings
{
    // Secret API key from the Stripe Dashboard (test mode: starts with sk_test_)
    public string SecretKey { get; set; } = string.Empty;

    // Signing secret of the webhook (printed by "stripe listen", starts with whsec_)
    public string WebhookSecret { get; set; } = string.Empty;

    // Currency of the shop's prices, as Stripe writes it (lower case ISO code)
    public string Currency { get; set; } = "eur";

    // How long the Stripe payment page stays open. Stripe accepts 30 minutes to 24 hours.
    // When it expires unpaid, the order is cancelled and its stock goes back.
    public int SessionExpiryMinutes { get; set; } = 30;

    // Where Stripe sends the customer's browser after paying / after clicking "back".
    // {ORDER_ID} is replaced by the order id; {CHECKOUT_SESSION_ID} is filled in by Stripe.
    // For now they point to small API endpoints; the Razor checkout pages can replace them later.
    public string SuccessUrl { get; set; } =
        "https://localhost:7167/api/payments/stripe/return?session_id={CHECKOUT_SESSION_ID}";
    public string CancelUrl { get; set; } =
        "https://localhost:7167/api/payments/stripe/cancelled?orderId={ORDER_ID}";

    // Leave empty. Only for automated tests against a fake Stripe server (e.g. stripe-mock).
    public string? ApiBase { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);
}
