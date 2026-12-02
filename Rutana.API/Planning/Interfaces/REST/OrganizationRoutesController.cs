using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.Planning.Domain.Model.Queries;
using Rutana.API.Planning.Domain.Services;
using Rutana.API.Planning.Interfaces.REST.Resources;
using Rutana.API.Planning.Interfaces.REST.Transform;
using Swashbuckle.AspNetCore.Annotations;

namespace Rutana.API.Planning.Interfaces.REST;

/// <summary>
/// Organization routes controller for managing routes by organization.
/// </summary>
/// <param name="routeQueryService">The route query service.</param>
[ApiController]
[Route("api/v1/organizations/{organizationId:int}/routes")]
[Produces(MediaTypeNames.Application.Json)]
[Tags("Organizations")]
public class OrganizationRoutesController(
    IRouteQueryService routeQueryService) : ControllerBase
{
    /// <summary>
    /// Get all routes by organization id.
    /// </summary>
    /// <param name="organizationId">The organization identifier.</param>
    /// <returns>The list of routes.</returns>
    [HttpGet]
    [SwaggerOperation(
        Summary = "Get routes by organization",
        Description = "Get all published routes belonging to an organization",
        OperationId = "GetRoutesByOrganizationId")]
    [SwaggerResponse(StatusCodes.Status200OK, "The list of routes", typeof(IEnumerable<RouteResource>))]
    public async Task<IActionResult> GetRoutesByOrganizationId(int organizationId)
    {
        var user = HttpContext.Items["User"] as User;
        if (user?.OrganizationId is null) return Unauthorized();
        if (user.Role is not (
                UserRole.Administrator or UserRole.Coordinator or UserRole.Driver or UserRole.Helper))
            return Forbid();
        if (user.OrganizationId.Value != organizationId) return Forbid();

        var getRoutesByOrganizationIdQuery =
            new GetRoutesByOrganizationIdQuery(user.OrganizationId.Value);
        var routes = await routeQueryService.Handle(getRoutesByOrganizationIdQuery);
        if (user.Role is UserRole.Driver or UserRole.Helper)
            routes = routes.Where(route => route.TeamMembers.Any(member => member.UserId.Id == user.Id));
        var resources = routes.Select(RouteResourceFromEntityAssembler.ToResourceFromEntity);
        return Ok(resources);
    }
}