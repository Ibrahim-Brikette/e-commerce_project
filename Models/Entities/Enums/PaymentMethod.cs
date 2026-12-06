namespace e_commerce.Models.Entities.Enums
{
    // How the customer pays for an order, chosen when the order is placed.
    //   Cash   = paid on delivery; staff mark it Paid with PUT /api/orders/{id}/payment-status
    //   Stripe = paid by card on Stripe's payment page; only Stripe's signed webhook marks it Paid
    // Stored as a number: Cash = 0 (so orders placed before this existed become Cash), Stripe = 1.
    public enum PaymentMethod
    {
        Cash = 0,
        Stripe = 1
    }
}
