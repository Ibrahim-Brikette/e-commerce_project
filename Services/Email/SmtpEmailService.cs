using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace e_commerce.Services.Email;

public interface IEmailService
{
    Task SendVerificationEmailAsync(string toEmail, string rawCode);
    Task SendPasswordResetEmailAsync(string toEmail, string rawCode);
    Task SendAccountRestoreEmailAsync(string toEmail, string rawCode, int expiresInMinutes, bool isFinalWarning);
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
        var link = $"{_settings.FrontendBaseUrl}/verify-email?code={Uri.EscapeDataString(rawCode)}";
        var body = $"""
            <h2>Verify your email</h2>
            <p>Click the link below to activate your account (expires in 24 hours):</p>
            <p><a href="{link}">Verify Email</a></p>
            """;
        return SendAsync(toEmail, "Verify your account", body);
    }

    public Task SendPasswordResetEmailAsync(string toEmail, string rawCode)
    {
        var link = $"{_settings.FrontendBaseUrl}/reset-password?code={Uri.EscapeDataString(rawCode)}";
        var body = $"""
            <h2>Reset your password</h2>
            <p>Click the link below to set a new password (expires in 15 minutes):</p>
            <p><a href="{link}">Reset Password</a></p>
            """;
        return SendAsync(toEmail, "Reset your password", body);
    }

    public Task SendAccountRestoreEmailAsync(string toEmail, string rawCode, int expiresInMinutes, bool isFinalWarning)
    {
        var link = $"{_settings.FrontendBaseUrl}/restore-account?code={Uri.EscapeDataString(rawCode)}";
        var warning = isFinalWarning
            ? "<strong>Final warning:</strong> If you do not restore your account within 20 minutes, it will be permanently blocked."
            : $"Your account is temporarily locked for 30 minutes. Use this link within {expiresInMinutes} minutes to reset your password and unlock it immediately.";

        var body = $"""
            <h2>Account Security Lockout</h2>
            <p>{warning}</p>
            <p><a href="{link}">Restore Account (Expires in {expiresInMinutes} min)</a></p>
            """;
        return SendAsync(toEmail, "Action required: Restore your account", body);
    }

    private async Task SendAsync(string toEmail, string subject, string htmlBody)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.SenderName, _settings.SenderEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(_settings.SmtpHost, _settings.SmtpPort, SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(_settings.Username, _settings.Password);
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}