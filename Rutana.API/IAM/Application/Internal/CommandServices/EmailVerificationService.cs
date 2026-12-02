using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Rutana.API.IAM.Application.Internal.OutboundServices;
using Rutana.API.IAM.Domain.Repositories;
using Rutana.API.IAM.Domain.Services;
using Rutana.API.Shared.Domain.Repositories;

namespace Rutana.API.IAM.Application.Internal.CommandServices;

public class EmailVerificationService(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IEmailSender emailSender,
    IConfiguration configuration) : IEmailVerificationService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);

    public bool IsConfigured
    {
        get
        {
            var baseUrl = configuration["Email:PublicBaseUrl"];
            return emailSender.IsConfigured &&
                   Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttps ||
                    uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
        }
    }

    public async Task SendVerificationAsync(string email)
    {
        var publicBaseUrl = configuration["Email:PublicBaseUrl"];
        if (!IsConfigured || string.IsNullOrWhiteSpace(publicBaseUrl))
            throw new EmailDeliveryNotConfiguredException();

        var user = await userRepository.FindByUsernameAsync(email.Trim().ToLowerInvariant());
        if (user is null || user.EmailVerified)
            return;

        var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
        var expiresAt = DateTimeOffset.UtcNow.Add(TokenLifetime);
        user.StartEmailVerification(tokenHash, expiresAt);
        userRepository.Update(user);
        await unitOfWork.CompleteAsync();

        var link = $"{publicBaseUrl.TrimEnd('/')}/api/v1/authentication/verify-email?token={Uri.EscapeDataString(rawToken)}";
        var body = $"Verify your Rutana account using this link (valid for 24 hours):\n{link}";
        await emailSender.SendAsync(user.Email, "Verify your Rutana email", body);
    }

    public async Task<bool> VerifyAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var user = await userRepository.FindByEmailVerificationTokenHashAsync(tokenHash);
        if (user is null || !user.VerifyEmail(tokenHash, DateTimeOffset.UtcNow))
            return false;

        userRepository.Update(user);
        await unitOfWork.CompleteAsync();
        return true;
    }
}
