using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Rutana.API.CRM.Domain.Model.Queries;
using Rutana.API.CRM.Domain.Model.ValueObjects;
using Rutana.API.CRM.Domain.Services;
using Rutana.API.CRM.Interfaces.REST.Resources;
using Rutana.API.CRM.Interfaces.REST.Transform;
using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Enums;
using Swashbuckle.AspNetCore.Annotations;

namespace Rutana.API.CRM.Interfaces.REST;

/// <summary>
/// Locations controller for managing CRM locations.
/// </summary>
/// <param name="locationCommandService">The location command service.</param>
/// <param name="locationQueryService">The location query service.</param>
[ApiController]
[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[SwaggerTag("Available Location Endpoints")]
public class LocationsController(
    ILocationCommandService locationCommandService,
    ILocationQueryService locationQueryService,
    IClientQueryService clientQueryService) : ControllerBase
{
    /// <summary>
    /// Get all locations, optionally filtered by active status and client ID.
    /// </summary>
    /// <param name="isActive">Optional filter by active status.</param>
    /// <param name="clientId">Optional filter by client ID.</param>
    /// <returns>The list of locations.</returns>
    [HttpGet]
    [SwaggerOperation(
        Summary = "Get all locations",
        Description = "Get all locations, optionally filtered by active status and client ID with ?isActive=true/false&clientId={id}",
        OperationId = "GetAllLocations")]
    [SwaggerResponse(StatusCodes.Status200OK, "The list of locations", typeof(IEnumerable<LocationResource>))]
    public async Task<IActionResult> GetAllLocations([FromQuery] bool? isActive = null, [FromQuery] int? clientId = null)
    {
        var user = GetActor();
        if (user?.OrganizationId is null) return Unauthorized();
        if (user.Role == UserRole.Helper)
            return StatusCode(StatusCodes.Status403Forbidden);

        IEnumerable<Rutana.API.CRM.Domain.Model.Aggregates.Location> locations;
        if (clientId.HasValue)
        {
            var client = await clientQueryService.Handle(
                new GetClientByIdQuery(new ClientId(clientId.Value)));
            if (client is null) return NotFound();
            if (client.OrganizationId != user.OrganizationId)
                return StatusCode(StatusCodes.Status403Forbidden);
            locations = await locationQueryService.Handle(
                new GetLocationsByClientIdQuery(new ClientId(clientId.Value)));
            if (isActive.HasValue)
                locations = locations.Where(location => location.IsEnabled == isActive.Value);
        }
        else
        {
            var clients = await clientQueryService.Handle(
                new GetClientsByOrganizationIdQuery(user.OrganizationId.Value));
            var result = new List<Rutana.API.CRM.Domain.Model.Aggregates.Location>();
            foreach (var client in clients)
            {
                var clientLocations = await locationQueryService.Handle(
                    new GetLocationsByClientIdQuery(client.Id));
                result.AddRange(clientLocations.Where(location =>
                    !isActive.HasValue || location.IsEnabled == isActive.Value));
            }
            locations = result;
        }
        var resources = locations.Select(location => 
            LocationResourceFromEntityAssembler.ToResourceFromEntity(location));
        return Ok(resources);
    }

    /// <summary>
    /// Get location by id, optionally including client.
    /// </summary>
    /// <param name="locationId">The location identifier.</param>
    /// <param name="include">Optional parameter to include related data (e.g., 'client').</param>
    /// <returns>The location resource.</returns>
    [HttpGet("{locationId:int}")]
    [SwaggerOperation(
        Summary = "Get location by id",
        Description = "Get a location by its unique identifier, optionally including client with ?include=client",
        OperationId = "GetLocationById")]
    [SwaggerResponse(StatusCodes.Status200OK, "The location was found", typeof(LocationResource))]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The location was not found")]
    public async Task<IActionResult> GetLocationById(int locationId, [FromQuery] string? include = null)
    {
        var user = GetActor();
        if (user?.OrganizationId is null) return Unauthorized();
        if (user.Role == UserRole.Helper)
            return StatusCode(StatusCodes.Status403Forbidden);
        var locationIdVo = new LocationId(locationId);
        var getLocationByIdQuery = new GetLocationByIdQuery(locationIdVo);
        var location = await locationQueryService.Handle(getLocationByIdQuery);
        if (location is null) return NotFound();
        var client = await clientQueryService.Handle(
            new GetClientByIdQuery(location.ClientId));
        if (client is null) return NotFound();
        if (client.OrganizationId != user.OrganizationId)
            return StatusCode(StatusCodes.Status403Forbidden);
        
        // Note: Currently LocationResource always includes ClientId, so include=client doesn't change the response
        // This is kept for API consistency with the frontend expectations
        var resource = LocationResourceFromEntityAssembler.ToResourceFromEntity(location);
        return Ok(resource);
    }

    /// <summary>
    /// Register a new location.
    /// </summary>
    /// <param name="resource">The register location resource.</param>
    /// <returns>The created location resource.</returns>
    [HttpPost]
    [SwaggerOperation(
        Summary = "Register a new location",
        Description = "Register a new location for a client",
        OperationId = "RegisterLocation")]
    [SwaggerResponse(StatusCodes.Status201Created, "The location was created", typeof(LocationResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "The location could not be created")]
    public async Task<IActionResult> RegisterLocation([FromBody] RegisterLocationResource resource)
    {
        var user = GetActor();
        if (user?.OrganizationId is null) return Unauthorized();
        if (user.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);
        var client = await clientQueryService.Handle(
            new GetClientByIdQuery(new ClientId(resource.ClientId)));
        if (client is null) return NotFound();
        if (client.OrganizationId != user.OrganizationId)
            return StatusCode(StatusCodes.Status403Forbidden);

        var registerLocationCommand = RegisterLocationCommandFromResourceAssembler.ToCommandFromResource(resource);
        var location = await locationCommandService.Handle(registerLocationCommand);
        if (location is null) return BadRequest();
        
        //  Usar sobrecarga sin Client
        var locationResource = LocationResourceFromEntityAssembler.ToResourceFromEntity(location);
        return CreatedAtAction(nameof(GetLocationById), new { locationId = location.Id.Value }, locationResource);
    }

    /// <summary>
    /// Update a location.
    /// </summary>
    /// <param name="locationId">The location identifier.</param>
    /// <param name="resource">The update location resource.</param>
    /// <returns>The updated location resource.</returns>
    [HttpPut("{locationId:int}")]
    [SwaggerOperation(
        Summary = "Update a location",
        Description = "Update a location's information",
        OperationId = "UpdateLocation")]
    [SwaggerResponse(StatusCodes.Status200OK, "The location was updated", typeof(LocationResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "The location could not be updated")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The location was not found")]
    public async Task<IActionResult> UpdateLocation(int locationId, [FromBody] UpdateLocationResource resource)
    {
        var user = GetActor();
        if (user?.OrganizationId is null) return Unauthorized();
        if (user.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);
        if (resource.Id != locationId)
            return BadRequest("Location ID in URL does not match the resource ID.");

        var existing = await locationQueryService.Handle(
            new GetLocationByIdQuery(new LocationId(locationId)));
        if (existing is null) return NotFound();
        var existingClient = await clientQueryService.Handle(
            new GetClientByIdQuery(existing.ClientId));
        if (existingClient is null) return NotFound();
        var newClient = await clientQueryService.Handle(
            new GetClientByIdQuery(new ClientId(resource.ClientId)));
        if (newClient is null) return NotFound();
        if (existingClient.OrganizationId != user.OrganizationId ||
            newClient.OrganizationId != user.OrganizationId)
            return StatusCode(StatusCodes.Status403Forbidden);

        var updateLocationCommand = UpdateLocationCommandFromResourceAssembler.ToCommandFromResource(resource);
        var location = await locationCommandService.Handle(updateLocationCommand);
        if (location is null) return NotFound();
        var locationResource = LocationResourceFromEntityAssembler.ToResourceFromEntity(location);
        return Ok(locationResource);
    }

    /// <summary>
    /// Update a location's status.
    /// </summary>
    /// <param name="locationId">The location identifier.</param>
    /// <param name="resource">The update location status resource.</param>
    /// <returns>The updated location resource.</returns>
    [HttpPatch("{locationId:int}/status")]
    [SwaggerOperation(
        Summary = "Update location status",
        Description = "Update a location's status (activate/deactivate)",
        OperationId = "UpdateLocationStatus")]
    [SwaggerResponse(StatusCodes.Status200OK, "The location status was updated", typeof(LocationResource))]
    [SwaggerResponse(StatusCodes.Status400BadRequest, "Invalid status provided")]
    [SwaggerResponse(StatusCodes.Status404NotFound, "The location was not found")]
    public async Task<IActionResult> UpdateLocationStatus(int locationId, [FromBody] UpdateLocationStatusResource resource)
    {
        var user = GetActor();
        if (user?.OrganizationId is null) return Unauthorized();
        if (user.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);
        var existingLocation = await locationQueryService.Handle(
            new GetLocationByIdQuery(new LocationId(locationId)));
        if (existingLocation is null) return NotFound();
        var client = await clientQueryService.Handle(new GetClientByIdQuery(existingLocation.ClientId));
        if (client is null) return NotFound();
        if (client.OrganizationId != user.OrganizationId)
            return StatusCode(StatusCodes.Status403Forbidden);

        var updateLocationStateCommand = UpdateLocationStatusCommandFromResourceAssembler.ToCommandFromResource(locationId, resource);
        var updatedLocation = await locationCommandService.Handle(updateLocationStateCommand);
        if (updatedLocation is null) return NotFound();
        var locationResource = LocationResourceFromEntityAssembler.ToResourceFromEntity(updatedLocation);
        return Ok(locationResource);
    }

    private User? GetActor() => HttpContext.Items["User"] as User;
}