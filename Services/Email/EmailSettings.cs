namespace e_commerce.Services.Email;

public class EmailSettings
{
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public string SenderName { get; set; } = "E-Commerce Store";
    public string SenderEmail { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    // The address of THIS app (the hybrid MVC site): email links open its /Account pages
    public string FrontendBaseUrl { get; set; } = "https://localhost:7167";
}