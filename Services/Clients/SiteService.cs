using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Clients
{
    public interface ISiteService
    {
        Task<PagedResult<SiteDto>> GetAllAsync(SiteListQuery query);
        Task<SiteDto?> GetByIdAsync(Guid id);
        Task<SiteDto> CreateAsync(CreateSiteRequest request);
        Task<SiteDto> UpdateAsync(Guid id, SiteInput request);
        Task UpdateStatusAsync(Guid id, string statusCode);
        Task<IReadOnlyList<SiteRateDto>> GetRatesAsync(Guid siteId);
        Task<SiteRateDto> AddRateAsync(Guid siteId, CreateSiteRateRequest request);
    }

    public sealed class SiteService : ISiteService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IAuditTrail _audit;

        public SiteService(AppDbContext db, ILookupValidator lookups, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _audit = audit;
        }

        private IQueryable<SiteDto> Project(IQueryable<Site> sites) =>
            from s in sites
            join p in _db.Set<SiteProgressView>() on s.SiteId equals p.SiteId
            select new SiteDto(s.SiteId, s.CustomerId, s.Customer!.ContactName, s.SiteName, s.Location, s.StartDate, s.ExpectedEndDate,
                s.DistanceKm, s.ContractTypeCode, s.TargetChakkar, s.SiteStatusCode, s.Notes, p.CompletedChakkar, p.RemainingChakkar,
                p.ProgressPercent, p.TotalRevenue, p.CurrentRate);

        public Task<PagedResult<SiteDto>> GetAllAsync(SiteListQuery query)
        {
            var sites = _db.Set<Site>().AsNoTracking().Active();
            if (query.CustomerId.HasValue) sites = sites.Where(s => s.CustomerId == query.CustomerId);
            if (query.StatusCode != null) sites = sites.Where(s => s.SiteStatusCode == query.StatusCode);
            if (query.OpenOnly)
            {
                var open = _db.Set<SiteStatus>().Where(st => st.IsOpen).Select(st => st.Code);
                sites = sites.Where(s => open.Contains(s.SiteStatusCode));
            }
            if (query.SearchPattern is { } p)
            {
                sites = sites.Where(s => EF.Functions.ILike(s.SiteName, p) || EF.Functions.ILike(s.Location!, p) || EF.Functions.ILike(s.Customer!.ContactName, p));
            }
            return Project(sites.OrderBy(s => s.SiteName)).ToPagedResultAsync(query);
        }

        public Task<SiteDto?> GetByIdAsync(Guid id) =>
            Project(_db.Set<Site>().AsNoTracking().Active().Where(s => s.SiteId == id)).FirstOrDefaultAsync();

        public async Task<SiteDto> CreateAsync(CreateSiteRequest r)
        {
            await ValidateAsync(r);
            var site = new Site();
            Apply(site, r);
            _db.Add(site);
            if (r.InitialRatePerChakkar is { } rate)
            {
                _db.Add(new SiteRate { SiteId = site.SiteId, RatePerChakkar = rate, EffectiveFrom = r.StartDate ?? Today });
            }
            _audit.Record(AuditActions.Create, AuditModules.Site, site.SiteId, null, new { site.SiteName, site.CustomerId, r.InitialRatePerChakkar });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(site.SiteId))!;
        }

        public async Task<SiteDto> UpdateAsync(Guid id, SiteInput r)
        {
            var site = await FindActiveAsync(id);
            await ValidateAsync(r);
            var before = new { site.SiteName, site.TargetChakkar };
            Apply(site, r);
            _audit.Record(AuditActions.Update, AuditModules.Site, id, before, new { site.SiteName, site.TargetChakkar });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(id))!;
        }

        public async Task UpdateStatusAsync(Guid id, string statusCode)
        {
            if (!await _db.Set<SiteStatus>().AnyAsync(s => s.Code == statusCode)) throw new BadRequestException($"'{statusCode}' is not a valid site status.");
            var site = await FindActiveAsync(id);
            var before = site.SiteStatusCode;
            site.SiteStatusCode = statusCode;
            _audit.Record(AuditActions.StatusChange, AuditModules.Site, id, new { StatusCode = before }, new { StatusCode = statusCode });
            await _db.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<SiteRateDto>> GetRatesAsync(Guid siteId) =>
            await _db.Set<SiteRate>().AsNoTracking().Where(r => r.SiteId == siteId).OrderByDescending(r => r.EffectiveFrom)
                .Select(r => new SiteRateDto(r.SiteRateId, r.SiteId, r.RatePerChakkar, r.EffectiveFrom, r.EffectiveTo, r.Notes))
                .ToListAsync();

        /// <summary>Rates are immutable history: the open period is closed the day before the new rate starts.</summary>
        public async Task<SiteRateDto> AddRateAsync(Guid siteId, CreateSiteRateRequest r)
        {
            await FindActiveAsync(siteId);
            var open = await _db.Set<SiteRate>().Where(x => x.SiteId == siteId && x.EffectiveTo == null).FirstOrDefaultAsync();
            if (open != null)
            {
                if (r.EffectiveFrom <= open.EffectiveFrom)
                {
                    throw new BadRequestException($"The new rate must start after {open.EffectiveFrom:dd MMM yyyy}, when the current rate began.");
                }
                open.EffectiveTo = r.EffectiveFrom.AddDays(-1);
            }

            var rate = new SiteRate { SiteId = siteId, RatePerChakkar = r.RatePerChakkar, EffectiveFrom = r.EffectiveFrom, Notes = r.Notes.TrimOrNull() };
            _db.Add(rate);
            _audit.Record(AuditActions.Create, AuditModules.SiteRate, rate.SiteRateId, open == null ? null : new { open.RatePerChakkar },
                new { rate.RatePerChakkar, rate.EffectiveFrom });
            await _db.SaveChangesAsync();
            return new SiteRateDto(rate.SiteRateId, siteId, rate.RatePerChakkar, rate.EffectiveFrom, rate.EffectiveTo, rate.Notes);
        }

        private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

        private async Task<Site> FindActiveAsync(Guid id) =>
            await _db.Set<Site>().Active().FirstOrDefaultAsync(s => s.SiteId == id) ?? throw new NotFoundException("Site", id);

        private async Task ValidateAsync(SiteInput r)
        {
            await _lookups.RequireAsync(LookupTables.ContractType, r.ContractTypeCode, "contract type");
            if (!await _db.Set<Customer>().Active().AnyAsync(c => c.CustomerId == r.CustomerId)) throw new NotFoundException("Customer", r.CustomerId);
            if (r.StartDate.HasValue && r.ExpectedEndDate.HasValue && r.ExpectedEndDate < r.StartDate)
            {
                throw new BadRequestException("Expected end date cannot be before the start date.");
            }
        }

        private static void Apply(Site s, SiteInput r)
        {
            s.CustomerId = r.CustomerId;
            s.SiteName = r.SiteName.Trim();
            s.Location = r.Location.TrimOrNull();
            s.StartDate = r.StartDate;
            s.ExpectedEndDate = r.ExpectedEndDate;
            s.DistanceKm = r.DistanceKm;
            s.ContractTypeCode = r.ContractTypeCode;
            s.TargetChakkar = r.TargetChakkar;
            s.Notes = r.Notes.TrimOrNull();
        }
    }
}
