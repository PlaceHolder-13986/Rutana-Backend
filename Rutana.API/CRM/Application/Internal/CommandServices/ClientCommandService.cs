using Microsoft.EntityFrameworkCore;
using Rutana.API.CRM.Domain.Model.Aggregates;
using Rutana.API.CRM.Domain.Model.Commands;
using Rutana.API.CRM.Domain.Repositories;
using Rutana.API.CRM.Domain.Services;
using Rutana.API.Shared.Domain.Repositories;
using Rutana.API.Shared.Infrastructure.Persistence.EFC.Configuration;

namespace Rutana.API.CRM.Application.Internal.CommandServices;

/// <summary>
/// Client command service implementation.
/// </summary>
/// <param name="clientRepository">The client repository.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="context">The database context.</param>
public class ClientCommandService(
    IClientRepository clientRepository,
    IUnitOfWork unitOfWork,
    AppDbContext context) : IClientCommandService
{
    /// <inheritdoc />
    public async Task<Client?> Handle(RegisterClientCommand command)
    {
        ValidateMobileProfile(command.CompanyName, command.Ruc, command.Email);

        // Verificar si ya existe un cliente con el mismo nombre en la organización
        var exists = await clientRepository.ExistsByCompanyNameAndOrganizationIdAsync(
            command.CompanyName, 
            command.OrganizationId);
        
        if (exists)
            throw new InvalidOperationException(
                $"A client with company name '{command.CompanyName}' already exists in this organization.");

        var clients = await clientRepository.FindByOrganizationIdAsync(command.OrganizationId);
        if (clients.Any(client => client.Ruc == command.Ruc.Trim()))
            throw new InvalidOperationException("This RUC is already registered in the organization.");

        var client = new Client(command);
        await clientRepository.AddAsync(client);
        await unitOfWork.CompleteAsync();
        
        // After SaveChanges, update the ClientId with the generated value
        await context.Entry(client).ReloadAsync();
        
        return client;
    }

    /// <inheritdoc />
    public async Task<Client?> Handle(UpdateClientStateCommand command)
    {
        var client = await clientRepository.FindByIdAsync(command.ClientId.Value);
        if (client is null)
            return null;

        try
        {
            client.UpdateState(command);
            clientRepository.Update(client);
            await unitOfWork.CompleteAsync();
            return client;
        }
        catch (ArgumentException)
        {
            return null; // Invalid state
        }
        catch (InvalidOperationException)
        {
            return client; // Already in that state, return client anyway
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<Client?> Handle(UpdateClientCommand command)
    {
        var client = await clientRepository.FindByIdAsync(command.ClientId.Value);
        if (client is null)
            return null;

        ValidateMobileProfile(command.CompanyName, command.Ruc, command.Email);
        var clients = await clientRepository.FindByOrganizationIdAsync(client.OrganizationId.Value);
        if (clients.Any(existing =>
                existing.Id != client.Id &&
                existing.Ruc == command.Ruc.Trim()))
            throw new InvalidOperationException("This RUC is already registered in the organization.");

        try
        {
            client.Update(command);
            clientRepository.Update(client);
            await unitOfWork.CompleteAsync();
            return client;
        }
        catch (Exception)
        {
            return null;
        }

        private static void ValidateMobileProfile(string companyName, string ruc, string email)
        {
            if (string.IsNullOrWhiteSpace(companyName) ||
                !System.Text.RegularExpressions.Regex.IsMatch(ruc.Trim(), @"^\d{11}$") ||
                (!string.IsNullOrWhiteSpace(email) &&
                 !System.Text.RegularExpressions.Regex.IsMatch(
                     email.Trim(), @"^[^\s@]+@[^\s@]+\.[^\s@]+$")))
                throw new ArgumentException("Revisa el nombre, el formato del RUC y el correo.");
        }
    }
}