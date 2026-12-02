using Rutana.API.CRM.Domain.Model.ValueObjects;

namespace Rutana.API.CRM.Domain.Model.Commands;

/// <summary>
/// Command to register a new location.
/// </summary>
/// <param name="ClientId">The client that owns the location.</param>
/// <param name="Address">The address of the location.</param>
/// <param name="Latitude">The latitude coordinate of the location.</param>
/// <param name="Longitude">The longitude coordinate of the location.</param>
/// <param name="Proximity">The proximity level of the location.</param>
public record RegisterLocationCommand(
    int ClientId,
    string Name,
    string Address,
    double? Latitude,
    double? Longitude,
    Proximity Proximity,
    string Department = "",
    string Province = "",
    string District = "",
    string Reference = "",
    string Contact = "",
    string Phone = "");