using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.Planning.Domain.Model.Commands;
using Rutana.API.Planning.Domain.Model.Queries;
using Rutana.API.Planning.Domain.Services;
using Rutana.API.Planning.Interfaces.REST.Resources;
using Rutana.API.Planning.Interfaces.REST.Transform;
using Swashbuckle.AspNetCore.Annotations;
using RouteAggregate = Rutana.API.Planning.Domain.Model.Aggregates.Route;

namespace Rutana.API.Planning.Interfaces.REST;

/// <summary>
/// Routes controller for managing published routes.
/// </summary>
/// <param name="routeQueryService">The route query service.</param>
[ApiController]
[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[SwaggerTag("Available Route Endpoints")]
public class RoutesController(
    IRouteQueryService routeQueryService,
    IRouteCommandService routeCommandService) : ControllerBase
{
    /// <summary>
    /// Get routes by execution date.
    /// </summary>
    /// <param name="executionDate">The execution date to filter by.</param>
    /// <returns>A list of route summary resources.</returns>
    [HttpGet]
    [SwaggerOperation(
        Summary = "Get routes by execution date",
        Description = "Get all routes for a specific execution date for the current user's organization",
        OperationId = "GetRoutesByExecutionDate")]
    [SwaggerResponse(StatusCodes.Status200OK, "The routes were found", typeof(IEnumerable<RouteSummaryResource>))]
    [SwaggerResponse(StatusCodes.Status401Unauthorized, "User not authenticated or not associated with an organization")]
    public async Task<IActionResult> GetRoutesByExecutionDate([FromQuery] DateTime executionDate)
    {
        // Get authenticated user from HttpContext.Items (set by RequestAuthorizationMiddleware)
        var user = HttpContext.Items["User"] as User;
        
        if (user == null || user.OrganizationId == null)
        {
            return Unauthorized("User not authenticated or not associated with an organization");
        }
        if (user.Role is not (
                UserRole.Administrator or UserRole.Coordinator or UserRole.Driver or UserRole.Helper))
            return Forbid();
        
        var organizationId = user.OrganizationId.Value;
        var query = new GetRoutesByExecutionDateQuery(organizationId, executionDate);
        var routes = await routeQueryService.Handle(query);
        if (user.Role is UserRole.Driver or UserRole.Helper)
            routes = routes.Where(route => IsAssigned(route, user.Id));
        var resources = routes.Select(RouteSummaryResourceFromEntityAssembler.ToResourceFromEntity);
        return Ok(resources);
    }

    /// <summary>
    /// Get route by id.
    /// </summary>
    /// <param name="routeId">The route identifier.</param>
    /// <returns>The route resource.</returns>
    [HttpGet("{routeId:int}")]
    [SwaggerOperation(
        Summary = "Get route by id",
        Description = "Get a published route by its unique identifier",
        OperationId = "GetRouteById")]
    [SwaggerResponse(StatusCodes.Status200OK, "The route was found", typeof(RouteResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route was not found")]
    public async Task<IActionResult> GetRouteById(int routeId)
    {
        var user = GetCurrentUser();
        if (user?.OrganizationId is null) return Unauthorized();
        var route = await GetRouteForUser(routeId, user);
        if (route is null) return NotFound();
        var resource = RouteResourceFromEntityAssembler.ToResourceFromEntity(route);
        return Ok(resource);
    }

    [HttpPost("{routeId:int}/load-confirmation")]
    public Task<IActionResult> ConfirmLoad(int routeId) =>
        RunLifecycleCommand(routeId, user => IsPlanner(user), new ConfirmRouteLoadCommand(routeId));

    [HttpPost("{routeId:int}/dispatch")]
    public Task<IActionResult> Dispatch(int routeId) =>
        RunLifecycleCommand(routeId, user => IsPlanner(user), new DispatchRouteCommand(routeId));

    [HttpPost("{routeId:int}/start")]
    public Task<IActionResult> Start(int routeId) =>
        RunLifecycleCommand(routeId, CanOperateRoute, new StartRouteCommand(routeId));

    [HttpPost("{routeId:int}/deliveries/{deliveryId:int}/result")]
    public async Task<IActionResult> RecordDeliveryResult(
        int routeId,
        int deliveryId,
        [FromBody] RecordDeliveryResultResource resource)
    {
        var command = new RecordDeliveryResultCommand(
            routeId, deliveryId, resource.DeliveredQuantity, resource.Reason);
        return await RunLifecycleCommand(routeId, CanOperateRoute, command);
    }

    [HttpPost("{routeId:int}/complete")]
    public Task<IActionResult> Complete(int routeId, [FromBody] CompleteRouteResource resource) =>
        RunLifecycleCommand(
            routeId,
            CanOperateRoute,
            new CompleteRouteCommand(routeId, resource.PendingResolution));

    private async Task<IActionResult> RunLifecycleCommand<TCommand>(
        int routeId,
        Func<User, bool> permission,
        TCommand command) where TCommand : notnull
    {
        var user = GetCurrentUser();
        if (user?.OrganizationId is null) return Unauthorized();
        if (!permission(user)) return Forbid();

        var existingRoute = await GetRouteForUser(
            routeId, user, requireAssignment: user.Role == UserRole.Driver);
        if (existingRoute is null) return NotFound();

        try
        {
            var updated = command switch
            {
                ConfirmRouteLoadCommand item => await routeCommandService.Handle(item),
                DispatchRouteCommand item => await routeCommandService.Handle(item),
                StartRouteCommand item => await routeCommandService.Handle(item),
                RecordDeliveryResultCommand item => await routeCommandService.Handle(item),
                CompleteRouteCommand item => await routeCommandService.Handle(item),
                _ => throw new InvalidOperationException("Unsupported route command.")
            };
            return updated is null
                ? NotFound()
                : Ok(RouteResourceFromEntityAssembler.ToResourceFromEntity(updated));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    private User? GetCurrentUser() => HttpContext.Items["User"] as User;

    private async Task<RouteAggregate?> GetRouteForUser(
        int routeId,
        User user,
        bool requireAssignment = false)
    {
        var route = await routeQueryService.Handle(new GetRouteByIdQuery(routeId));
        if (route is null || user.OrganizationId?.Value != route.OrganizationId.Value)
            return null;

        if ((requireAssignment || user.Role is UserRole.Driver or UserRole.Helper) &&
            !IsAssigned(route, user.Id))
            return null;
        return route;
    }

    private static bool IsAssigned(RouteAggregate route, int userId) =>
        route.TeamMembers.Any(member => member.UserId.Id == userId);

    private static bool IsPlanner(User user) =>
        user.Role is UserRole.Administrator or UserRole.Coordinator;

    private static bool CanOperateRoute(User user) =>
        user.Role == UserRole.Administrator ||
        user.Role == UserRole.Driver;
}