using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.DTOs;

// Answer of POST /api/orders/{id}/pay: open CheckoutUrl in the browser to pay on Stripe's page
public record CheckoutSessionDto(Guid OrderId, string CheckoutUrl, DateTime ExpiresAt);

// Answer of the pages Stripe sends the browser back to
public record PaymentResultDto(Guid OrderId, OrderStatus Status, PaymentStatus PaymentStatus, string Message);
