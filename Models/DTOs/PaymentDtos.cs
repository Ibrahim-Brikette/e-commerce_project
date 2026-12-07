using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.DTOs;

// Answer of POST /api/orders/{id}/pay: open CheckoutUrl in the browser to pay on Stripe's page
public record CheckoutSessionDto(Guid OrderId, string CheckoutUrl, DateTime ExpiresAt,
    decimal? AmountCharged = null, string? Currency = null);   // what Stripe will charge, e.g. 36.00 "eur"

// What a card payment will cost in Stripe's currency: prices are in TND, Stripe charges EUR at a fixed rate
public record ChargeQuoteDto(decimal Amount, string Currency, decimal Rate);

// Answer of the pages Stripe sends the browser back to
public record PaymentResultDto(Guid OrderId, OrderStatus Status, PaymentStatus PaymentStatus, string Message);
