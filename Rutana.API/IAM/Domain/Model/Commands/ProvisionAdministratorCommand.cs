namespace Rutana.API.IAM.Domain.Model.Commands;

public record ProvisionAdministratorCommand(
    string Name,
    string Surname,
    string Phone,
    string Email,
    string Password,
    string OrganizationName,
    string Ruc);
