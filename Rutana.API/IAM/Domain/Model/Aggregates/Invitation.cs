using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.Shared.Domain.Model.ValueObjects;

namespace Rutana.API.IAM.Domain.Model.Aggregates;

/// <summary>
///     Represents an invitation sent by an organization to a user.
/// </summary>
public class Invitation
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="Invitation" /> class.
    /// </summary>
    private Invitation()
    {
    }

    private Invitation(OrganizationId organizationId, string email, int? userId, UserRole role)
    {
        OrganizationId = organizationId;
        Email = email.Trim().ToLowerInvariant();
        UserId = userId;
        Role = role;
        Status = InvitationStatus.Pending;
        CreatedAt = DateTimeOffset.UtcNow;
        ExpiresAt = CreatedAt.AddDays(7);
    }

    /// <summary>
    ///     Gets the invitation identifier (database identity).
    /// </summary>
    public int Id { get; private set; }

    /// <summary>
    ///     Gets the organization that sent the invitation.
    /// </summary>
    public OrganizationId OrganizationId { get; private set; } = null!;

    /// <summary>
    ///     Gets the user who received the invitation.
    /// </summary>
    public int? UserId { get; private set; }

    public string Email { get; private set; } = string.Empty;

    /// <summary>
    ///     Gets the role assigned to the user if they accept the invitation.
    /// </summary>
    public UserRole Role { get; private set; }

    /// <summary>
    ///     Gets the status of the invitation.
    /// </summary>
    public InvitationStatus Status { get; private set; }

    /// <summary>
    ///     Gets the date and time when the invitation was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public InvitationStatus EffectiveStatus(DateTimeOffset now) =>
        Status == InvitationStatus.Pending && now >= ExpiresAt
            ? InvitationStatus.Expired
            : Status;

    /// <summary>
    ///     Factory method to create a new invitation.
    /// </summary>
    /// <param name="organizationId">The organization sending the invitation.</param>
    /// <param name="email">The email receiving the invitation.</param>
    /// <param name="userId">The user receiving the invitation, when already registered.</param>
    /// <param name="role">The role to assign to the user.</param>
    /// <returns>A new <see cref="Invitation" /> instance.</returns>
    public static Invitation Create(
        OrganizationId organizationId,
        string email,
        int? userId,
        UserRole role)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("An email address is required.", nameof(email));
        if (role is not (UserRole.Coordinator or UserRole.Driver or UserRole.Helper))
            throw new ArgumentException("Only Coordinator, Driver, and Helper roles can be invited.", nameof(role));
        return new Invitation(organizationId, email, userId, role);
    }

    public void AssignToUser(int userId)
    {
        if (UserId.HasValue && UserId.Value != userId)
            throw new InvalidOperationException("The invitation is already assigned to another user.");
        UserId = userId;
    }

    /// <summary>
    ///     Accepts the invitation.
    /// </summary>
    /// <returns>The updated <see cref="Invitation" /> instance.</returns>
    public Invitation Accept()
    {
        if (EffectiveStatus(DateTimeOffset.UtcNow) != InvitationStatus.Pending)
            throw new InvalidOperationException("Invitation is no longer pending.");
        Status = InvitationStatus.Accepted;
        return this;
    }

    public Invitation Cancel()
    {
        if (EffectiveStatus(DateTimeOffset.UtcNow) != InvitationStatus.Pending)
            throw new InvalidOperationException("Invitation is no longer pending.");
        Status = InvitationStatus.Cancelled;
        return this;
    }

    /// <summary>
    ///     Rejects the invitation.
    /// </summary>
    /// <returns>The updated <see cref="Invitation" /> instance.</returns>
    public Invitation Reject()
    {
        Status = InvitationStatus.Rejected;
        return this;
    }
}
