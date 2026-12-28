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
        /// <summary>Attendance for one day or a date range, optionally for one driver, with totals.</summary>
        Task<AttendanceDayDto> GetAsync(AttendanceQuery query);

        /// <summary>Creates the day's attendance or changes it (status, shift, vehicle, remarks, deductions).</summary>
        Task<AttendanceDto> MarkAsync(MarkAttendanceRequest request);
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

        public async Task<AttendanceDayDto> GetAsync(AttendanceQuery query)
        {
            var (from, to) = query.Range;
            var rows = _db.Set<DriverAttendance>().AsNoTracking().Where(a => a.WorkDate >= from && a.WorkDate <= to);
            if (query.DriverId.HasValue) rows = rows.Where(a => a.DriverId == query.DriverId);
            var items = await LoadAsync(rows);
            return new AttendanceDayDto(items, await AttendanceTotals.ForAsync(_db, items));
        }

        public async Task<AttendanceDto> MarkAsync(MarkAttendanceRequest r)
        {
            var status = await _db.Set<AttendanceStatus>().AsNoTracking().FirstOrDefaultAsync(s => s.Code == r.StatusCode)
                ?? throw new BadRequestException($"'{r.StatusCode}' is not a valid attendance status.");
            await _lookups.RequireAsync(LookupTables.Shift, r.ShiftCode, "shift");
            await ValidateDeductionsAsync(r.Deductions);
            var driver = await _db.GetActiveAsync<Driver>(r.DriverId);
            await _db.EnsureActiveAsync<Vehicle>(r.VehicleId);
            if (status.PayFraction > 0 && !await HasWageAsync(r.DriverId, r.WorkDate))
            {
                throw new BadRequestException($"{driver.FullName} has no daily wage in effect on {r.WorkDate:dd MMM yyyy}.");
            }

            var attendance = await _db.Set<DriverAttendance>().Include(a => a.Deductions)
                .FirstOrDefaultAsync(a => a.DriverId == r.DriverId && a.WorkDate == r.WorkDate);
            var isNew = attendance == null;
            var before = attendance == null ? null : new { attendance.AttendanceStatusCode, attendance.ShiftCode };
            attendance ??= new DriverAttendance { DriverId = r.DriverId, WorkDate = r.WorkDate, VehicleId = driver.AssignedVehicleId };

            attendance.AttendanceStatusCode = status.Code;
            if (r.ShiftCode != null) attendance.ShiftCode = r.ShiftCode;
            if (r.VehicleId.HasValue) attendance.VehicleId = r.VehicleId;
            if (r.Remarks != null) attendance.Remarks = r.Remarks.TrimOrNull();
            if (r.Deductions != null)
            {
                attendance.Deductions.Clear();
                foreach (var d in r.Deductions) attendance.Deductions.Add(new AttendanceDeduction { DeductionTypeCode = d.DeductionTypeCode, Amount = d.Amount });
            }

            if (isNew) _db.Add(attendance);
            _audit.Record(isNew ? AuditActions.Create : AuditActions.Update, AuditModules.DriverAttendance, attendance.DriverAttendanceId, before,
                new { driver.FullName, r.WorkDate, attendance.AttendanceStatusCode, attendance.ShiftCode });
            await _db.SaveChangesAsync();
            return (await LoadAsync(_db.Set<DriverAttendance>().AsNoTracking().Where(a => a.DriverAttendanceId == attendance.DriverAttendanceId))).Single();
        }

        private async Task ValidateDeductionsAsync(IReadOnlyCollection<DeductionInput>? deductions)
        {
            if (deductions == null) return;
            foreach (var d in deductions) await _lookups.RequireAsync(LookupTables.DeductionType, d.DeductionTypeCode, "deduction type");
            if (deductions.GroupBy(d => d.DeductionTypeCode).Any(g => g.Count() > 1))
            {
                throw new BadRequestException("Each deduction type can appear only once.");
            }
        }

        private Task<bool> HasWageAsync(Guid driverId, DateOnly date) =>
            _db.Set<DriverWageRate>().AnyAsync(w => w.DriverId == driverId && w.EffectiveFrom <= date && (w.EffectiveTo == null || w.EffectiveTo >= date));

        /// <summary>Joins the wage view (keyless) for scalars, then loads deductions in one extra query.</summary>
        private async Task<IReadOnlyList<AttendanceDto>> LoadAsync(IQueryable<DriverAttendance> rows)
        {
            var items = await (from a in rows
                               join w in _db.Set<AttendanceWageView>() on a.DriverAttendanceId equals w.DriverAttendanceId
                               orderby a.WorkDate, a.Driver!.FullName
                               select new
                               {
                                   a.DriverAttendanceId, a.DriverId, DriverName = a.Driver!.FullName, a.WorkDate, a.AttendanceStatusCode, w.IsPresent,
                                   a.VehicleId, VehicleRegistration = a.Vehicle != null ? a.Vehicle.RegistrationNumber : null, a.ShiftCode,
                                   w.DailyWage, w.TotalDeductions, w.NetPayable, w.ChakkarCount, a.Remarks
                               }).ToListAsync();
            var ids = items.Select(i => i.DriverAttendanceId).ToList();
            var deductions = (await _db.Set<AttendanceDeduction>().AsNoTracking().Where(d => ids.Contains(d.DriverAttendanceId)).ToListAsync())
                .ToLookup(d => d.DriverAttendanceId, d => new DeductionDto(d.DeductionTypeCode, d.Amount));
            return items.Select(i => new AttendanceDto(i.DriverAttendanceId, i.DriverId, i.DriverName, i.WorkDate, i.AttendanceStatusCode, i.IsPresent,
                i.VehicleId, i.VehicleRegistration, i.ShiftCode, i.DailyWage, deductions[i.DriverAttendanceId].ToList(), i.TotalDeductions,
                i.NetPayable, i.ChakkarCount, i.Remarks)).ToList();
        }
    }

    /// <summary>The one definition of attendance totals, shared by the attendance screen, reports and the dashboard.</summary>
    public static class AttendanceTotals
    {
        public static async Task<AttendanceSummary> ForAsync(AppDbContext db, IReadOnlyCollection<AttendanceDto> days)
        {
            var fractions = await db.Set<AttendanceStatus>().AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.PayFraction);
            return Summarize(days.Select(d => (d.StatusCode, d.ChakkarCount, d.DailyWage, d.NetPayable)), fractions);
        }

        public static AttendanceSummary Summarize(
            IEnumerable<(string StatusCode, long Chakkars, decimal Wage, decimal Net)> days, IReadOnlyDictionary<string, decimal> payFractions)
        {
            var list = days.ToList();
            var paid = list.Where(d => payFractions.GetValueOrDefault(d.StatusCode) > 0).ToList();
            return new AttendanceSummary(
                list.Count,
                paid.Count,
                list.Count - paid.Count,
                list.Sum(d => payFractions.GetValueOrDefault(d.StatusCode)),
                list.GroupBy(d => d.StatusCode).Select(g => new CodeCount(g.Key, g.Count())).OrderBy(c => c.Code).ToList(),
                list.Sum(d => d.Chakkars),
                list.Sum(d => d.Wage),
                list.Sum(d => d.Net));
        }
    }
}
