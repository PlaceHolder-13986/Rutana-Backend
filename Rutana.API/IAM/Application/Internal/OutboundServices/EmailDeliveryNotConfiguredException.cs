namespace Rutana.API.IAM.Application.Internal.OutboundServices;

public sealed class EmailDeliveryNotConfiguredException()
    : InvalidOperationException("Email delivery is not configured.");
