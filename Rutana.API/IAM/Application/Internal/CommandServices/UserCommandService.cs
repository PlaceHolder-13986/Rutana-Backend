using Rutana.API.IAM.Application.Internal.OutboundServices;
using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Commands;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.IAM.Domain.Repositories;
using Rutana.API.IAM.Domain.Services;
using Rutana.API.Shared.Domain.Repositories;
using Rutana.API.Shared.Domain.Model.ValueObjects;
using Rutana.API.Suscriptions.Domain.Repositories;
using Rutana.API.Suscriptions.Domain.Model.ValueObjects;
using Rutana.API.Suscriptions.Domain.Model.Aggregates;
using Rutana.API.Suscriptions.Domain.Model.ValueObjects;
using System.ComponentModel.DataAnnotations;
using System.Data;

namespace Rutana.API.IAM.Application.Internal.CommandServices;

public class UserCommandService(
    IUserRepository userRepository,
    IInvitationRepository invitationRepository,
    IOrganizationRepository organizationRepository,
    ITokenService tokenService,
    IHashingService hashingService,
    IUnitOfWork unitOfWork)
    : IUserCommandService
{
    // --- INICIAR SESIÓN 
    public async Task<(User user, string token)> Handle(SignInCommand command)
    {
        var user = await userRepository.FindByUsernameAsync(
            command.Email.Trim().ToLowerInvariant());

        if (user == null || !user.IsActive ||
            !hashingService.VerifyPassword(command.Password, user.PasswordHash))
            throw new UnauthorizedAccessException("Invalid username or password.");
        if (!user.EmailVerified)
            throw new EmailVerificationRequiredException();

        var token = tokenService.GenerateToken(user);

        return (user, token);
    }

    // --- REGISTRO (Sign Up) ---
    public async Task <User> Handle(SignUpCommand command)
    {
        // 1. Verificar si el correo ya existe
        if (string.IsNullOrWhiteSpace(command.Email))
            throw new ArgumentException("Email is required.");
        var email = command.Email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(command.Password))
            throw new ArgumentException("Password is required.");
        if (command.Password.Length < 6)
            throw new ArgumentException("Password must contain at least 6 characters.");

        if (await userRepository.ExistsByUsername(email))
            throw new InvalidOperationException($"Email {command.Email} is already taken.");

        var role = command.Role;
        var organizationIdValue = command.OrganizationId;
        Invitation? pendingInvitation = null;
        if (!string.IsNullOrWhiteSpace(command.Ruc))
        {
            if (role != UserRole.Driver)
                throw new ArgumentException("Public registration is limited to the Driver role.");

            var organization = await organizationRepository.FindByRucAsync(Ruc.From(command.Ruc));
            if (organization is null)
                throw new InvalidOperationException("No existe una empresa registrada con ese RUC.");

            organizationIdValue = organization.Id.Value;
            var emailInvitations = await invitationRepository.FindPendingByEmailAsync(email);
            var pendingInvitations = emailInvitations
                .Where(invitation =>
                    invitation.EffectiveStatus(DateTimeOffset.UtcNow) == InvitationStatus.Pending)
                .ToList();
            if (pendingInvitations.Count > 0)
            {
                pendingInvitation = pendingInvitations.FirstOrDefault(
                    invitation => invitation.OrganizationId.Value == organization.Id.Value);
                if (pendingInvitation is null)
                    throw new InvalidOperationException(
                        "El RUC debe corresponder a la organización que envió la invitación.");

                role = pendingInvitation.Role;
                organizationIdValue = pendingInvitation.OrganizationId.Value;
            }
        }

        // 2. Encriptar contraseña
        var hashedPassword = hashingService.HashPassword(command.Password);

        // 3. Crear Usuario 
        var organizationId = organizationIdValue.HasValue 
            ? new OrganizationId(organizationIdValue.Value) 
            : null;
            
        var user = new User(
            command.Name,
            command.Surname,
            command.Phone,
            email,
            hashedPassword,
            role,
            organizationId); 
        if (command.RequireEmailVerification && !string.IsNullOrWhiteSpace(command.Ruc))
            user.RequireEmailVerification();

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            await userRepository.AddAsync(user);
            await unitOfWork.CompleteAsync();

            if (pendingInvitation is not null)
            {
                pendingInvitation.AssignToUser(user.Id);
                pendingInvitation.Accept();
                invitationRepository.Update(pendingInvitation);
                await unitOfWork.CompleteAsync();
            }
        });
        return user;
    }

    public async Task<(User administrator, Organization organization)> Handle(
        ProvisionAdministratorCommand command)
    {
        var name = command.Name?.Trim() ?? string.Empty;
        var surname = command.Surname?.Trim() ?? string.Empty;
        var phone = command.Phone?.Trim() ?? string.Empty;
        var email = command.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var organizationName = command.OrganizationName?.Trim() ?? string.Empty;
        var rucValue = command.Ruc?.Trim() ?? string.Empty;
        var password = command.Password;

        if (string.IsNullOrWhiteSpace(name) ||
            string.IsNullOrWhiteSpace(surname) ||
            string.IsNullOrWhiteSpace(phone) ||
            string.IsNullOrWhiteSpace(organizationName) ||
            !new EmailAddressAttribute().IsValid(email) ||
            string.IsNullOrWhiteSpace(password) ||
            password.Length < 6 ||
            !System.Text.RegularExpressions.Regex.IsMatch(rucValue, @"^\d{11}$"))
            throw new ArgumentException(
                "Provide valid administrator details, a password of at least 6 characters, and an 11-digit RUC.");

        var ruc = Ruc.From(rucValue);
        if (await userRepository.ExistsByUsername(email))
            throw new InvalidOperationException($"Email {email} is already taken.");
        if (await organizationRepository.ExistsByRucAsync(ruc))
            throw new InvalidOperationException("An organization with this RUC already exists.");

        User? administrator = null;
        Organization? organization = null;
        var passwordHash = hashingService.HashPassword(password);

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            organization = Organization.Create(
                OrganizationName.From(organizationName),
                ruc);
            await organizationRepository.AddAsync(organization);
            await unitOfWork.CompleteAsync();

            organization = await organizationRepository.FindByRucAsync(ruc);
            if (organization is null || organization.Id.Value <= 0)
                throw new DataException(
                    "The saved organization did not return a valid database identifier.");

            administrator = new User(
                name,
                surname,
                phone,
                email,
                passwordHash,
                UserRole.Administrator,
                new OrganizationId(organization.Id.Value));
            await userRepository.AddAsync(administrator);
            await unitOfWork.CompleteAsync();
        });

        return (administrator!, organization!);
    }

    // --- ACTUALIZAR ORGANIZACIÓN Y ROLE DEL USUARIO ---
    public async Task<User> Handle(UpdateUserOrganizationAndRoleCommand command)
    {
        // 1. Buscar el usuario
        var user = await userRepository.FindByIdAsync(command.UserId);
        if (user == null)
        {
            throw new Exception($"User with id {command.UserId} not found");
        }

        // 2. Validar que el usuario no tenga organización asignada
        if (user.OrganizationId != null)
        {
            throw new Exception("User already belongs to an organization");
        }

        // 3. Actualizar el usuario con organizationId y role
        var organizationId = new OrganizationId(command.OrganizationId);
        user.UpdateOrganizationAndRole(organizationId, command.Role);

        try
        {
            userRepository.Update(user);
            await unitOfWork.CompleteAsync();
        }
        catch (Exception e)
        {
            throw new Exception($"An error occurred while updating user: {e.Message}");
        }

        return user;
    }

    // --- CAMBIAR ROLE DEL USUARIO ---
    public async Task<User> Handle(ChangeUserRoleCommand command)
    {
        if (command.Role is not (UserRole.Coordinator or UserRole.Driver or UserRole.Helper))
        {
            throw new ArgumentException(
                "Only Coordinator, Driver, and Helper roles can be assigned from the application.");
        }

        // 2. Buscar el usuario
        var user = await userRepository.FindByIdAsync(command.UserId);
        if (user == null)
        {
            throw new Exception($"User with id {command.UserId} not found");
        }

        // 3. Validar que el usuario no sea Owner
        if (user.Role == UserRole.Owner)
        {
            throw new Exception("Cannot change the role of an Owner");
        }

        // 4. Validar que el usuario tenga organización asignada
        if (user.OrganizationId == null)
        {
            throw new Exception("User does not belong to an organization");
        }

        // 5. Actualizar el role del usuario
        user.UpdateRole(command.Role);

        try
        {
            userRepository.Update(user);
            await unitOfWork.CompleteAsync();
        }
        catch (Exception e)
        {
            throw new Exception($"An error occurred while changing user role: {e.Message}");
        }

        return user;
    }

    // --- ELIMINAR USUARIO DE LA ORGANIZACIÓN ---
    public async Task<User> Handle(RemoveUserFromOrganizationCommand command)
    {
        // 1. Buscar el usuario
        var user = await userRepository.FindByIdAsync(command.UserId);
        if (user == null)
        {
            throw new Exception($"User with id {command.UserId} not found");
        }

        // 2. Validar que el usuario no sea Owner
        if (user.Role == UserRole.Owner)
        {
            throw new Exception("Cannot remove an Owner from the organization");
        }

        // 3. Validar que el usuario tenga organización asignada
        if (user.OrganizationId == null)
        {
            throw new Exception("User does not belong to an organization");
        }

        // 4. Remover el usuario de la organización (Role a NotAssigned, OrganizationId a null)
        user.RemoveFromOrganization();

        try
        {
            userRepository.Update(user);
            await unitOfWork.CompleteAsync();
        }
        catch (Exception e)
        {
            throw new Exception($"An error occurred while removing user from organization: {e.Message}");
        }

        return user;
    }

    public async Task<User> Handle(UpdateUserAccessCommand command)
    {
        var user = await userRepository.FindByIdAsync(command.UserId);
        if (user is null)
            throw new InvalidOperationException($"User with id {command.UserId} not found.");
        if (user.Role is UserRole.Administrator or UserRole.Owner)
            throw new InvalidOperationException(
                "Administrator access can only be managed through backend provisioning.");

        user.UpdateAccess(command.IsActive);
        userRepository.Update(user);
        await unitOfWork.CompleteAsync();
        return user;
    }

    public async Task<User> Handle(UpdateUserProfileCommand command)
    {
        var name = command.Name.Trim();
        var surname = command.Surname.Trim();
        var phone = command.Phone.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(surname))
            throw new ArgumentException("Name and surname are required.");
        if (phone.Length > 20)
            throw new ArgumentException("Phone number is too long.");

        var user = await userRepository.FindByIdAsync(command.UserId);
        if (user is null)
            throw new InvalidOperationException($"User with id {command.UserId} not found.");

        user.UpdateProfile(name, surname, phone);
        userRepository.Update(user);
        await unitOfWork.CompleteAsync();
        return user;
    }
}