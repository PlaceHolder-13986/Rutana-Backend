namespace Rutana.API.IAM.Domain.Services;

public sealed class EmailVerificationRequiredException()
    : UnauthorizedAccessException("Email verification is required before signing in.");
