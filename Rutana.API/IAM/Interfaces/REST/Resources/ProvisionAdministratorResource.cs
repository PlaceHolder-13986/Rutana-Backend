namespace Rutana.API.IAM.Interfaces.REST.Resources;

public record ProvisionAdministratorResource(
    string Name,
    string Surname,
    string Phone,
    string Email,
    string Password,
    string OrganizationName,
    string Ruc);
