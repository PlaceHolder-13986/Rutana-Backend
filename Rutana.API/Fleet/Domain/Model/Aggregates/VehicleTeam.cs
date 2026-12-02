using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.Shared.Domain.Model.ValueObjects;

namespace Rutana.API.Fleet.Domain.Model.Aggregates;

public class VehicleTeam
{
    private VehicleTeam() { }

    public VehicleTeam(
        OrganizationId organizationId,
        string name,
        int driverUserId,
        IEnumerable<int> helperUserIds,
        bool isActive)
    {
        OrganizationId = organizationId;
        Name = name.Trim();
        DriverUserId = driverUserId;
        HelperUserIds = helperUserIds.Distinct().ToList();
        IsActive = isActive;
        Validate();
    }

    public int Id { get; private set; }
    public OrganizationId OrganizationId { get; private set; } = new(0);
    public string Name { get; private set; } = string.Empty;
    public int DriverUserId { get; private set; }
    public List<int> HelperUserIds { get; private set; } = [];
    public bool IsActive { get; private set; } = true;

    public void Update(
        string name,
        int driverUserId,
        IEnumerable<int> helperUserIds,
        bool isActive)
    {
        Name = name.Trim();
        DriverUserId = driverUserId;
        HelperUserIds = helperUserIds.Distinct().ToList();
        IsActive = isActive;
        Validate();
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Team name is required.");
        if (DriverUserId <= 0 || HelperUserIds.Any(id => id <= 0) ||
            HelperUserIds.Contains(DriverUserId))
            throw new ArgumentException("A team requires distinct, valid driver and helper accounts.");
    }
}
