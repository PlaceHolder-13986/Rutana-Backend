namespace Rutana.API.IAM.Application.Internal.OutboundServices;

public interface IEmailSender
{
    bool IsConfigured { get; }

    Task SendAsync(string recipient, string subject, string body);
}
