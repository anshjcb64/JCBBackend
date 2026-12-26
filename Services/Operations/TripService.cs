using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Operations
{
    public interface ITripService
    {
        Task<PagedSummaryResult<TripDto, TripSummary>> GetAllAsync(TripListQuery query);
        Task<TripDto> CreateAsync(CreateTripRequest request);
        Task CancelAsync(Guid id, string reason);
    }

    public sealed class TripService : ITripService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IUserContext _user;
        private readonly IAuditTrail _audit;

        public TripService(AppDbContext db, ILookupValidator lookups, IUserContext user, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _user = user;
            _audit = audit;
        }

        private IQueryable<TripRow> Rows() =>
            from t in _db.Set<Trip>().AsNoTracking()
            join b in _db.Set<TripBillingView>() on t.TripId equals b.TripId
            select new TripRow { Trip = t, Billing = b };

        private static IQueryable<TripDto> Project(IQueryable<TripRow> rows) =>
            rows.Select(r => new TripDto(r.Trip.TripId, r.Trip.TripDate, r.Trip.ShiftCode, r.Trip.VehicleId, r.Trip.Vehicle!.RegistrationNumber,
                r.Trip.DriverId, r.Trip.Driver!.FullName, r.Trip.SiteId, r.Trip.Site!.SiteName, r.Billing.CustomerId, r.Trip.Site.Customer!.ContactName,
                r.Trip.ChakkarCount, r.Billing.ApplicableRate, r.Billing.TotalAmount, r.Trip.Notes, r.Billing.IsCancelled, r.Trip.CancellationReason));

        public async Task<PagedSummaryResult<TripDto, TripSummary>> GetAllAsync(TripListQuery q)
        {
            var rows = Rows();
            if (q.From.HasValue) rows = rows.Where(r => r.Trip.TripDate >= q.From);
            if (q.To.HasValue) rows = rows.Where(r => r.Trip.TripDate <= q.To);
            if (q.VehicleId.HasValue) rows = rows.Where(r => r.Trip.VehicleId == q.VehicleId);
            if (q.DriverId.HasValue) rows = rows.Where(r => r.Trip.DriverId == q.DriverId);
            if (q.SiteId.HasValue) rows = rows.Where(r => r.Trip.SiteId == q.SiteId);
            if (q.CustomerId.HasValue) rows = rows.Where(r => r.Billing.CustomerId == q.CustomerId);
            if (q.ShiftCode != null) rows = rows.Where(r => r.Trip.ShiftCode == q.ShiftCode);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(r => EF.Functions.ILike(r.Trip.Vehicle!.RegistrationNumber, p) || EF.Functions.ILike(r.Trip.Driver!.FullName, p)
                    || EF.Functions.ILike(r.Trip.Site!.SiteName, p) || EF.Functions.ILike(r.Trip.Site.Customer!.ContactName, p));
            }

            var active = rows.Where(r => !r.Billing.IsCancelled);
            var summary = new TripSummary(await active.CountAsync(), await active.SumAsync(r => (long?)r.Billing.ChakkarCount) ?? 0,
                await active.SumAsync(r => (decimal?)r.Billing.TotalAmount) ?? 0);
            var page = await Project(rows.OrderByDescending(r => r.Trip.TripDate).ThenByDescending(r => r.Trip.CreatedAt)).ToPagedResultAsync(q);
            return new PagedSummaryResult<TripDto, TripSummary>(page.Items, page.TotalCount, page.Page, page.PageSize, summary);
        }

        public async Task<TripDto> CreateAsync(CreateTripRequest r)
        {
            await _lookups.RequireAsync(LookupTables.Shift, r.ShiftCode, "shift");
            if (!await _db.Set<Vehicle>().Active().AnyAsync(v => v.VehicleId == r.VehicleId)) throw new NotFoundException("Vehicle", r.VehicleId);
            if (!await _db.Set<Driver>().Active().AnyAsync(d => d.DriverId == r.DriverId)) throw new NotFoundException("Driver", r.DriverId);
            var site = await _db.Set<Site>().AsNoTracking().Active().FirstOrDefaultAsync(s => s.SiteId == r.SiteId) ?? throw new NotFoundException("Site", r.SiteId);
            var hasRate = await _db.Set<SiteRate>().AnyAsync(x => x.SiteId == r.SiteId && x.EffectiveFrom <= r.TripDate && (x.EffectiveTo == null || x.EffectiveTo >= r.TripDate));
            if (!hasRate)
            {
                throw new BadRequestException($"Site '{site.SiteName}' has no rate in effect on {r.TripDate:dd MMM yyyy}. Add a site rate first.");
            }

            var trip = new Trip
            {
                TripDate = r.TripDate,
                ShiftCode = r.ShiftCode,
                VehicleId = r.VehicleId,
                DriverId = r.DriverId,
                SiteId = r.SiteId,
                ChakkarCount = r.ChakkarCount,
                Notes = r.Notes.TrimOrNull()
            };
            _db.Add(trip);
            _audit.Record(AuditActions.Create, AuditModules.Trip, trip.TripId, null, new { trip.TripDate, trip.VehicleId, trip.SiteId, trip.ChakkarCount });
            await _db.SaveChangesAsync();
            return await Project(Rows().Where(x => x.Trip.TripId == trip.TripId)).FirstAsync();
        }

        public async Task CancelAsync(Guid id, string reason)
        {
            var trip = await _db.Set<Trip>().FindRequiredAsync(id);
            if (trip.CancelledAt.HasValue) throw new ConflictException("This trip is already cancelled.");
            trip.CancelledAt = DateTime.UtcNow;
            trip.CancelledBy = _user.UserId;
            trip.CancellationReason = reason.Trim();
            _audit.Record(AuditActions.Cancel, AuditModules.Trip, id, null, new { trip.CancellationReason });
            await _db.SaveChangesAsync();
        }

        private sealed class TripRow
        {
            public Trip Trip { get; init; } = null!;
            public TripBillingView Billing { get; init; } = null!;
        }
    }
}
