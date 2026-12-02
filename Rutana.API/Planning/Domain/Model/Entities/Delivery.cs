using Rutana.API.CRM.Domain.Model.ValueObjects;
using Rutana.API.Planning.Domain.Model.ValueObjects;

namespace Rutana.API.Planning.Domain.Model.Entities;

/// <summary>
/// Represents a delivery entity within a route.
/// </summary>
public class Delivery
{
    /// <summary>
    /// Default constructor for EF Core.
    /// </summary>
    public Delivery()
    {
        Id = new DeliveryId();
        LocationId = new LocationId();
        Status = DeliveryStatus.Pending;
        ExecutionDate = DateTime.UtcNow.Date;
        Product = "Entregas / Carga";
        PlannedQuantity = 10;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Delivery"/> class.
    /// </summary>
    /// <param name="locationId">The location identifier for this delivery.</param>
    /// <param name="executionDate">The execution date for this delivery.</param>
    public Delivery(
        LocationId locationId,
        DateTime executionDate,
        string product = "Entregas / Carga",
        int plannedQuantity = 10)
    {
        if (string.IsNullOrWhiteSpace(product) || plannedQuantity <= 0)
            throw new ArgumentException("Delivery product and planned quantity are required.");
        Id = new DeliveryId();
        LocationId = locationId;
        ExecutionDate = executionDate.Date; // Store only the date part
        Status = DeliveryStatus.Pending;
        RejectReason = null;
        RejectDetails = null;
        Product = product.Trim();
        PlannedQuantity = plannedQuantity;
        DeliveredQuantity = 0;
    }

    /// <summary>
    /// Gets the unique identifier of the delivery.
    /// </summary>
    public DeliveryId Id { get; private set; }

    /// <summary>
    /// Gets the location identifier where the delivery should be made.
    /// </summary>
    /// <remarks>
    /// References CRM bounded context (Location aggregate).
    /// </remarks>
    public LocationId LocationId { get; private set; }

    /// <summary>
    /// Gets the execution date for this delivery.
    /// </summary>
    /// <remarks>
    /// This date is used for planning and filtering deliveries by execution date.
    /// Only the date part is stored (time is ignored).
    /// </remarks>
    public DateTime ExecutionDate { get; private set; }

    /// <summary>
    /// Gets the current status of the delivery.
    /// </summary>
    public DeliveryStatus Status { get; private set; }

    /// <summary>
    /// Gets the reason for rejection if the delivery was rejected.
    /// </summary>
    public RejectReason? RejectReason { get; private set; }

    /// <summary>
    /// Gets additional details about the rejection.
    /// </summary>
    public string? RejectDetails { get; private set; }

    public string Product { get; private set; } = "Entregas / Carga";
    public int PlannedQuantity { get; private set; } = 10;
    public int DeliveredQuantity { get; private set; }

    /// <summary>
    /// Marks the delivery as in progress.
    /// </summary>
    public void MarkAsInProgress()
    {
        if (Status != DeliveryStatus.Pending)
            throw new InvalidOperationException("Only pending deliveries can be marked as in progress.");

        Status = DeliveryStatus.InProgress;
    }

    /// <summary>
    /// Marks the delivery as completed.
    /// </summary>
    public void MarkAsCompleted()
    {
        if (Status != DeliveryStatus.InProgress)
            throw new InvalidOperationException("Only in-progress deliveries can be marked as completed.");

        Status = DeliveryStatus.Completed;
        DeliveredQuantity = PlannedQuantity;
    }

    /// <summary>
    /// Marks the delivery as rejected with a reason and details.
    /// </summary>
    /// <param name="reason">The reason for rejection.</param>
    /// <param name="details">Additional details about the rejection.</param>
    public void MarkAsRejected(RejectReason reason, string? details = null)
    {
        if (Status != DeliveryStatus.InProgress)
            throw new InvalidOperationException("Only in-progress deliveries can be rejected.");

        Status = DeliveryStatus.Rejected;
        DeliveredQuantity = 0;
        RejectReason = reason;
        RejectDetails = details;
    }

    public void RecordResult(int deliveredQuantity, string reason)
    {
        if (Status != DeliveryStatus.InProgress)
            throw new InvalidOperationException("Only in-progress deliveries can be completed.");
        if (deliveredQuantity < 0 || deliveredQuantity > PlannedQuantity)
            throw new ArgumentOutOfRangeException(nameof(deliveredQuantity));
        if (deliveredQuantity < PlannedQuantity && string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required for partial or failed deliveries.");

        DeliveredQuantity = deliveredQuantity;
        RejectDetails = deliveredQuantity == PlannedQuantity ? null : reason.Trim();
        RejectReason = deliveredQuantity == PlannedQuantity
            ? null
            : Rutana.API.Planning.Domain.Model.ValueObjects.RejectReason.Other;
        Status = deliveredQuantity == PlannedQuantity
            ? DeliveryStatus.Completed
            : deliveredQuantity == 0
                ? DeliveryStatus.Rejected
                : DeliveryStatus.PartiallyCompleted;
    }
}