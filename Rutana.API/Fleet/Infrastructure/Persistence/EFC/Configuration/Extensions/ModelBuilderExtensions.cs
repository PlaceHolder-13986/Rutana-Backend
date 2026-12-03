using Microsoft.EntityFrameworkCore;
using Rutana.API.Fleet.Domain.Model.Aggregates;
using Rutana.API.Shared.Domain.Model.ValueObjects;
using Rutana.API.Suscriptions.Domain.Model.Aggregates;
using Rutana.API.Fleet.Domain.Model.Aggregates;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Text.Json;

namespace Rutana.API.Fleet.Infrastructure.Persistence.EFC.Configuration.Extensions;

/// <summary>
/// Model builder extensions for Fleet bounded context.
/// </summary>
public static class ModelBuilderExtensions
{
    /// <summary>
    /// Applies the Fleet context configuration to the model builder.
    /// </summary>
    /// <param name="builder">The model builder.</param>
    public static void ApplyFleetConfiguration(this ModelBuilder builder)
    {
        var vehicle = builder.Entity<Vehicle>();

        vehicle.HasKey(v => v.Id);
        vehicle.Property(v => v.Id)
       .IsRequired()
       .ValueGeneratedOnAdd();

// Plate
var plate = vehicle.OwnsOne(v => v.Plate);
plate.WithOwner().HasForeignKey("Id");
plate.Property(p => p.Value)
     .HasColumnName("Plate")
     .IsRequired()
     .HasMaxLength(20);

// OrganizationId as property with conversion (not owned type, since it's a foreign key)
vehicle.Property(v => v.OrganizationId)
       .HasConversion(
           id => id.Value,
           value => new OrganizationId(value))
       .HasColumnName("OrganizationId")
       .IsRequired();

// Capacity
var capacity = vehicle.OwnsOne(v => v.Capacity);
capacity.WithOwner().HasForeignKey("Id");
capacity.Property(c => c.Value)
        .HasColumnName("CapacityKg")
        .IsRequired()
        .HasColumnType("decimal(18,2)");

// Enum
vehicle.Property(v => v.State)
       .HasConversion<string>()
       .IsRequired()
       .HasMaxLength(20);

vehicle.Property(v => v.Type).IsRequired().HasMaxLength(100).HasDefaultValue("");
vehicle.Property(v => v.Brand).IsRequired().HasMaxLength(100).HasDefaultValue("");
vehicle.Property(v => v.Model).IsRequired().HasMaxLength(100).HasDefaultValue("");

// Relación con Organization
vehicle.HasOne<Organization>()
       .WithMany()
       .HasForeignKey(v => v.OrganizationId)
       .HasPrincipalKey(o => o.Id)
       .OnDelete(DeleteBehavior.Restrict);

        var team = builder.Entity<VehicleTeam>();
        team.ToTable("VehicleTeams");
        team.HasKey(item => item.Id);
        team.Property(item => item.Id).ValueGeneratedOnAdd();
        team.Property(item => item.OrganizationId)
            .HasConversion(
                id => id.Value,
                value => new OrganizationId(value))
            .IsRequired();
        team.Property(item => item.Name).IsRequired().HasMaxLength(150);
        team.Property(item => item.DriverUserId).IsRequired();
        team.Property(item => item.IsActive).IsRequired();
        var helpers = team.Property(item => item.HelperUserIds)
            .HasConversion(
                ids => JsonSerializer.Serialize(ids, (JsonSerializerOptions?)null),
                json => JsonSerializer.Deserialize<List<int>>(json, (JsonSerializerOptions?)null) ?? new List<int>());
        helpers.Metadata.SetValueComparer(new ValueComparer<List<int>>(
            (left, right) => left!.SequenceEqual(right!),
            value => value.Aggregate(0, (hash, id) => HashCode.Combine(hash, id)),
            value => value.ToList()));
        team.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(item => item.OrganizationId)
            .HasPrincipalKey(organization => organization.Id)
            .OnDelete(DeleteBehavior.Restrict);

    }
}
