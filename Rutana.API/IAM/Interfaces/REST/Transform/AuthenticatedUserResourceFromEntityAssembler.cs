using Rutana.API.IAM.Domain.Model.Aggregates;
using Rutana.API.IAM.Interfaces.REST.Resources;
using Rutana.API.Suscriptions.Domain.Model.Aggregates;

namespace Rutana.API.IAM.Interfaces.REST.Transform;

public static class AuthenticatedUserResourceFromEntityAssembler
{
    public static AuthenticatedUserResource ToResourceFromEntity(
        User user,
        string token,
        Organization? organization)
    {
        return new AuthenticatedUserResource(
            user.Id, 
            user.Name, 
            user.Surname, 
            user.Phone,
            user.Email,
            token, 
            user.OrganizationId?.Value, 
            user.Role.ToString(),
            user.IsActive,
            organization?.Name.Value,
            organization?.Ruc.Value
        );
    }
}