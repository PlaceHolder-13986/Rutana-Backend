using System.ComponentModel.DataAnnotations;

namespace Rutana.API.IAM.Interfaces.REST.Resources;

/// <summary>
///     Resource for creating a new invitation.
/// </summary>
public record CreateInvitationResource(
    [property: Required, EmailAddress] string UserEmail,
    [property: Required] string Role);
