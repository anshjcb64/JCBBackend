using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Operations
{
    public interface IExpenseService
    {
        Task<PagedSummaryResult<VehicleExpenseDto, AmountSummary>> GetVehicleExpensesAsync(VehicleExpenseListQuery query);
        Task<VehicleExpenseDto> CreateVehicleExpenseAsync(CreateVehicleExpenseRequest request);
        Task<PagedSummaryResult<GeneralExpenseDto, AmountSummary>> GetGeneralExpensesAsync(DateRangeListQuery query);
        Task<GeneralExpenseDto> CreateGeneralExpenseAsync(CreateGeneralExpenseRequest request);
        Task CancelAsync(string transactionTypeCode, Guid id, string reason);

        /// <summary>Validates the category and stages a vehicle expense (not saved). Also used by maintenance records.</summary>
        Task<(VehicleExpense Expense, ExpenseCategory Category)> StageVehicleExpenseAsync(Guid vehicleId, VehicleExpenseInput input);
    }

    /// <summary>Vehicle and general expenses. Each is a money_transaction plus its detail row.</summary>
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

        public Task<PagedSummaryResult<VehicleExpenseDto, AmountSummary>> GetVehicleExpensesAsync(VehicleExpenseListQuery q)
        {
            var rows = _db.Set<VehicleExpense>().AsNoTracking().InDateRange(q);
            if (q.VehicleId.HasValue) rows = rows.Where(e => e.VehicleId == q.VehicleId);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(e => EF.Functions.ILike(e.Vehicle!.RegistrationNumber, p) || EF.Functions.ILike(e.Vendor!, p) || EF.Functions.ILike(e.ExpenseCategory!.Name, p)
                    || EF.Functions.ILike(e.Description!, p));
            }
            return rows.ToMoneyPageAsync(q, e => new VehicleExpenseDto(e.TxnId, e.VehicleId, e.Vehicle!.RegistrationNumber,
                e.ExpenseCategoryId, e.ExpenseCategory!.Name, e.Description, e.Vendor, e.Transaction.ToDto()));
        }

        public async Task<VehicleExpenseDto> CreateVehicleExpenseAsync(CreateVehicleExpenseRequest r)
        {
            var vehicle = await _db.GetActiveAsync<Vehicle>(r.VehicleId);
            var (expense, category) = await StageVehicleExpenseAsync(vehicle.VehicleId, r);
            await _db.SaveChangesAsync();
            return new VehicleExpenseDto(expense.TxnId, vehicle.VehicleId, vehicle.RegistrationNumber, category.ExpenseCategoryId, category.Name,
                expense.Description, expense.Vendor, expense.Transaction.ToDto());
        }

        public async Task<(VehicleExpense Expense, ExpenseCategory Category)> StageVehicleExpenseAsync(Guid vehicleId, VehicleExpenseInput input)
        {
            var category = await _lookups.RequireExpenseCategoryAsync(input.ExpenseCategoryId, SchemaValues.ExpenseGroupVehicle);
            var txn = await _money.CreateAsync(TransactionTypes.VehicleExpense, input, input.Amount);
            var expense = new VehicleExpense
            {
                Transaction = txn,
                TransactionTypeCode = txn.TransactionTypeCode,
                VehicleId = vehicleId,
                ExpenseCategoryId = category.ExpenseCategoryId,
                CategoryGroup = category.CategoryGroup,
                Description = input.Description.TrimOrNull(),
                Vendor = input.Vendor.TrimOrNull()
            };
            _db.Add(expense);
            return (expense, category);
        }

        public Task<PagedSummaryResult<GeneralExpenseDto, AmountSummary>> GetGeneralExpensesAsync(DateRangeListQuery q)
        {
            var rows = _db.Set<GeneralExpense>().AsNoTracking().InDateRange(q);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(e => EF.Functions.ILike(e.Description!, p) || EF.Functions.ILike(e.ExpenseCategory!.Name, p));
            }
            return rows.ToMoneyPageAsync(q, e => new GeneralExpenseDto(e.TxnId, e.ExpenseCategoryId, e.ExpenseCategory!.Name, e.Description, e.Transaction.ToDto()));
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
            return new GeneralExpenseDto(txn.TxnId, category.ExpenseCategoryId, category.Name, expense.Description, txn.ToDto());
        }

        public Task CancelAsync(string transactionTypeCode, Guid id, string reason) => _money.CancelAsync(id, [transactionTypeCode], reason);
    }
}
