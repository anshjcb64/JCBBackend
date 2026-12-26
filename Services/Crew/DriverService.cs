using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Crew
{
    public interface IDriverService
    {
        Task<PagedResult<DriverDto>> GetAllAsync(DriverListQuery query);
        Task<DriverDto?> GetByIdAsync(Guid id);
        Task<DriverDto> CreateAsync(DriverInput request);
        Task<DriverDto> UpdateAsync(Guid id, DriverInput request);
        Task ArchiveAsync(Guid id);
    }

    public sealed class DriverService : IDriverService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IAuditTrail _audit;

        public DriverService(AppDbContext db, ILookupValidator lookups, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _audit = audit;
        }

        private IQueryable<DriverDto> Project(IQueryable<Driver> drivers) =>
            from d in drivers
            join w in _db.Set<DriverCurrentWageView>() on d.DriverId equals w.DriverId into wages
            from w in wages.DefaultIfEmpty()
            select new DriverDto(
                d.DriverId, d.FullName, d.Mobile, d.JoiningDate, d.LicenseNumber, d.LicenseExpiry, d.Address, d.UpiId,
                d.AssignedVehicleId, d.AssignedVehicle != null ? d.AssignedVehicle.RegistrationNumber : null,
                d.DriverStatusCode, w != null ? w.DailyWage : null, d.Notes,
                d.BankAccount == null ? null : new BankAccountDto(d.BankAccount.AccountHolder, d.BankAccount.BankName,
                    "XXXX" + d.BankAccount.AccountNumber.Substring(d.BankAccount.AccountNumber.Length - 4), d.BankAccount.Ifsc),
                d.CreatedAt);

        public Task<PagedResult<DriverDto>> GetAllAsync(DriverListQuery query)
        {
            var drivers = _db.Set<Driver>().AsNoTracking().Active();
            if (query.StatusCode != null) drivers = drivers.Where(d => d.DriverStatusCode == query.StatusCode);
            if (query.SearchPattern is { } p)
            {
                drivers = drivers.Where(d => EF.Functions.ILike(d.FullName, p) || EF.Functions.ILike(d.Mobile, p) || EF.Functions.ILike(d.LicenseNumber!, p));
            }
            return Project(drivers.OrderBy(d => d.FullName)).ToPagedResultAsync(query);
        }

        public Task<DriverDto?> GetByIdAsync(Guid id) =>
            Project(_db.Set<Driver>().AsNoTracking().Active().Where(d => d.DriverId == id)).FirstOrDefaultAsync();

        public async Task<DriverDto> CreateAsync(DriverInput r)
        {
            await ValidateAsync(r);
            var driver = new Driver();
            Apply(driver, r);
            _db.Add(driver);
            _db.Add(new DriverWageRate
            {
                DriverId = driver.DriverId,
                DailyWage = r.DailyWage,
                EffectiveFrom = r.JoiningDate ?? DateOnly.FromDateTime(DateTime.UtcNow)
            });
            ApplyBankAccount(driver, r.BankAccount);
            _audit.Record(AuditActions.Create, AuditModules.Driver, driver.DriverId, null, new { driver.FullName, r.DailyWage });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(driver.DriverId))!;
        }

        public async Task<DriverDto> UpdateAsync(Guid id, DriverInput r)
        {
            var driver = await _db.Set<Driver>().Active().Include(d => d.BankAccount).FirstOrDefaultAsync(d => d.DriverId == id)
                ?? throw new NotFoundException("Driver", id);
            await ValidateAsync(r);
            Apply(driver, r);
            ApplyBankAccount(driver, r.BankAccount);
            await ChangeWageAsync(id, r.DailyWage);
            _audit.Record(AuditActions.Update, AuditModules.Driver, id, null, new { driver.FullName, r.DailyWage, driver.DriverStatusCode });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(id))!;
        }

        public async Task ArchiveAsync(Guid id)
        {
            var driver = await _db.Set<Driver>().Active().FirstOrDefaultAsync(d => d.DriverId == id) ?? throw new NotFoundException("Driver", id);
            driver.DeletedAt = DateTime.UtcNow;
            _audit.Record(AuditActions.Delete, AuditModules.Driver, id, new { driver.FullName }, null);
            await _db.SaveChangesAsync();
        }

        /// <summary>Wage history is immutable: a changed wage closes today's period and opens a new one from tomorrow.</summary>
        private async Task ChangeWageAsync(Guid driverId, decimal dailyWage)
        {
            var current = await _db.Set<DriverWageRate>().Where(w => w.DriverId == driverId && w.EffectiveTo == null)
                .OrderByDescending(w => w.EffectiveFrom).FirstOrDefaultAsync();
            if (current?.DailyWage == dailyWage) return;

            var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
            if (current != null)
            {
                if (current.EffectiveFrom >= tomorrow)
                {
                    throw new ConflictException("A wage change is already scheduled; it cannot be changed again before it takes effect.");
                }
                current.EffectiveTo = tomorrow.AddDays(-1);
            }
            _db.Add(new DriverWageRate { DriverId = driverId, DailyWage = dailyWage, EffectiveFrom = current == null ? tomorrow.AddDays(-1) : tomorrow });
        }

        private async Task ValidateAsync(DriverInput r)
        {
            await _lookups.RequireAsync(LookupTables.DriverStatus, r.DriverStatusCode, "driver status");
            if (r.AssignedVehicleId.HasValue && !await _db.Set<Vehicle>().Active().AnyAsync(v => v.VehicleId == r.AssignedVehicleId))
            {
                throw new NotFoundException("Vehicle", r.AssignedVehicleId.Value);
            }
        }

        private static void Apply(Driver d, DriverInput r)
        {
            d.FullName = r.FullName.Trim();
            d.Mobile = r.Mobile.Trim();
            d.JoiningDate = r.JoiningDate;
            d.LicenseNumber = r.LicenseNumber.TrimOrNull()?.ToUpperInvariant();
            d.LicenseExpiry = r.LicenseExpiry;
            d.Address = r.Address.TrimOrNull();
            d.UpiId = r.UpiId.TrimOrNull();
            d.AssignedVehicleId = r.AssignedVehicleId;
            if (r.DriverStatusCode != null) d.DriverStatusCode = r.DriverStatusCode;
            d.Notes = r.Notes.TrimOrNull();
        }

        private void ApplyBankAccount(Driver d, BankAccountInput? input)
        {
            if (input == null)
            {
                if (d.BankAccount != null) _db.Remove(d.BankAccount);
                return;
            }

            var account = d.BankAccount ?? new DriverBankAccount { DriverId = d.DriverId };
            account.AccountHolder = input.AccountHolder.Trim();
            account.BankName = input.BankName.Trim();
            account.AccountNumber = input.AccountNumber;
            account.Ifsc = input.Ifsc;
            account.UpdatedAt = DateTime.UtcNow;
            if (d.BankAccount == null) _db.Add(account);
        }
    }
}
