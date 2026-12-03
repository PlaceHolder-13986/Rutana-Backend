using System.Net.Mime;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.IAM.Domain.Model.Queries;
using Rutana.API.IAM.Domain.Services;
using Rutana.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Rutana.API.IAM.Interfaces.REST.Resources;
using Rutana.API.IAM.Interfaces.REST.Transform;
using Rutana.API.Suscriptions.Interfaces.REST.Transform;
using Swashbuckle.AspNetCore.Annotations;

namespace Rutana.API.IAM.Interfaces.REST;

[Authorize]
[ApiController]
[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[SwaggerTag("Available User endpoints")]
public class UsersController: ControllerBase
{
    private readonly IUserQueryService userQueryService;
    private readonly IUserCommandService userCommandService;
    private readonly IConfiguration configuration;
    private readonly IHostEnvironment environment;
    
    public UsersController(
        IUserQueryService userQueryService,
        IUserCommandService userCommandService,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        this.userQueryService = userQueryService;
        this.userCommandService = userCommandService;
        this.configuration = configuration;
        this.environment = environment;
    }

    private User? GetAuthenticatedUser()
    {
        return HttpContext.Items["User"] as User;
    }
    
    [HttpGet("{id}")]
    [SwaggerOperation(Summary = "Get user by id", Description = "Get a user by its identifier", OperationId = "GetUserById")]
    [SwaggerResponse(StatusCodes.Status200OK, "The user was found", typeof(UserResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The user was not found")]
    public async Task<IActionResult> GetUserById(int id)
    {
        var requester = GetAuthenticatedUser();
        if (requester is null) return Unauthorized();

        var getUserByIdQuery = new GetUserByIdQuery(id);
        var user = await userQueryService.Handle(getUserByIdQuery);
        if (user == null) return NotFound();
        if (user.Id != requester.Id &&
            (requester.OrganizationId is null ||
             user.OrganizationId != requester.OrganizationId))
            return StatusCode(StatusCodes.Status403Forbidden);

        var userResource = UserResourceFromEntityAssembler.ToResourceFromEntity(user);
        return Ok(userResource);
    }

    [HttpPut("me/profile")]
    [SwaggerOperation(
        Summary = "Update the authenticated user's profile",
        Description = "Updates only the authenticated user's name, surname, and phone number.")]
    [SwaggerResponse(StatusCodes.Status200OK, "The profile was updated", typeof(UserResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "Invalid profile data")]
    public async Task<IActionResult> UpdateMyProfile(
        [FromBody] UpdateUserProfileResource resource)
    {
        var requester = GetAuthenticatedUser();
        if (requester is null) return Unauthorized();
        try
        {
            var updated = await userCommandService.Handle(
                new Domain.Model.Commands.UpdateUserProfileCommand(
                    requester.Id,
                    resource.Name,
                    resource.Surname,
                    resource.Phone));
            return Ok(UserResourceFromEntityAssembler.ToResourceFromEntity(updated));
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (InvalidOperationException)
        {
            return NotFound();
        }
    }

    [HttpGet]
    [SwaggerOperation(Summary = "Get all users", Description = "Get all users", OperationId = "GetAllUsers")]
    [SwaggerResponse(StatusCodes.Status200OK, "The users were found", typeof(IEnumerable<UserResource>))]
    public async Task<IActionResult> GetAllUsers()
    {
        var requester = GetAuthenticatedUser();
        if (requester?.OrganizationId is null) return Unauthorized();
        if (requester.Role is not (UserRole.Administrator or UserRole.Coordinator))
            return StatusCode(StatusCodes.Status403Forbidden);

        var query = new GetUsersByOrganizationIdQuery(requester.OrganizationId.Value);
        var users = await userQueryService.Handle(query);
        var userResources = users.Select(UserResourceFromEntityAssembler.ToResourceFromEntity);
        return Ok(userResources);
    }

    [AllowAnonymous]
    [HttpPost("provision-administrator")]
    [SwaggerOperation(
        Summary = "Create an organization and its administrator",
        Description = "Creates a new organization and an Administrator account linked to it. In Development, no key is needed. In other environments, configure BackendProvisioning:Key and send it in the X-Backend-Provisioning-Key header.")]
    [SwaggerResponse(StatusCodes.Status201Created, "The organization and administrator were created")]
    [SwaggerResponse(StatusCodes.Status409Conflict, "The email or RUC is already registered")]
    public async Task<IActionResult> ProvisionAdministrator(
        [FromBody] ProvisionAdministratorResource resource)
    {
        var configuredKey = configuration["BackendProvisioning:Key"];
        var developmentProvisioning = environment.IsDevelopment();
        var suppliedKey = Request.Headers["X-Backend-Provisioning-Key"].FirstOrDefault();
        if (!developmentProvisioning && string.IsNullOrWhiteSpace(configuredKey))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Backend administrator provisioning is not configured." });
        if (!developmentProvisioning &&
            (string.IsNullOrEmpty(suppliedKey) ||
            !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(configuredKey),
                Encoding.UTF8.GetBytes(suppliedKey))))
            return Unauthorized();

        try
        {
            var result = await userCommandService.Handle(
                new Domain.Model.Commands.ProvisionAdministratorCommand(
                    resource.Name,
                    resource.Surname,
                    resource.Phone,
                    resource.Email,
                    resource.Password,
                    resource.OrganizationName,
                    resource.Ruc));
            var administrator = UserResourceFromEntityAssembler
                .ToResourceFromEntity(result.administrator);
            var organization = OrganizationResourceFromEntityAssembler
                .ToResourceFromEntity(result.organization);
            return StatusCode(StatusCodes.Status201Created, new { administrator, organization });
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }
    }

    [HttpGet("by-email")]
    [SwaggerOperation(Summary = "Get user by email", Description = "Get a user by email address", OperationId = "GetUserByEmail")]
    [SwaggerResponse(StatusCodes.Status200OK, "The user was found", typeof(UserByEmailResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The user was not found")]
    public async Task<IActionResult> GetUserByEmail([FromQuery] string email)
    {
        var requester = GetAuthenticatedUser();
        if (requester is null) return Unauthorized();

        var getUserByEmailQuery = new GetUserByEmailQuery(email);
        var user = await userQueryService.Handle(getUserByEmailQuery);
        if (user == null) return NotFound();
        if (user.Id != requester.Id &&
            (requester.OrganizationId is null ||
             user.OrganizationId != requester.OrganizationId))
            return StatusCode(StatusCodes.Status403Forbidden);

        var userResource = UserByEmailResourceFromEntityAssembler.ToResourceFromEntity(user);
        return Ok(userResource);
    }

    [HttpGet("organization")]
    [SwaggerOperation(Summary = "Get users by organization", Description = "Get all users from the authenticated user's organization", OperationId = "GetUsersByOrganization")]
    [SwaggerResponse(StatusCodes.Status200OK, "The users were found", typeof(IEnumerable<UserResource>))]
    [SwaggerResponse(StatusCodes.Status401Unauthorized, "User not authenticated or has no organization")]
    public async Task<IActionResult> GetUsersByOrganization()
    {
        var authenticatedUser = GetAuthenticatedUser();
        if (authenticatedUser == null || authenticatedUser.OrganizationId == null)
        {
            return Unauthorized();
        }
        if (authenticatedUser.Role is not (UserRole.Administrator or UserRole.Coordinator))
            return StatusCode(StatusCodes.Status403Forbidden);

        var query = new GetUsersByOrganizationIdQuery(authenticatedUser.OrganizationId.Value);
        var users = await userQueryService.Handle(query);
        var userResources = users.Select(UserResourceFromEntityAssembler.ToResourceFromEntity);
        return Ok(userResources);
    }

    [HttpPut("{id}/role")]
    [SwaggerOperation(Summary = "Change user role", Description = "Change a user's role (Admin or Owner only)", OperationId = "ChangeUserRole")]
    [SwaggerResponse(StatusCodes.Status200OK, "The user role was changed", typeof(UserResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "Invalid request")]
    [SwaggerResponse(StatusCodes.Status403Forbidden, "Only Admin or Owner can change user roles")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "User not found")]
    public async Task<IActionResult> ChangeUserRole(int id, [FromBody] ChangeUserRoleResource resource)
    {
        var authenticatedUser = GetAuthenticatedUser();
        if (authenticatedUser == null || authenticatedUser.OrganizationId == null)
        {
            return Unauthorized();
        }

        // Validar que el usuario tenga role Admin u Owner
        if (authenticatedUser.Role != UserRole.Administrator && authenticatedUser.Role != UserRole.Owner)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { message = "Only an organization administrator can change user roles." });
        }

        try
        {
            // Obtener el usuario a modificar
            var getUserByIdQuery = new GetUserByIdQuery(id);
            var userToModify = await userQueryService.Handle(getUserByIdQuery);
            if (userToModify == null)
            {
                return NotFound();
            }

            // Validar que el usuario pertenece a la misma organización
            if (userToModify.OrganizationId == null || userToModify.OrganizationId.Value != authenticatedUser.OrganizationId.Value)
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            // Validar que el usuario no sea Owner
            if (userToModify.Role == UserRole.Owner)
            {
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { message = "Owner roles cannot be changed from the application." });
            }
            if (userToModify.Role == UserRole.Administrator)
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { message = "Administrator accounts are managed by backend provisioning." });

            var command = ChangeUserRoleCommandFromResourceAssembler.ToCommandFromResource(id, resource);
            var updatedUser = await userCommandService.Handle(command);
            var userResource = UserResourceFromEntityAssembler.ToResourceFromEntity(updatedUser);
            
            return Ok(userResource);
        }
        catch (Exception e)
        {
            return BadRequest(new { message = e.Message });
        }
    }

    [HttpDelete("{id}/organization")]
    [SwaggerOperation(Summary = "Remove user from organization", Description = "Remove a user from the organization (Admin or Owner only)", OperationId = "RemoveUserFromOrganization")]
    [SwaggerResponse(StatusCodes.Status200OK, "The user was removed from the organization", typeof(UserResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "Invalid request")]
    [SwaggerResponse(StatusCodes.Status403Forbidden, "Only Admin or Owner can remove users from organization")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "User not found")]
    public async Task<IActionResult> RemoveUserFromOrganization(int id)
    {
        var authenticatedUser = GetAuthenticatedUser();
        if (authenticatedUser == null || authenticatedUser.OrganizationId == null)
        {
            return Unauthorized();
        }

        // Validar que el usuario tenga role Admin u Owner
        if (authenticatedUser.Role != UserRole.Administrator && authenticatedUser.Role != UserRole.Owner)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { message = "Only an organization administrator can manage user access." });
        }

        try
        {
            // Obtener el usuario a eliminar
            var getUserByIdQuery = new GetUserByIdQuery(id);
            var userToRemove = await userQueryService.Handle(getUserByIdQuery);
            if (userToRemove == null)
            {
                return NotFound();
            }

            // Validar que el usuario pertenece a la misma organización
            if (userToRemove.OrganizationId == null || userToRemove.OrganizationId.Value != authenticatedUser.OrganizationId.Value)
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            // Validar que el usuario no sea Owner
            if (userToRemove.Role == UserRole.Owner)
            {
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { message = "Owner access cannot be managed from the application." });
            }
            if (userToRemove.Role == UserRole.Administrator)
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { message = "Administrator accounts are managed by backend provisioning." });

            var command = new Domain.Model.Commands.UpdateUserAccessCommand(id, false);
            var updatedUser = await userCommandService.Handle(command);
            var userResource = UserResourceFromEntityAssembler.ToResourceFromEntity(updatedUser);
            
            return Ok(userResource);
        }
        catch (Exception e)
        {
            return BadRequest(new { message = e.Message });
        }
    }

    [HttpPatch("{id}/access")]
    public async Task<IActionResult> UpdateUserAccess(
        int id,
        [FromBody] UpdateUserAccessResource resource)
    {
        var requester = GetAuthenticatedUser();
        if (requester?.OrganizationId is null) return Unauthorized();
        if (requester.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);

        var user = await userQueryService.Handle(new GetUserByIdQuery(id));
        if (user is null) return NotFound();
        if (user.OrganizationId != requester.OrganizationId)
            return StatusCode(StatusCodes.Status403Forbidden);
        if (user.Role is UserRole.Administrator or UserRole.Owner)
            return StatusCode(StatusCodes.Status403Forbidden,
                new { message = "Administrator accounts are managed by backend provisioning." });

        try
        {
            var updated = await userCommandService.Handle(
                new Domain.Model.Commands.UpdateUserAccessCommand(id, resource.IsActive));
            return Ok(UserResourceFromEntityAssembler.ToResourceFromEntity(updated));
        }
        catch (Exception error)
        {
            return BadRequest(new { message = error.Message });
        }
    }
}