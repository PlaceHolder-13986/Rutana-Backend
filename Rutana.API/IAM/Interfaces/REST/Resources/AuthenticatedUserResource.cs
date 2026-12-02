namespace Rutana.API.IAM.Interfaces.REST.Resources;

public record AuthenticatedUserResource(
    int Id, 
    string Name, 
    string Surname, 
    string Phone,
    string Email,
    string Token, 
    int? OrganizationId, 
    string Role,
    bool IsActive,
    string? Company,
    string? Ruc
);