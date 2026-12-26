using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Fleet
{
    public interface IVehicleService
    {
        Task<PagedResult<VehicleDto>> GetAllAsync(VehicleListQuery query);
        Task<VehicleDto?> GetByIdAsync(Guid id);
        Task<VehicleDto> CreateAsync(CreateVehicleRequest request);
        Task<VehicleDto> UpdateAsync(Guid id, VehicleInput request);
        Task UpdateStatusAsync(Guid id, string statusCode);
        Task ArchiveAsync(Guid id);
    }

    public sealed class VehicleService : IVehicleService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IRentalContractService _rentals;
        private readonly IAuditTrail _audit;

        public VehicleService(AppDbContext db, ILookupValidator lookups, IRentalContractService rentals, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _rentals = rentals;
            _audit = audit;
        }

        private IQueryable<VehicleDto> Project(IQueryable<Vehicle> vehicles) =>
            from v in vehicles
            join o in _db.Set<VehicleOdometerView>() on v.VehicleId equals o.VehicleId
            select new VehicleDto(
                v.VehicleId, v.RegistrationNumber, v.VehicleTypeCode, v.OwnershipTypeCode, v.Model, v.PurchaseDate,
                v.OpeningOdometer, o.CurrentOdometer, v.VehicleStatusCode, v.Notes, v.CreatedAt,
                v.RentalContracts.Where(r => r.ReleasedOn == null)
                    .Select(r => new ActiveRentalDto(r.RentalContractId, r.Owner!.FullName, r.Owner.Phone))
                    .FirstOrDefault());

        public Task<PagedResult<VehicleDto>> GetAllAsync(VehicleListQuery query)
        {
            var vehicles = _db.Set<Vehicle>().AsNoTracking().Active();
            if (query.StatusCode != null) vehicles = vehicles.Where(v => v.VehicleStatusCode == query.StatusCode);
            if (query.VehicleTypeCode != null) vehicles = vehicles.Where(v => v.VehicleTypeCode == query.VehicleTypeCode);
            if (query.OwnershipTypeCode != null) vehicles = vehicles.Where(v => v.OwnershipTypeCode == query.OwnershipTypeCode);
            if (query.SearchPattern is { } p)
            {
                vehicles = vehicles.Where(v => EF.Functions.ILike(v.RegistrationNumber, p) || EF.Functions.ILike(v.Model!, p)
                    || v.RentalContracts.Any(r => EF.Functions.ILike(r.Owner!.FullName, p)));
            }
            return Project(vehicles.OrderBy(v => v.RegistrationNumber)).ToPagedResultAsync(query);
        }

        public Task<VehicleDto?> GetByIdAsync(Guid id) =>
            Project(_db.Set<Vehicle>().AsNoTracking().Active().Where(v => v.VehicleId == id)).FirstOrDefaultAsync();

        public async Task<VehicleDto> CreateAsync(CreateVehicleRequest request)
        {
            await ValidateAsync(request);
            var isRented = request.OwnershipTypeCode == SchemaValues.OwnershipRented;
            if (isRented != (request.Rental != null))
            {
                throw new BadRequestException(isRented
                    ? "Rental terms (owner, rent basis, rate, hire date) are required for a rented vehicle."
                    : "Rental terms can only be given for a rented vehicle.");
            }

            var vehicle = new Vehicle();
            Apply(vehicle, request);
            _db.Add(vehicle);
            if (request.Rental != null)
            {
                await _rentals.StageContractAsync(vehicle.VehicleId, request.Rental);
            }
            _audit.Record(AuditActions.Create, AuditModules.Vehicle, vehicle.VehicleId, null, new { vehicle.RegistrationNumber, vehicle.OwnershipTypeCode });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(vehicle.VehicleId))!;
        }

        public async Task<VehicleDto> UpdateAsync(Guid id, VehicleInput request)
        {
            var vehicle = await FindActiveAsync(id);
            await ValidateAsync(request);
            var before = new { vehicle.RegistrationNumber, vehicle.OwnershipTypeCode, vehicle.VehicleTypeCode };
            Apply(vehicle, request);
            _audit.Record(AuditActions.Update, AuditModules.Vehicle, id, before, new { vehicle.RegistrationNumber, vehicle.OwnershipTypeCode, vehicle.VehicleTypeCode });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(id))!;
        }

        public async Task UpdateStatusAsync(Guid id, string statusCode)
        {
            await _lookups.RequireAsync(LookupTables.VehicleStatus, statusCode, "vehicle status");
            var vehicle = await FindActiveAsync(id);
            var before = vehicle.VehicleStatusCode;
            vehicle.VehicleStatusCode = statusCode;
            _audit.Record(AuditActions.StatusChange, AuditModules.Vehicle, id, new { StatusCode = before }, new { StatusCode = statusCode });
            await _db.SaveChangesAsync();
        }

        public async Task ArchiveAsync(Guid id)
        {
            var vehicle = await FindActiveAsync(id);
            vehicle.DeletedAt = DateTime.UtcNow;
            _audit.Record(AuditActions.Delete, AuditModules.Vehicle, id, new { vehicle.RegistrationNumber }, null);
            await _db.SaveChangesAsync();
        }

        private async Task<Vehicle> FindActiveAsync(Guid id) =>
            await _db.Set<Vehicle>().Active().FirstOrDefaultAsync(v => v.VehicleId == id) ?? throw new NotFoundException("Vehicle", id);

        private async Task ValidateAsync(VehicleInput r)
        {
            await _lookups.RequireAsync(LookupTables.VehicleType, r.VehicleTypeCode, "vehicle type");
            await _lookups.RequireAsync(LookupTables.OwnershipType, r.OwnershipTypeCode, "ownership type");
        }

        private static void Apply(Vehicle v, VehicleInput r)
        {
            v.RegistrationNumber = r.RegistrationNumber.Trim().ToUpperInvariant();
            v.VehicleTypeCode = r.VehicleTypeCode;
            v.OwnershipTypeCode = r.OwnershipTypeCode;
            v.Model = r.Model.TrimOrNull();
            v.PurchaseDate = r.PurchaseDate;
            v.OpeningOdometer = r.OpeningOdometer;
            v.Notes = r.Notes.TrimOrNull();
        }
    }
}
