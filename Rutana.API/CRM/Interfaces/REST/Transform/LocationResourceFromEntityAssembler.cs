using Rutana.API.CRM.Domain.Model.Aggregates;
using Rutana.API.CRM.Interfaces.REST.Resources;

namespace Rutana.API.CRM.Interfaces.REST.Transform;

/// <summary>
/// Assembler class to convert Location entity to LocationResource.
/// </summary>
public static class LocationResourceFromEntityAssembler
{
    /// <summary>
    /// Converts a Location entity to a LocationResource.
    /// </summary>
    /// <param name="location">The Location entity.</param>
    /// <returns>The LocationResource.</returns>
    public static LocationResource ToResourceFromEntity(Location location)
    {
        return new LocationResource(
            location.Id.Value,
            location.Name,
            location.Latitude is null ? null : double.Parse(
                location.Latitude.Value, System.Globalization.CultureInfo.InvariantCulture),
            location.Longitude is null ? null : double.Parse(
                location.Longitude.Value, System.Globalization.CultureInfo.InvariantCulture),
            location.Address.Value,
            location.Proximity.ToString().ToLowerInvariant(),
            location.IsEnabled,
            location.ClientId.Value,
            location.Department,
            location.Province,
            location.District,
            location.Reference,
            location.Contact,
            location.Phone
        );
    }

    /// <summary>
    /// Converts a Location entity with its Client to a LocationResource.
    /// Note: This overload is kept for backward compatibility but returns the same structure.
    /// </summary>
    /// <param name="location">The Location entity.</param>
    /// <param name="client">The Client entity that owns the location (not used in current structure).</param>
    /// <returns>The LocationResource.</returns>
    public static LocationResource ToResourceFromEntity(Location location, Client client)
    {
        return ToResourceFromEntity(location);
    }
}