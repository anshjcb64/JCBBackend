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
    public interface ICustomerService
    {
        Task<PagedSummaryResult<CustomerDto, CustomerTotals>> GetAllAsync(ListQuery query);
        Task<CustomerDto?> GetByIdAsync(Guid id);
        Task<CustomerDto> CreateAsync(CustomerInput request);
        Task<CustomerDto> UpdateAsync(Guid id, CustomerInput request);
        Task ArchiveAsync(Guid id);
    }

    public sealed class CustomerService : ICustomerService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IAuditTrail _audit;

        public CustomerService(AppDbContext db, ILookupValidator lookups, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _audit = audit;
        }

        private IQueryable<CustomerDto> Project(IQueryable<Customer> customers) =>
            from c in customers
            join b in _db.Set<CustomerBalanceView>() on c.CustomerId equals b.CustomerId
            select new CustomerDto(c.CustomerId, c.ContactName, c.CompanyName, c.Mobile, c.BillingAddress, c.Gstin, c.PaymentTermCode,
                c.OpeningBalance, c.Notes, b.TotalBilling, b.TotalAdvance, b.TotalPayment, b.Outstanding, c.CreatedAt);

        public async Task<PagedSummaryResult<CustomerDto, CustomerTotals>> GetAllAsync(ListQuery query)
        {
            var customers = _db.Set<Customer>().AsNoTracking().Active();
            if (query.SearchPattern is { } p)
            {
                customers = customers.Where(c => EF.Functions.ILike(c.ContactName, p) || EF.Functions.ILike(c.CompanyName!, p) || EF.Functions.ILike(c.Mobile, p));
            }

            var projected = Project(customers);
            var totals = await projected.GroupBy(_ => 1).Select(g => new CustomerTotals(
                g.Sum(x => x.TotalBilling), g.Sum(x => x.TotalAdvance), g.Sum(x => x.TotalPayment), g.Sum(x => x.Outstanding)))
                .FirstOrDefaultAsync() ?? new CustomerTotals(0, 0, 0, 0);
            var page = await projected.OrderBy(c => c.ContactName).ToPagedResultAsync(query);
            return new PagedSummaryResult<CustomerDto, CustomerTotals>(page.Items, page.TotalCount, page.Page, page.PageSize, totals);
        }

        public Task<CustomerDto?> GetByIdAsync(Guid id) =>
            Project(_db.Set<Customer>().AsNoTracking().Active().Where(c => c.CustomerId == id)).FirstOrDefaultAsync();

        public async Task<CustomerDto> CreateAsync(CustomerInput r)
        {
            await _lookups.RequireAsync(LookupTables.PaymentTerm, r.PaymentTermCode, "payment term");
            var customer = new Customer();
            Apply(customer, r);
            _db.Add(customer);
            _audit.Record(AuditActions.Create, AuditModules.Customer, customer.CustomerId, null, new { customer.ContactName, customer.CompanyName });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(customer.CustomerId))!;
        }

        public async Task<CustomerDto> UpdateAsync(Guid id, CustomerInput r)
        {
            await _lookups.RequireAsync(LookupTables.PaymentTerm, r.PaymentTermCode, "payment term");
            var customer = await FindActiveAsync(id);
            var before = new { customer.ContactName, customer.OpeningBalance };
            Apply(customer, r);
            _audit.Record(AuditActions.Update, AuditModules.Customer, id, before, new { customer.ContactName, customer.OpeningBalance });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(id))!;
        }

        public async Task ArchiveAsync(Guid id)
        {
            var customer = await FindActiveAsync(id);
            customer.DeletedAt = DateTime.UtcNow;
            _audit.Record(AuditActions.Delete, AuditModules.Customer, id, new { customer.ContactName }, null);
            await _db.SaveChangesAsync();
        }

        private async Task<Customer> FindActiveAsync(Guid id) =>
            await _db.Set<Customer>().Active().FirstOrDefaultAsync(c => c.CustomerId == id) ?? throw new NotFoundException("Customer", id);

        private static void Apply(Customer c, CustomerInput r)
        {
            c.ContactName = r.ContactName.Trim();
            c.CompanyName = r.CompanyName.TrimOrNull();
            c.Mobile = r.Mobile.Trim();
            c.BillingAddress = r.BillingAddress.TrimOrNull();
            c.Gstin = r.Gstin.TrimOrNull()?.ToUpperInvariant();
            c.PaymentTermCode = r.PaymentTermCode;
            c.OpeningBalance = r.OpeningBalance;
            c.Notes = r.Notes.TrimOrNull();
        }
    }
}
