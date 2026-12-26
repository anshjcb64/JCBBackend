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
    public interface IExpenseService
    {
        Task<PagedSummaryResult<VehicleExpenseDto, AmountSummary>> GetVehicleExpensesAsync(VehicleExpenseListQuery query);
        Task<VehicleExpenseDto> CreateVehicleExpenseAsync(CreateVehicleExpenseRequest request);
        Task<PagedSummaryResult<OfficialExpenseDto, AmountSummary>> GetOfficialExpensesAsync(DateRangeListQuery query);
        Task<OfficialExpenseDto> CreateOfficialExpenseAsync(CreateOfficialExpenseRequest request);
        Task<PagedSummaryResult<GeneralExpenseDto, AmountSummary>> GetGeneralExpensesAsync(DateRangeListQuery query);
        Task<GeneralExpenseDto> CreateGeneralExpenseAsync(CreateGeneralExpenseRequest request);
        Task CancelAsync(string transactionTypeCode, Guid id, string reason);
    }

    /// <summary>Vehicle, official and general expenses. Each is a money_transaction plus its detail row.</summary>
    public sealed class ExpenseService : IExpenseService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IMoneyTransactionService _money;

        public ExpenseService(AppDbContext db, ILookupValidator lookups, IMoneyTransactionService money)
        {
            _db = db;
            _lookups = lookups;
            _money = money;
        }

        private static MoneyDto Money(MoneyTransaction t) =>
            new(t.TxnId, t.TxnDate, t.Amount, t.PaymentModeCode, t.ReferenceNumber, t.Remarks, t.CancelledAt != null, t.CancellationReason);

        public Task<PagedSummaryResult<VehicleExpenseDto, AmountSummary>> GetVehicleExpensesAsync(VehicleExpenseListQuery q)
        {
            var rows = _db.Set<VehicleExpense>().AsNoTracking();
            if (q.VehicleId.HasValue) rows = rows.Where(e => e.VehicleId == q.VehicleId);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(e => EF.Functions.ILike(e.Vehicle!.RegistrationNumber, p) || EF.Functions.ILike(e.Vendor!, p) || EF.Functions.ILike(e.ExpenseCategory!.Name, p));
            }
            return PageAsync(rows, q, e => new VehicleExpenseDto(e.TxnId, e.VehicleId, e.Vehicle!.RegistrationNumber,
                e.ExpenseCategoryId, e.ExpenseCategory!.Name, e.Vendor,
                new MoneyDto(e.TxnId, e.Transaction.TxnDate, e.Transaction.Amount, e.Transaction.PaymentModeCode, e.Transaction.ReferenceNumber,
                    e.Transaction.Remarks, e.Transaction.CancelledAt != null, e.Transaction.CancellationReason)));
        }

        public async Task<VehicleExpenseDto> CreateVehicleExpenseAsync(CreateVehicleExpenseRequest r)
        {
            var vehicle = await _db.Set<Vehicle>().AsNoTracking().Active().FirstOrDefaultAsync(v => v.VehicleId == r.VehicleId)
                ?? throw new NotFoundException("Vehicle", r.VehicleId);
            var category = await _lookups.RequireExpenseCategoryAsync(r.ExpenseCategoryId, SchemaValues.ExpenseGroupVehicle);
            var txn = await _money.CreateAsync(TransactionTypes.VehicleExpense, r, r.Amount);
            var expense = new VehicleExpense
            {
                Transaction = txn,
                TransactionTypeCode = txn.TransactionTypeCode,
                VehicleId = vehicle.VehicleId,
                ExpenseCategoryId = category.ExpenseCategoryId,
                CategoryGroup = category.CategoryGroup,
                Vendor = r.Vendor.TrimOrNull()
            };
            _db.Add(expense);
            await _db.SaveChangesAsync();
            return new VehicleExpenseDto(txn.TxnId, vehicle.VehicleId, vehicle.RegistrationNumber, category.ExpenseCategoryId, category.Name, expense.Vendor, Money(txn));
        }

        public Task<PagedSummaryResult<OfficialExpenseDto, AmountSummary>> GetOfficialExpensesAsync(DateRangeListQuery q)
        {
            var rows = _db.Set<OfficialExpense>().AsNoTracking();
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(e => EF.Functions.ILike(e.Authority, p) || EF.Functions.ILike(e.Purpose, p) || EF.Functions.ILike(e.ReceiptNumber!, p));
            }
            return PageAsync(rows, q, e => new OfficialExpenseDto(e.TxnId, e.Authority, e.Purpose, e.ReceiptNumber, e.VehicleId,
                e.Vehicle != null ? e.Vehicle.RegistrationNumber : null, e.SiteId, e.Site != null ? e.Site.SiteName : null,
                new MoneyDto(e.TxnId, e.Transaction.TxnDate, e.Transaction.Amount, e.Transaction.PaymentModeCode, e.Transaction.ReferenceNumber,
                    e.Transaction.Remarks, e.Transaction.CancelledAt != null, e.Transaction.CancellationReason)));
        }

        public async Task<OfficialExpenseDto> CreateOfficialExpenseAsync(CreateOfficialExpenseRequest r)
        {
            var vehicle = r.VehicleId.HasValue
                ? await _db.Set<Vehicle>().AsNoTracking().Active().FirstOrDefaultAsync(v => v.VehicleId == r.VehicleId) ?? throw new NotFoundException("Vehicle", r.VehicleId.Value)
                : null;
            var site = r.SiteId.HasValue
                ? await _db.Set<Site>().AsNoTracking().Active().FirstOrDefaultAsync(s => s.SiteId == r.SiteId) ?? throw new NotFoundException("Site", r.SiteId.Value)
                : null;

            var txn = await _money.CreateAsync(TransactionTypes.OfficialExpense, r, r.Amount);
            var expense = new OfficialExpense
            {
                Transaction = txn,
                TransactionTypeCode = txn.TransactionTypeCode,
                Authority = r.Authority.Trim(),
                Purpose = r.Purpose.Trim(),
                ReceiptNumber = r.ReceiptNumber.TrimOrNull(),
                VehicleId = vehicle?.VehicleId,
                SiteId = site?.SiteId
            };
            _db.Add(expense);
            await _db.SaveChangesAsync();
            return new OfficialExpenseDto(txn.TxnId, expense.Authority, expense.Purpose, expense.ReceiptNumber, vehicle?.VehicleId,
                vehicle?.RegistrationNumber, site?.SiteId, site?.SiteName, Money(txn));
        }

        public Task<PagedSummaryResult<GeneralExpenseDto, AmountSummary>> GetGeneralExpensesAsync(DateRangeListQuery q)
        {
            var rows = _db.Set<GeneralExpense>().AsNoTracking();
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(e => EF.Functions.ILike(e.Description!, p) || EF.Functions.ILike(e.ExpenseCategory!.Name, p));
            }
            return PageAsync(rows, q, e => new GeneralExpenseDto(e.TxnId, e.ExpenseCategoryId, e.ExpenseCategory!.Name, e.Description,
                new MoneyDto(e.TxnId, e.Transaction.TxnDate, e.Transaction.Amount, e.Transaction.PaymentModeCode, e.Transaction.ReferenceNumber,
                    e.Transaction.Remarks, e.Transaction.CancelledAt != null, e.Transaction.CancellationReason)));
        }

        public async Task<GeneralExpenseDto> CreateGeneralExpenseAsync(CreateGeneralExpenseRequest r)
        {
            var category = await _lookups.RequireExpenseCategoryAsync(r.ExpenseCategoryId, SchemaValues.ExpenseGroupGeneral);
            var txn = await _money.CreateAsync(TransactionTypes.GeneralExpense, r, r.Amount);
            var expense = new GeneralExpense
            {
                Transaction = txn,
                TransactionTypeCode = txn.TransactionTypeCode,
                ExpenseCategoryId = category.ExpenseCategoryId,
                CategoryGroup = category.CategoryGroup,
                Description = r.Description.TrimOrNull()
            };
            _db.Add(expense);
            await _db.SaveChangesAsync();
            return new GeneralExpenseDto(txn.TxnId, category.ExpenseCategoryId, category.Name, expense.Description, Money(txn));
        }

        public Task CancelAsync(string transactionTypeCode, Guid id, string reason) => _money.CancelAsync(id, [transactionTypeCode], reason);

        /// <summary>Shared date filter, summary and paging for every expense list.</summary>
        private static async Task<PagedSummaryResult<TDto, AmountSummary>> PageAsync<TEntity, TDto>(
            IQueryable<TEntity> rows, DateRangeListQuery q, System.Linq.Expressions.Expression<Func<TEntity, TDto>> projection)
            where TEntity : MoneyTransactionDetail
        {
            if (q.From.HasValue) rows = rows.Where(e => e.Transaction.TxnDate >= q.From);
            if (q.To.HasValue) rows = rows.Where(e => e.Transaction.TxnDate <= q.To);

            var active = rows.Where(e => e.Transaction.CancelledAt == null);
            var summary = new AmountSummary(await active.CountAsync(), await active.SumAsync(e => (decimal?)e.Transaction.Amount) ?? 0);
            var page = await rows.OrderByDescending(e => e.Transaction.TxnDate).ThenByDescending(e => e.Transaction.CreatedAt)
                .Select(projection).ToPagedResultAsync(q);
            return new PagedSummaryResult<TDto, AmountSummary>(page.Items, page.TotalCount, page.Page, page.PageSize, summary);
        }
    }
}
