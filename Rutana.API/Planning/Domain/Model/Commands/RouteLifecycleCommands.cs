namespace Rutana.API.Planning.Domain.Model.Commands;

public record ConfirmRouteLoadCommand(int RouteId);

public record DispatchRouteCommand(int RouteId);

public record StartRouteCommand(int RouteId);

public record RecordDeliveryResultCommand(
    int RouteId,
    int DeliveryId,
    int DeliveredQuantity,
    string Reason);

public record CompleteRouteCommand(int RouteId, string PendingResolution);
