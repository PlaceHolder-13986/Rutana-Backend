using System.ComponentModel.DataAnnotations;

namespace Rutana.API.IAM.Interfaces.REST.Resources;

public record EmailVerificationResource([property: Required, EmailAddress] string Email);
