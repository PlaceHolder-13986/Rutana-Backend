using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Commands;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.IAM.Domain.Repositories;
using Rutana.API.IAM.Domain.Services;
using Rutana.API.Shared.Domain.Model.ValueObjects;
using Rutana.API.Shared.Domain.Repositories;
using System.ComponentModel.DataAnnotations;

namespace Rutana.API.IAM.Application.Internal.CommandServices;

public class InvitationCommandService(
    IInvitationRepository invitationRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork)
    : IInvitationCommandService
{
    public async Task<Invitation> Handle(CreateInvitationCommand command)
    {
        if (command.Role is not (
            UserRole.Coordinator or UserRole.Driver or UserRole.Helper))
        {
            throw new ArgumentException(
                "Only Coordinator, Driver, and Helper roles can be invited.");
        }

        if (string.IsNullOrWhiteSpace(command.UserEmail))
            throw new ArgumentException("The invitee email is required.");
        var email = command.UserEmail.Trim().ToLowerInvariant();
        if (!new EmailAddressAttribute().IsValid(email))
            throw new ArgumentException("A valid invitee email is required.");

        var user = await userRepository.FindByUsernameAsync(email);

        // 3. Validar que el usuario no tenga role Owner
        if (user?.Role == UserRole.Owner)
        {
            throw new Exception("Cannot invite a user with Owner role");
        }

        // 4. Validar que el usuario no tenga organizationId asignado
        if (user?.OrganizationId != null)
        {
            throw new Exception("User already belongs to an organization");
        }
        if (user is { IsActive: false })
            throw new InvalidOperationException("Inactive users cannot be invited.");

        var organizationId = new OrganizationId(command.OrganizationId);
        var existingInvitations = await invitationRepository.FindPendingByEmailAsync(email);
        if (existingInvitations.Any(invitation =>
                invitation.OrganizationId == organizationId &&
                invitation.EffectiveStatus(DateTimeOffset.UtcNow) == InvitationStatus.Pending))
        {
            throw new Exception("A pending invitation already exists for this user and organization");
        }

        // 6. Crear la invitación
        var invitation = Invitation.Create(organizationId, email, user?.Id, command.Role);

        try
        {
            await invitationRepository.AddAsync(invitation);
            await unitOfWork.CompleteAsync();
        }
        catch (Exception e)
        {
            throw new Exception($"An error occurred while creating invitation: {e.Message}");
        }

        return invitation;
    }

    public async Task<Invitation> Handle(AcceptInvitationCommand command)
    {
        // 1. Buscar la invitación
        var invitation = await invitationRepository.FindByIdAsync(command.InvitationId);
        if (invitation == null)
        {
            throw new Exception($"Invitation with id {command.InvitationId} not found");
        }

        // 2. Validar que la invitación esté pendiente
        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new Exception("Invitation is not pending");
        }

        // 3. Buscar el usuario
        if (!invitation.UserId.HasValue)
            throw new InvalidOperationException("The invitation must be linked to a registered user.");

        var user = await userRepository.FindByIdAsync(invitation.UserId.Value);
        if (user == null)
        {
            throw new Exception($"User with id {invitation.UserId.Value} not found");
        }

        // 4. Validar que el usuario no tenga organización asignada
        if (user.OrganizationId != null)
        {
            throw new Exception("User already belongs to an organization");
        }

        // 5. Actualizar el usuario con organizationId y role
        user.UpdateOrganizationAndRole(invitation.OrganizationId, invitation.Role);

        // 6. Marcar la invitación como aceptada
        invitation.Accept();

        try
        {
            userRepository.Update(user);
            invitationRepository.Update(invitation);
            await unitOfWork.CompleteAsync();
        }
        catch (Exception e)
        {
            throw new Exception($"An error occurred while accepting invitation: {e.Message}");
        }

        return invitation;
    }
}
