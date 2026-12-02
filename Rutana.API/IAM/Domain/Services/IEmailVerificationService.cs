namespace Rutana.API.IAM.Domain.Services;

public interface IEmailVerificationService
{
    bool IsConfigured { get; }

    Task SendVerificationAsync(string email);

    Task<bool> VerifyAsync(string token);
}
