using System.Net.Mime;
using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;
using Rutana.API.IAM.Application.Internal.OutboundServices;
using Rutana.API.IAM.Domain.Services;
using Rutana.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Rutana.API.IAM.Interfaces.REST.Resources;
using Rutana.API.IAM.Interfaces.REST.Transform;
using Rutana.API.Shared.Domain.Model.ValueObjects;
using Rutana.API.Suscriptions.Domain.Model.Queries;
using Rutana.API.Suscriptions.Domain.Services;
using Swashbuckle.AspNetCore.Annotations;

namespace Rutana.API.IAM.Interfaces.REST;

[Authorize]
[ApiController]
[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[SwaggerTag("Available Authentication endpoints")]
public class AuthenticationController(
    IUserCommandService userCommandService,
    IEmailVerificationService emailVerificationService,
    IOrganizationQueryService organizationQueryService,
    IHostEnvironment environment) : ControllerBase
{
    [HttpPost("sign-in")]
    [AllowAnonymous]
    [SwaggerOperation(Summary = "Sign in", Description = "Sign in a user", OperationId = "SignIn")]
    [SwaggerResponse(StatusCodes.Status200OK, "The user was authenticated", typeof(AuthenticatedUserResource))]
    public async Task<IActionResult> SignIn([FromBody] SignInResource resource)
    {
        (Rutana.API.IAM.Domain.Model.Aggregates.User user, string token) authenticatedUser;
        try
        {
            var command = SignInCommandFromResourceAssembler.ToCommandFromResource(resource);
            authenticatedUser = await userCommandService.Handle(command);
        }
        catch (EmailVerificationRequiredException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                code = "email_verification_required",
                message = "Verify your email address before signing in."
            });
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        var organization = authenticatedUser.user.OrganizationId is { } organizationId
            ? await organizationQueryService.Handle(
                new GetOrganizationByIdQuery(new OrganizationId(organizationId.Value)))
            : null;
        var resourceResponse = AuthenticatedUserResourceFromEntityAssembler.ToResourceFromEntity(
            authenticatedUser.user,
            authenticatedUser.token,
            organization);
        return Ok(resourceResponse);
    }

    [HttpPost("sign-up")]
    [AllowAnonymous]
    [SwaggerOperation(
        Summary = "Sign up",
        Description = "Creates a Driver account. In Development, email verification is skipped when email delivery is not configured.")]
    [SwaggerResponse(StatusCodes.Status202Accepted, "The user was created and must verify their email")]
    [SwaggerResponse(StatusCodes.Status201Created, "The user was created without email verification in Development")]
    [SwaggerResponse(StatusCodes.Status503ServiceUnavailable, "Email delivery is not configured")]
    public async Task<IActionResult> SignUp([FromBody] SignUpResource resource)
    {
        var verificationConfigured = emailVerificationService.IsConfigured;
        if (!verificationConfigured && !environment.IsDevelopment())
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "Email verification is not configured."
            });

        Rutana.API.IAM.Domain.Model.Aggregates.User user;
        try
        {
            var command = SignUpCommandFromResourceAssembler
                .ToCommandFromResource(resource) with
                {
                    RequireEmailVerification = verificationConfigured
                };
            user = await userCommandService.Handle(command);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }

        if (!verificationConfigured)
        {
            return StatusCode(StatusCodes.Status201Created, new
            {
                email = user.Email,
                verificationRequired = false
            });
        }

        try
        {
            await emailVerificationService.SendVerificationAsync(user.Email);
        }
        catch (EmailDeliveryNotConfiguredException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = exception.Message });
        }
        catch (SmtpException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "The account was created, but the verification email could not be sent."
            });
        }

        return Accepted(new { email = user.Email, verificationRequired = true });
    }

    [HttpGet("verify-email")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail([FromQuery] string token)
    {
        var verified = await emailVerificationService.VerifyAsync(token);
        return verified
            ? Ok(new { message = "Email verified. You can now sign in." })
            : BadRequest(new { message = "The verification link is invalid or expired." });
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    public async Task<IActionResult> ResendVerification([FromBody] EmailVerificationResource resource)
    {
        if (!emailVerificationService.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "Email verification is not configured."
            });

        try
        {
            await emailVerificationService.SendVerificationAsync(resource.Email);
            return Accepted(new
            {
                message = "If the account requires verification, a new link has been sent."
            });
        }
        catch (EmailDeliveryNotConfiguredException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = exception.Message });
        }
        catch (SmtpException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "The verification email could not be sent."
            });
        }
    }
}