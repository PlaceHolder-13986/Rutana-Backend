using Rutana.API.IAM.Domain.Model.Commands;
using Rutana.API.IAM.Domain.Model.Enums;
using Rutana.API.IAM.Interfaces.REST.Resources;
using System.ComponentModel.DataAnnotations;

namespace Rutana.API.IAM.Interfaces.REST.Transform;

public static class SignUpCommandFromResourceAssembler
{
    public static SignUpCommand ToCommandFromResource(SignUpResource resource)
    {
        var fullName = resource.FullName.Trim();
        if (string.IsNullOrWhiteSpace(fullName) ||
            string.IsNullOrWhiteSpace(resource.Company) ||
            string.IsNullOrWhiteSpace(resource.Ruc))
            throw new ArgumentException("Name, company and RUC are required.");
        if (string.IsNullOrWhiteSpace(resource.Email) ||
            !new EmailAddressAttribute().IsValid(resource.Email))
            throw new ArgumentException("A valid email address is required.");
        if (string.IsNullOrWhiteSpace(resource.Phone))
            throw new ArgumentException("Phone is required.");
        if (string.IsNullOrWhiteSpace(resource.Password) || resource.Password.Length < 6)
            throw new ArgumentException("Password must contain at least 6 characters.");

        var firstSpace = fullName.IndexOf(' ');
        var name = firstSpace < 0 ? fullName : fullName[..firstSpace];
        var surname = firstSpace < 0 ? string.Empty : fullName[(firstSpace + 1)..].Trim();

        return new SignUpCommand(
            name,
            surname,
            resource.Phone.Trim(),
            resource.Email.Trim().ToLowerInvariant(),
            resource.Password,
            UserRole.Driver,
            null,
            resource.Ruc.Trim()
        );
    }
}