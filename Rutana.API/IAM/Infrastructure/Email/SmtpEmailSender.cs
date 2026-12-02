using System.Net.Mail;
using Rutana.API.IAM.Application.Internal.OutboundServices;

namespace Rutana.API.IAM.Infrastructure.Email;

public class SmtpEmailSender(IConfiguration configuration) : IEmailSender
{
    private string? Host => configuration["Email:Smtp:Host"];
    private string? FromAddress => configuration["Email:Smtp:FromAddress"];

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        !string.IsNullOrWhiteSpace(FromAddress);

    public async Task SendAsync(string recipient, string subject, string body)
    {
        if (!IsConfigured)
            throw new EmailDeliveryNotConfiguredException();

        var portSetting = configuration["Email:Smtp:Port"];
        var port = 587;
        if (!string.IsNullOrWhiteSpace(portSetting) &&
            (!int.TryParse(portSetting, out port) || port is < 1 or > 65535))
            throw new InvalidOperationException("Email:Smtp:Port must be a valid TCP port.");

        var sslSetting = configuration["Email:Smtp:EnableSsl"];
        var enableSsl = true;
        if (!string.IsNullOrWhiteSpace(sslSetting) &&
            !bool.TryParse(sslSetting, out enableSsl))
            throw new InvalidOperationException("Email:Smtp:EnableSsl must be true or false.");

        var username = configuration["Email:Smtp:Username"];
        var password = configuration["Email:Smtp:Password"];
        using var message = new MailMessage(
            new MailAddress(FromAddress!),
            new MailAddress(recipient),
            subject,
            body);
        using var client = new SmtpClient(Host!, port)
        {
            EnableSsl = enableSsl,
            Credentials = string.IsNullOrWhiteSpace(username)
                ? null
                : new System.Net.NetworkCredential(username, password)
        };
        await client.SendMailAsync(message);
    }
}
