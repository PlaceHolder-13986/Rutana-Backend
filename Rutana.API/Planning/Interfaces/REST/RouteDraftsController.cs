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
using RouteDraftAggregate = Rutana.API.Planning.Domain.Model.Aggregates.RouteDraft;

namespace Rutana.API.Planning.Interfaces.REST;

/// <summary>
/// Route drafts controller for managing route drafts.
/// </summary>
/// <param name="routeCommandService">The route command service.</param>
/// <param name="routeQueryService">The route query service.</param>
[ApiController]
[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[SwaggerTag("Available Route Draft Endpoints")]
public class RouteDraftsController(
    IRouteCommandService routeCommandService,
    IRouteQueryService routeQueryService) : ControllerBase
{
    /// <summary>
    /// Get route drafts by execution date.
    /// </summary>
    /// <param name="executionDate">The execution date to filter by.</param>
    /// <returns>A list of route draft summary resources.</returns>
    [HttpGet]
    [SwaggerOperation(
        Summary = "Get route drafts by execution date",
        Description = "Get all route drafts for a specific execution date for the current user's organization",
        OperationId = "GetRouteDraftsByExecutionDate")]
    [SwaggerResponse(StatusCodes.Status200OK, "The route drafts were found", typeof(IEnumerable<RouteDraftSummaryResource>))]
    [SwaggerResponse(StatusCodes.Status401Unauthorized, "User not authenticated or not associated with an organization")]
    public async Task<IActionResult> GetRouteDraftsByExecutionDate([FromQuery] DateTime executionDate)
    {
        // Get authenticated user from HttpContext.Items (set by RequestAuthorizationMiddleware)
        var user = HttpContext.Items["User"] as User;
        
        if (user?.OrganizationId == null)
        {
            return Unauthorized("User not authenticated or not associated with an organization");
        }
        if (!IsPlanner(user)) return Forbid();
        
        var organizationId = user.OrganizationId.Value;
        var query = new GetRouteDraftsByExecutionDateQuery(organizationId, executionDate);
        var routeDrafts = await routeQueryService.Handle(query);
        var resources = routeDrafts.Select(RouteDraftSummaryResourceFromEntityAssembler.ToResourceFromEntity);
        return Ok(resources);
    }

    /// <summary>
    /// Get route draft by id.
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <returns>The route draft resource.</returns>
    [HttpGet("{routeDraftId:int}")]
    [SwaggerOperation(
        Summary = "Get route draft by id",
        Description = "Get a route draft by its unique identifier",
        OperationId = "GetRouteDraftById")]
    [SwaggerResponse(StatusCodes.Status200OK, "The route draft was found", typeof(RouteDraftResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> GetRouteDraftById(int routeDraftId)
    {
        var user = GetCurrentUser();
        if (user?.OrganizationId == null) return Unauthorized();
        if (!IsPlanner(user)) return Forbid();
        var getRouteDraftByIdQuery = new GetRouteDraftByIdQuery(routeDraftId);
        var routeDraft = await routeQueryService.Handle(getRouteDraftByIdQuery);
        if (routeDraft is null || routeDraft.OrganizationId.Value != user.OrganizationId.Value)
            return NotFound();
        var resource = RouteDraftResourceFromEntityAssembler.ToResourceFromEntity(routeDraft);
        return Ok(resource);
    }

    /// <summary>
    /// Create a new route draft.
    /// </summary>
    /// <param name="resource">The create route draft resource.</param>
    /// <returns>The created route draft resource.</returns>
    [HttpPost]
    [SwaggerOperation(
        Summary = "Create a new route draft",
        Description = "Create a new editable route draft",
        OperationId = "CreateRouteDraft")]
    [SwaggerResponse(StatusCodes.Status201Created, "The route draft was created", typeof(RouteDraftResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "The route draft could not be created")]
    public async Task<IActionResult> CreateRouteDraft([FromBody] CreateRouteDraftResource resource)
    {
        var user = GetCurrentUser();
        if (user?.OrganizationId == null) return Unauthorized();
        if (!IsPlanner(user)) return Forbid();
        var createRouteDraftCommand =
            CreateRouteDraftCommandFromResourceAssembler.ToCommandFromResource(resource) with
            {
                OrganizationId = user.OrganizationId.Value
            };
        RouteDraftAggregate? routeDraft;
        try
        {
            routeDraft = await routeCommandService.Handle(createRouteDraftCommand);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
        if (routeDraft is null) return BadRequest();
        var routeDraftResource = RouteDraftResourceFromEntityAssembler.ToResourceFromEntity(routeDraft);
        return CreatedAtAction(nameof(GetRouteDraftById), new { routeDraftId = routeDraft.Id }, routeDraftResource);
    }

    /// <summary>
    /// Save changes to a route draft.
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <param name="resource">The save route draft changes resource.</param>
    /// <returns>The updated route draft resource.</returns>
    [HttpPut("{routeDraftId:int}")]
    [SwaggerOperation(
        Summary = "Save route draft changes",
        Description = "Save changes to an existing route draft",
        OperationId = "SaveRouteDraftChanges")]
    [SwaggerResponse(StatusCodes.Status200OK, "The route draft was updated", typeof(RouteDraftResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> SaveRouteDraftChanges(int routeDraftId, [FromBody] SaveRouteDraftChangesResource resource)
    {
        var access = await RequireOwnedDraft(routeDraftId);
        if (access is not null) return access;
        var command = SaveRouteDraftChangesCommandFromResourceAssembler.ToCommandFromResource(routeDraftId, resource);
        return await RunDraftUpdate(() => routeCommandService.Handle(command));
    }

    /// <summary>
    /// Delete a route draft.
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <returns>No content.</returns>
    [HttpDelete("{routeDraftId:int}")]
    [SwaggerOperation(
        Summary = "Delete route draft",
        Description = "Delete a route draft",
        OperationId = "DeleteRouteDraft")]
    [SwaggerResponse(StatusCodes.Status204NoContent, "The route draft was deleted")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> DeleteRouteDraft(int routeDraftId)
    {
        var access = await RequireOwnedDraft(routeDraftId);
        if (access is not null) return access;
        var deleteRouteDraftCommand = new DeleteRouteDraftCommand(routeDraftId);
        var result = await routeCommandService.Handle(deleteRouteDraftCommand);
        if (!result) return NotFound();
        return NoContent();
    }

    /// <summary>
    /// Update route draft status (e.g., publish).
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <param name="resource">The update status resource.</param>
    /// <returns>The published route if status is "published".</returns>
    [HttpPatch("{routeDraftId:int}/status")]
    [SwaggerOperation(
        Summary = "Update route draft status",
        Description = "Update route draft status. Use 'published' to publish the route draft",
        OperationId = "UpdateRouteDraftStatus")]
    [SwaggerResponse(StatusCodes.Status200OK, "The status was updated", typeof(RouteResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "Invalid status provided")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> UpdateRouteDraftStatus(int routeDraftId, [FromBody] UpdateRouteDraftStatusResource resource)
    {
        var access = await RequireOwnedDraft(routeDraftId);
        if (access is not null) return access;
        if (resource.Status.Equals("published", StringComparison.OrdinalIgnoreCase))
        {
            var publishRouteCommand = new PublishRouteCommand(routeDraftId);
            var route = await routeCommandService.Handle(publishRouteCommand);
            if (route is null) return BadRequest();
            var routeResource = RouteResourceFromEntityAssembler.ToResourceFromEntity(route);
            return Ok(routeResource);
        }

        return BadRequest("Invalid status. Valid values: 'published'");
    }

    /// <summary>
    /// Add a location to a route draft.
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <param name="resource">The add location resource.</param>
    /// <returns>The updated route draft resource.</returns>
    [HttpPost("{routeDraftId:int}/locations")]
    [SwaggerOperation(
        Summary = "Add location to route draft",
        Description = "Add a location to a route draft's delivery list",
        OperationId = "AddLocationToRoute")]
    [SwaggerResponse(StatusCodes.Status200OK, "The location was added", typeof(RouteDraftResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "The location could not be added")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> AddLocationToRoute(int routeDraftId, [FromBody] AddLocationToRouteResource resource)
    {
        var access = await RequireOwnedDraft(routeDraftId);
        if (access is not null) return access;
        var command = new AddLocationToRouteCommand(routeDraftId, resource.LocationId);
        return await RunDraftUpdate(() => routeCommandService.Handle(command), nullIsBadRequest: true);
    }

    /// <summary>
    /// Assign a team member to a route draft.
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <param name="resource">The assign member resource.</param>
    /// <returns>The updated route draft resource.</returns>
    [HttpPost("{routeDraftId:int}/team-members")]
    [SwaggerOperation(
        Summary = "Assign team member to route draft",
        Description = "Assign a team member to a route draft",
        OperationId = "AssignMemberToVehicleTeam")]
    [SwaggerResponse(StatusCodes.Status200OK, "The team member was assigned", typeof(RouteDraftResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "The team member could not be assigned")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> AssignMemberToVehicleTeam(int routeDraftId, [FromBody] AssignMemberToVehicleTeamResource resource)
    {
        var access = await RequireOwnedDraft(routeDraftId);
        if (access is not null) return access;
        var command = new AssignMemberToVehicleTeamCommand(routeDraftId, resource.UserId);
        return await RunDraftUpdate(() => routeCommandService.Handle(command), nullIsBadRequest: true);
    }

    /// <summary>
    /// Assign a vehicle to a route draft.
    /// </summary>
    /// <param name="routeDraftId">The route draft identifier.</param>
    /// <param name="resource">The assign vehicle resource.</param>
    /// <returns>The updated route draft resource.</returns>
    [HttpPatch("{routeDraftId:int}/vehicle")]
    [SwaggerOperation(
        Summary = "Assign vehicle to route draft",
        Description = "Assign a vehicle to a route draft",
        OperationId = "AssignVehicleToRoute")]
    [SwaggerResponse(StatusCodes.Status200OK, "The vehicle was assigned", typeof(RouteDraftResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The route draft was not found")]
    public async Task<IActionResult> AssignVehicleToRoute(int routeDraftId, [FromBody] AssignVehicleToRouteResource resource)
    {
        var access = await RequireOwnedDraft(routeDraftId);
        if (access is not null) return access;
        var command = new AssignVehicleToRouteCommand(routeDraftId, resource.VehicleId);
        return await RunDraftUpdate(() => routeCommandService.Handle(command));
    }

    private User? GetCurrentUser() => HttpContext.Items["User"] as User;

    private static bool IsPlanner(User user) =>
        user.Role is UserRole.Administrator or UserRole.Coordinator;

    private async Task<IActionResult?> RequireOwnedDraft(int routeDraftId)
    {
        var user = GetCurrentUser();
        if (user?.OrganizationId == null) return Unauthorized();
        if (!IsPlanner(user)) return Forbid();

        var draft = await routeQueryService.Handle(new GetRouteDraftByIdQuery(routeDraftId));
        return draft is null || draft.OrganizationId.Value != user.OrganizationId.Value
            ? NotFound()
            : null;
    }

    private async Task<IActionResult> RunDraftUpdate(
        Func<Task<RouteDraftAggregate?>> update,
        bool nullIsBadRequest = false)
    {
        try
        {
            var draft = await update();
            if (draft is null) return nullIsBadRequest ? BadRequest() : NotFound();
            return Ok(RouteDraftResourceFromEntityAssembler.ToResourceFromEntity(draft));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }
}