namespace Rutana.API.IAM.Interfaces.REST.Resources;

public record SignUpResource(
    string FullName,
    string Email,
    string Phone,
    string Password,
    string Company,
    string Ruc);