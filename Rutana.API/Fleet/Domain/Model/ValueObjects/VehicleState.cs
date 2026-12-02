namespace Rutana.API.Fleet.Domain.Model.ValueObjects;

/// <summary>
/// Represents the state of a vehicle.
/// </summary>
public enum VehicleState
{
    /// <summary>
    /// Vehicle is enabled and available for routes.
    /// </summary>
    Enabled,
    
    /// <summary>
    /// Vehicle is disabled and not available for routes.
    /// </summary>
    Disabled,

    /// <summary>
    /// Vehicle is undergoing maintenance.
    /// </summary>
    Maintenance,

    /// <summary>
    /// Vehicle is inactive and not available for routes.
    /// </summary>
    Inactive
}