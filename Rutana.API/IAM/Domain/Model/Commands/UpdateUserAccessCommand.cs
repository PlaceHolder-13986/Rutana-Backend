namespace Rutana.API.IAM.Domain.Model.Commands;

public record UpdateUserAccessCommand(int UserId, bool IsActive);
