using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rutana.API.Fleet.Domain.Model.Aggregates;
using Rutana.API.Fleet.Interfaces.REST.Resources;
using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.IAM.Domain.Repositories;
using Rutana.API.Shared.Infrastructure.Persistence.EFC.Configuration;

namespace Rutana.API.Fleet.Interfaces.REST;

[ApiController]
[Route("api/v1/teams")]
public class FleetTeamsController(
    AppDbContext context,
    IUserRepository userRepository) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetTeams()
    {
        var actor = GetActor();
        if (actor?.OrganizationId is null) return Unauthorized();
        if (actor.Role == UserRole.Helper)
            return StatusCode(StatusCodes.Status403Forbidden);

        var teams = await context.Set<VehicleTeam>()
            .Where(team => team.OrganizationId == actor.OrganizationId)
            .ToListAsync();
        return Ok(teams.Select(ToResource));
    }

    [HttpPost]
    public async Task<IActionResult> CreateTeam([FromBody] SaveVehicleTeamResource resource)
    {
        var actor = GetActor();
        if (actor?.OrganizationId is null) return Unauthorized();
        if (actor.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);
        var invalidMember = await InvalidMemberAsync(actor, resource);
        if (invalidMember is not null)
            return BadRequest(new { message = invalidMember });

        var team = new VehicleTeam(
            actor.OrganizationId,
            resource.Name,
            resource.DriverUserId,
            resource.HelperUserIds,
            resource.IsActive);
        context.Add(team);
        await context.SaveChangesAsync();
        return StatusCode(StatusCodes.Status201Created, ToResource(team));
    }

    [HttpPut("{teamId:int}")]
    public async Task<IActionResult> UpdateTeam(
        int teamId,
        [FromBody] SaveVehicleTeamResource resource)
    {
        var actor = GetActor();
        if (actor?.OrganizationId is null) return Unauthorized();
        if (actor.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);
        var team = await context.Set<VehicleTeam>().FirstOrDefaultAsync(
            item => item.Id == teamId && item.OrganizationId == actor.OrganizationId);
        if (team is null) return NotFound();
        var invalidMember = await InvalidMemberAsync(actor, resource);
        if (invalidMember is not null)
            return BadRequest(new { message = invalidMember });

        team.Update(
            resource.Name,
            resource.DriverUserId,
            resource.HelperUserIds,
            resource.IsActive);
        await context.SaveChangesAsync();
        return Ok(ToResource(team));
    }

    [HttpPatch("{teamId:int}/status")]
    public async Task<IActionResult> UpdateTeamStatus(
        int teamId,
        [FromBody] UpdateVehicleTeamStatusResource resource)
    {
        var actor = GetActor();
        if (actor?.OrganizationId is null) return Unauthorized();
        if (actor.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);
        var team = await context.Set<VehicleTeam>().FirstOrDefaultAsync(
            item => item.Id == teamId && item.OrganizationId == actor.OrganizationId);
        if (team is null) return NotFound();
        team.Update(team.Name, team.DriverUserId, team.HelperUserIds, resource.IsActive);
        await context.SaveChangesAsync();
        return Ok(ToResource(team));
    }

    private async Task<string?> InvalidMemberAsync(
        User actor,
        SaveVehicleTeamResource resource)
    {
        if (string.IsNullOrWhiteSpace(resource.Name))
            return "Team name is required.";
        if (resource.HelperUserIds.Distinct().Count() != resource.HelperUserIds.Count ||
            resource.HelperUserIds.Contains(resource.DriverUserId))
            return "A team cannot contain duplicate members.";

        var users = await userRepository.FindByOrganizationIdAsync(actor.OrganizationId!);
        var byId = users.ToDictionary(user => user.Id);
        if (!byId.TryGetValue(resource.DriverUserId, out var driver) ||
            !driver.IsActive || driver.Role != UserRole.Driver)
            return "Choose an active driver from this organization.";
        foreach (var id in resource.HelperUserIds)
        {
            if (!byId.TryGetValue(id, out var helper) ||
                !helper.IsActive || helper.Role != UserRole.Helper)
                return "Choose active helpers from this organization.";
        }
        return null;
    }

    private static VehicleTeamResource ToResource(VehicleTeam team) =>
        new(
            team.Id,
            team.OrganizationId.Value,
            team.Name,
            team.DriverUserId,
            team.HelperUserIds.AsReadOnly(),
            team.IsActive);

    private User? GetActor() => HttpContext.Items["User"] as User;
}

public record UpdateVehicleTeamStatusResource(bool IsActive);
