using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace e_commerce.Services.Email;

public interface IEmailService
{
    Task SendVerificationEmailAsync(string toEmail, string rawCode);
    Task SendPasswordResetEmailAsync(string toEmail, string rawCode);
    Task SendAccountRestoreEmailAsync(string toEmail, string rawCode, int expiresInMinutes, int lockoutMinutes);
}

public class SmtpEmailService : IEmailService
{
    private readonly EmailSettings _settings;

    public SmtpEmailService(IOptions<EmailSettings> settings)
    {
        _settings = settings.Value;
    }

    public Task SendVerificationEmailAsync(string toEmail, string rawCode)
    {
        var link = $"{_settings.FrontendBaseUrl}/Account/VerifyEmail?code={Uri.EscapeDataString(rawCode)}";
        var body = $"""
            <h2>Verify your email</h2>
            <p>Click the link below to activate your account (expires in 24 hours):</p>
            <p><a href="{link}">Verify Email</a></p>
            """;
        return SendAsync(toEmail, "Verify your account", body);
    }

    public Task SendPasswordResetEmailAsync(string toEmail, string rawCode)
    {
        var link = $"{_settings.FrontendBaseUrl}/Account/ResetPassword?code={Uri.EscapeDataString(rawCode)}";
        var body = $"""
            <h2>Reset your password</h2>
            <p>Click the link below to set a new password (expires in 15 minutes):</p>
            <p><a href="{link}">Reset Password</a></p>
            """;
        return SendAsync(toEmail, "Reset your password", body);
    }

    public Task SendAccountRestoreEmailAsync(string toEmail, string rawCode, int expiresInMinutes, int lockoutMinutes)
    {
        var link = $"{_settings.FrontendBaseUrl}/Account/RestoreAccount?code={Uri.EscapeDataString(rawCode)}";
        var body = $"""
            <h2>Account temporarily locked</h2>
            <p>We noticed several failed sign-in attempts on your account, so it has been locked for {lockoutMinutes} minutes.</p>
            <p>If this was you, use the link below within {expiresInMinutes} minutes to set a new password and unlock your account immediately.</p>
            <p><a href="{link}">Restore my account</a></p>
            <p>If it wasn't you, we recommend changing your password with this link. You can also simply wait for the lock to expire.</p>
            """;
        return SendAsync(toEmail, "Your account has been temporarily locked", body);
    }

    private async Task SendAsync(string toEmail, string subject, string htmlBody)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.SenderName, _settings.SenderEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        // Give up after 15 seconds instead of the default 2 minutes, so a blocked or slow
        // mail server can't keep a request (login, register...) waiting
        using var client = new SmtpClient { Timeout = 15000 };
        await client.ConnectAsync(_settings.SmtpHost, _settings.SmtpPort, SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(_settings.Username, _settings.Password);
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}