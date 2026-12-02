using Rutana.API.CRM.Domain.Model.ValueObjects;
using Rutana.API.Fleet.Domain.Model.ValueObjects;
using Rutana.API.IAM.Domain.Model.ValueObject;
using Rutana.API.Planning.Application.Internal.OutboundServices;
using Rutana.API.Planning.Domain.Model.Commands;
using Rutana.API.Planning.Domain.Repositories;
using Rutana.API.Planning.Domain.Services;
using Rutana.API.Shared.Domain.Repositories;
using RouteDraftAggregate = Rutana.API.Planning.Domain.Model.Aggregates.RouteDraft;
using RouteAggregate = Rutana.API.Planning.Domain.Model.Aggregates.Route;

namespace Rutana.API.Planning.Application.Internal.CommandServices;

/// <summary>
/// Route command service implementation.
/// Handles all commands related to route and route draft management.
/// </summary>
/// <param name="routeDraftRepository">The route draft repository.</param>
/// <param name="routeRepository">The route repository.</param>
/// <param name="fleetService">The fleet outbound service for vehicle validation.</param>
/// <param name="crmService">The CRM outbound service for location validation.</param>
/// <param name="iamService">The IAM outbound service for user validation.</param>
/// <param name="unitOfWork">The unit of work for transaction management.</param>
public class RouteCommandService(
    IRouteDraftRepository routeDraftRepository,
    IRouteRepository routeRepository,
    IFleetService fleetService,
    ICrmService crmService,
    IIamService iamService,
    IUnitOfWork unitOfWork)
    : IRouteCommandService
{
    /// <inheritdoc />
    public async Task<RouteDraftAggregate?> Handle(CreateRouteDraftCommand command)
    {
        // Create the new route draft
        var routeDraft = RouteDraftAggregate.Create(command);
        
        // Add to repository
        await routeDraftRepository.AddAsync(routeDraft);
        
        // Save changes
        await unitOfWork.CompleteAsync();

        return routeDraft;
    }

    /// <inheritdoc />
    public async Task<RouteDraftAggregate?> Handle(SaveRouteDraftChangesCommand command)
    {
        // Find the route draft
        var routeDraft = await routeDraftRepository.FindByIdAsync(command.RouteDraftId);
        
        if (routeDraft == null)
            return null;

        // Validate vehicle if provided
        if (command.VehicleId.HasValue)
        {
            await ValidateVehicle(command.VehicleId.Value, routeDraft.OrganizationId.Value);
        }

        // Validate locations if provided
        var locationIds = command.Deliveries?.Select(item => item.LocationId).ToList()
            ?? command.LocationIds;
        if (locationIds != null && locationIds.Any())
        {
            foreach (var locationId in locationIds)
                await ValidateLocation(locationId, routeDraft.OrganizationId.Value);
        }

        // Validate team members if provided
        if (command.TeamMemberIds != null && command.TeamMemberIds.Any())
        {
            foreach (var userId in command.TeamMemberIds)
                await ValidateTeamMember(userId, routeDraft.OrganizationId.Value);
        }

        // Apply changes to the draft
        routeDraft.ApplyChanges(command);
        
        // Update repository
        routeDraftRepository.Update(routeDraft);
        
        // Save changes
        await unitOfWork.CompleteAsync();

        return routeDraft;
    }

    /// <inheritdoc />
    public async Task<RouteAggregate?> Handle(PublishRouteCommand command)
    {
        // Find the route draft
        var routeDraft = await routeDraftRepository.FindByIdAsync(command.RouteDraftId);
        
        if (routeDraft == null)
            return null;

        try
        {
            // Validate vehicle before publishing
            if (routeDraft.VehicleId != null)
            {
                await ValidateVehicle(routeDraft.VehicleId.Value, routeDraft.OrganizationId.Value);
            }

            // Validate all locations before publishing
            foreach (var delivery in routeDraft.Deliveries)
            {
                await ValidateLocation(delivery.LocationId.Value, routeDraft.OrganizationId.Value);
            }

            // Validate all team members before publishing
            foreach (var member in routeDraft.TeamMembers)
                await ValidateTeamMember(member.UserId.Id, routeDraft.OrganizationId.Value);

            var assignedRoles = await Task.WhenAll(routeDraft.TeamMembers.Select(
                member => iamService.GetRoleByUserIdAsync(member.UserId.Id)));
            if (assignedRoles.Count(role => role == "Driver") != 1)
                throw new InvalidOperationException("A route must have exactly one assigned driver.");

            // Create route from draft (this validates the draft structure)
            var route = RouteAggregate.FromDraft(routeDraft);
            
            // Add route to repository
            await routeRepository.AddAsync(route);
            
            // Remove the draft (it's now published)
            routeDraftRepository.Remove(routeDraft);
            
            // Save changes
            await unitOfWork.CompleteAsync();

            return route;
        }
        catch (InvalidOperationException)
        {
            // Validation failed
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<bool> Handle(DeleteRouteDraftCommand command)
    {
        // Find the route draft
        var routeDraft = await routeDraftRepository.FindByIdAsync(command.RouteDraftId);
        
        if (routeDraft == null)
            return false;

        // Remove from repository
        routeDraftRepository.Remove(routeDraft);
        
        // Save changes
        await unitOfWork.CompleteAsync();

        return true;
    }

    /// <inheritdoc />
    public async Task<RouteDraftAggregate?> Handle(AddLocationToRouteCommand command)
    {
        // Find the route draft
        var routeDraft = await routeDraftRepository.FindByIdAsync(command.RouteDraftId);
        
        if (routeDraft == null)
            return null;

        // Validate location exists
        await ValidateLocation(command.LocationId, routeDraft.OrganizationId.Value);

        try
        {
            // Add location to the draft
            var locationId = new LocationId(command.LocationId);
            routeDraft.AddLocation(locationId);
            
            // Update repository
            routeDraftRepository.Update(routeDraft);
            
            // Save changes
            await unitOfWork.CompleteAsync();

            return routeDraft;
        }
        catch (InvalidOperationException)
        {
            // Location already exists in route
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<RouteDraftAggregate?> Handle(AssignMemberToVehicleTeamCommand command)
    {
        // Find the route draft
        var routeDraft = await routeDraftRepository.FindByIdAsync(command.RouteDraftId);
        
        if (routeDraft == null)
            return null;

        // Validate user exists
        await ValidateTeamMember(command.UserId, routeDraft.OrganizationId.Value);

        try
        {
            // Assign member to the draft
            var userId = new UserId(command.UserId);
            routeDraft.AssignMember(userId);
            
            // Update repository
            routeDraftRepository.Update(routeDraft);
            
            // Save changes
            await unitOfWork.CompleteAsync();

            return routeDraft;
        }
        catch (InvalidOperationException)
        {
            // User already assigned to route
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<RouteDraftAggregate?> Handle(AssignVehicleToRouteCommand command)
    {
        // Find the route draft
        var routeDraft = await routeDraftRepository.FindByIdAsync(command.RouteDraftId);
        
        if (routeDraft == null)
            return null;

        // Validate vehicle exists
        await ValidateVehicle(command.VehicleId, routeDraft.OrganizationId.Value);

        // Assign vehicle to the draft
        var vehicleId = new VehicleId(command.VehicleId);
        routeDraft.AssignVehicle(vehicleId);
        
        // Update repository
        routeDraftRepository.Update(routeDraft);
        
        // Save changes
        await unitOfWork.CompleteAsync();

        return routeDraft;
    }

    private async Task ValidateVehicle(int vehicleId, int organizationId)
    {
        if (!await fleetService.ExistsVehicleByIdAsync(vehicleId))
            throw new InvalidOperationException($"Vehicle with id {vehicleId} does not exist.");
        if (!await fleetService.IsVehicleEnabledAsync(vehicleId))
            throw new InvalidOperationException($"Vehicle with id {vehicleId} is not enabled.");
        if (await fleetService.GetOrganizationIdByVehicleIdAsync(vehicleId) != organizationId)
            throw new InvalidOperationException("The selected vehicle does not belong to this organization.");
    }

    private async Task ValidateLocation(int locationId, int organizationId)
    {
        if (!await crmService.ExistsLocationByIdAsync(locationId))
            throw new InvalidOperationException($"Location with id {locationId} does not exist.");
        if (!await crmService.IsLocationEnabledAsync(locationId))
            throw new InvalidOperationException($"Location with id {locationId} is not enabled.");

        var organizationLocations = await crmService.GetLocationsByOrganizationIdAsync(
            organizationId, onlyEnabled: true);
        if (!organizationLocations.Any(location => location.Id.Value == locationId))
            throw new InvalidOperationException("The selected location does not belong to this organization.");
    }

    private async Task ValidateTeamMember(int userId, int organizationId)
    {
        if (!await iamService.ExistsUserByIdAsync(userId))
            throw new InvalidOperationException($"User with id {userId} does not exist.");
        if (await iamService.GetOrganizationIdByUserIdAsync(userId) != organizationId)
            throw new InvalidOperationException("The selected team member does not belong to this organization.");
        if (!await iamService.IsUserActiveByIdAsync(userId))
            throw new InvalidOperationException("Inactive users cannot be assigned to a route.");

        var role = await iamService.GetRoleByUserIdAsync(userId);
        if (role is not ("Driver" or "Helper"))
            throw new InvalidOperationException("Only Drivers and Helpers can be assigned to a route.");
    }

    public Task<RouteAggregate?> Handle(ConfirmRouteLoadCommand command) =>
        UpdateRoute(command.RouteId, route => route.ConfirmLoad());

    public Task<RouteAggregate?> Handle(DispatchRouteCommand command) =>
        UpdateRoute(command.RouteId, route => route.Dispatch());

    public Task<RouteAggregate?> Handle(StartRouteCommand command) =>
        UpdateRoute(command.RouteId, route => route.Start());

    public Task<RouteAggregate?> Handle(RecordDeliveryResultCommand command) =>
        UpdateRoute(command.RouteId, route =>
            route.RecordDeliveryResult(command.DeliveryId, command.DeliveredQuantity, command.Reason));

    public Task<RouteAggregate?> Handle(CompleteRouteCommand command) =>
        UpdateRoute(command.RouteId, route => route.Complete(command.PendingResolution));

    private async Task<RouteAggregate?> UpdateRoute(int routeId, Action<RouteAggregate> update)
    {
        var route = await routeRepository.FindByIdAsync(routeId);
        if (route is null) return null;

        update(route);
        routeRepository.Update(route);
        await unitOfWork.CompleteAsync();
        return route;
    }
}