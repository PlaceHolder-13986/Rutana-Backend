namespace Rutana.API.Fleet.Interfaces.REST.Resources;

public record SaveVehicleTeamResource(
    string Name,
    int DriverUserId,
    IReadOnlyList<int> HelperUserIds,
    bool IsActive = true);
