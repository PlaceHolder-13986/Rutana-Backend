namespace Rutana.API.IAM.Domain.Model.Commands;

public record UpdateUserProfileCommand(int UserId, string Name, string Surname, string Phone);
