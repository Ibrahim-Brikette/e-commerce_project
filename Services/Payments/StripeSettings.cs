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

    // Currency Stripe charges in, as Stripe writes it (lower case ISO code). The shop's prices are in TND,
    // which Stripe Checkout does not take, so card payments are charged in this currency (EUR).
    public string Currency { get; set; } = "eur";

    // How many EUR (the Currency above) one TND is worth: 0.30 means 100 TND is charged 30.00 EUR.
    // Fixed by you, not live: change it in appsettings.json / user-secrets when the rate moves.
    // The rate used is saved on each Stripe payment page, so changing it never breaks a payment already started.
    public decimal TndToEurRate { get; set; } = 0.30m;

    // How long the Stripe payment page stays open. Stripe accepts 30 minutes to 24 hours.
    // When it expires unpaid, the order is cancelled and its stock goes back.
    public int SessionExpiryMinutes { get; set; } = 30;

    // Where Stripe sends the customer's browser after paying / after clicking "back".
    // {ORDER_ID} is replaced by the order id; {CHECKOUT_SESSION_ID} is filled in by Stripe.
    // A path starting with "/" is completed with the address of the site the customer is using
    // (e.g. https://localhost:7167), so the same setting works on your PC and once online.
    public string SuccessUrl { get; set; } = "/checkout/success?session_id={CHECKOUT_SESSION_ID}";
    public string CancelUrl { get; set; } = "/checkout/cancelled?orderId={ORDER_ID}";

    // Leave empty. Only for automated tests against a fake Stripe server (e.g. stripe-mock).
    public string? ApiBase { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);
}
