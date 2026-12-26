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
    public interface IAttendanceService
    {
        Task<AttendanceDayDto> GetByDateAsync(DateOnly date);
        Task<AttendanceDto> CreateAsync(CreateAttendanceRequest request);
    }

    public sealed class AttendanceService : IAttendanceService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IAuditTrail _audit;

        public AttendanceService(AppDbContext db, ILookupValidator lookups, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _audit = audit;
        }

        /// <summary>Joins the wage view (keyless) for scalars, then loads deductions in one extra query.</summary>
        private async Task<IReadOnlyList<AttendanceDto>> LoadAsync(IQueryable<DriverAttendance> rows)
        {
            var items = await (from a in rows
                               join w in _db.Set<AttendanceWageView>() on a.DriverAttendanceId equals w.DriverAttendanceId
                               orderby a.Driver!.FullName
                               select new
                               {
                                   a.DriverAttendanceId, a.DriverId, DriverName = a.Driver!.FullName, a.WorkDate, a.IsPresent, a.VehicleId,
                                   VehicleRegistration = a.Vehicle != null ? a.Vehicle.RegistrationNumber : null, a.ShiftCode,
                                   w.DailyWage, w.TotalDeductions, w.NetPayable, w.ChakkarCount, a.Remarks
                               }).ToListAsync();

            var ids = items.Select(i => i.DriverAttendanceId).ToList();
            var deductions = (await _db.Set<AttendanceDeduction>().AsNoTracking().Where(d => ids.Contains(d.DriverAttendanceId)).ToListAsync())
                .ToLookup(d => d.DriverAttendanceId, d => new DeductionDto(d.DeductionTypeCode, d.Amount));

            return items.Select(i => new AttendanceDto(i.DriverAttendanceId, i.DriverId, i.DriverName, i.WorkDate, i.IsPresent, i.VehicleId,
                i.VehicleRegistration, i.ShiftCode, i.DailyWage, deductions[i.DriverAttendanceId].ToList(), i.TotalDeductions, i.NetPayable,
                i.ChakkarCount, i.Remarks)).ToList();
        }

        public async Task<AttendanceDayDto> GetByDateAsync(DateOnly date)
        {
            var items = await LoadAsync(_db.Set<DriverAttendance>().AsNoTracking().Where(a => a.WorkDate == date));
            var summary = new AttendanceSummary(items.Count(i => i.IsPresent), items.Count(i => !i.IsPresent),
                items.Sum(i => i.ChakkarCount), items.Sum(i => i.NetPayable));
            return new AttendanceDayDto(items, summary);
        }

        public async Task<AttendanceDto> CreateAsync(CreateAttendanceRequest r)
        {
            await _lookups.RequireAsync(LookupTables.Shift, r.ShiftCode, "shift");
            foreach (var d in r.Deductions) await _lookups.RequireAsync(LookupTables.DeductionType, d.DeductionTypeCode, "deduction type");
            if (r.Deductions.GroupBy(d => d.DeductionTypeCode).Any(g => g.Count() > 1))
            {
                throw new BadRequestException("Each deduction type can appear only once.");
            }

            var driver = await _db.Set<Driver>().AsNoTracking().Active().FirstOrDefaultAsync(d => d.DriverId == r.DriverId)
                ?? throw new NotFoundException("Driver", r.DriverId);
            if (r.VehicleId.HasValue && !await _db.Set<Vehicle>().Active().AnyAsync(v => v.VehicleId == r.VehicleId))
            {
                throw new NotFoundException("Vehicle", r.VehicleId.Value);
            }
            if (await _db.Set<DriverAttendance>().AnyAsync(a => a.DriverId == r.DriverId && a.WorkDate == r.WorkDate))
            {
                throw new ConflictException($"Attendance for {driver.FullName} on {r.WorkDate:dd MMM yyyy} is already recorded.");
            }
            if (r.IsPresent && !await _db.Set<DriverWageRate>().AnyAsync(w => w.DriverId == r.DriverId && w.EffectiveFrom <= r.WorkDate
                    && (w.EffectiveTo == null || w.EffectiveTo >= r.WorkDate)))
            {
                throw new BadRequestException($"{driver.FullName} has no daily wage in effect on {r.WorkDate:dd MMM yyyy}.");
            }

            var attendance = new DriverAttendance
            {
                DriverId = r.DriverId,
                WorkDate = r.WorkDate,
                IsPresent = r.IsPresent,
                VehicleId = r.VehicleId,
                ShiftCode = r.ShiftCode,
                Remarks = r.Remarks.TrimOrNull(),
                Deductions = r.Deductions.Select(d => new AttendanceDeduction { DeductionTypeCode = d.DeductionTypeCode, Amount = d.Amount }).ToList()
            };
            _db.Add(attendance);
            _audit.Record(AuditActions.Create, AuditModules.DriverAttendance, attendance.DriverAttendanceId, null, new { driver.FullName, r.WorkDate, r.IsPresent });
            await _db.SaveChangesAsync();

            return (await LoadAsync(_db.Set<DriverAttendance>().AsNoTracking().Where(a => a.DriverAttendanceId == attendance.DriverAttendanceId))).Single();
        }
    }
}
