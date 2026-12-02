namespace Rutana.API.Planning.Interfaces.REST.Resources;

public record RecordDeliveryResultResource(int DeliveredQuantity, string Reason);

public record CompleteRouteResource(string PendingResolution);
