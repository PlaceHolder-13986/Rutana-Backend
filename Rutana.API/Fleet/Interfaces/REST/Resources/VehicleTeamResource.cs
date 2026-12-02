namespace Rutana.API.Fleet.Interfaces.REST.Resources;

public record VehicleTeamResource(
    int Id,
    int OrganizationId,
    string Name,
    int DriverUserId,
    IReadOnlyList<int> HelperUserIds,
    bool IsActive);
