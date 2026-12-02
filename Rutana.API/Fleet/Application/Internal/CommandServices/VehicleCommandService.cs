using Rutana.API.Fleet.Domain.Model.Aggregates;
using Rutana.API.Fleet.Domain.Model.Commands;
using Rutana.API.Fleet.Domain.Model.ValueObjects;
using Rutana.API.Fleet.Domain.Repositories;
using Rutana.API.Fleet.Domain.Services;
using Rutana.API.Shared.Domain.Repositories;

namespace Rutana.API.Fleet.Application.Internal.CommandServices;

/// <summary>
/// Vehicle command service implementation.
/// </summary>
/// <param name="vehicleRepository">The vehicle repository.</param>
/// <param name="unitOfWork">The unit of work.</param>
public class VehicleCommandService(
    IVehicleRepository vehicleRepository,
    IUnitOfWork unitOfWork) : IVehicleCommandService
{
    /// <inheritdoc />
    public async Task<Vehicle?> Handle(RegisterVehicleCommand command)
    {
        var plate = LicensePlate.Create(command.Plate);
        var organizationId = new Rutana.API.Shared.Domain.Model.ValueObjects.OrganizationId(
            command.OrganizationId);
        if (await vehicleRepository.ExistsByPlateAndOrganizationIdAsync(plate, organizationId))
            throw new InvalidOperationException("The license plate is already registered in this organization.");

        var vehicle = new Vehicle(command);
        await vehicleRepository.AddAsync(vehicle);
        await unitOfWork.CompleteAsync();
        return vehicle;
    }

    /// <inheritdoc />
    public async Task<Vehicle?> Handle(UpdateVehicleProfileCommand command)
    {
        var vehicle = await vehicleRepository.FindByIdAsync(command.VehicleId);
        if (vehicle is null) return null;

        var plate = LicensePlate.Create(command.Plate);
        var existingPlate = await vehicleRepository.FindByPlateAndOrganizationIdAsync(
            plate, vehicle.OrganizationId);
        if (existingPlate is not null && existingPlate.Id != vehicle.Id)
            throw new InvalidOperationException("The license plate is already registered in this organization.");

        vehicle.UpdateProfile(command);

        try
        {
            vehicleRepository.Update(vehicle);
            await unitOfWork.CompleteAsync();
            return vehicle;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<Vehicle?> Handle(UpdateVehicleStateCommand command)
    {
        var vehicle = await vehicleRepository.FindByIdAsync(command.VehicleId);
        if (vehicle is null) return null;

        try
        {
            vehicle.UpdateState(command);
            vehicleRepository.Update(vehicle);
            await unitOfWork.CompleteAsync();
            return vehicle;
        }
        catch (ArgumentException)
        {
            return null; // Invalid state
        }
        catch (InvalidOperationException)
        {
            return vehicle; // Already in that state, return vehicle anyway
        }
        catch (Exception)
        {
            return null;
        }
    }
}