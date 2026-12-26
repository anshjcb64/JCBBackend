using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Turns invalid codes into clear 400 responses before the database's foreign keys reject them.</summary>
    public interface ILookupValidator
    {
        Task RequireAsync(string table, string? code, string fieldName);
        Task RequirePaymentModeAsync(string code);
        Task<ExpenseCategory> RequireExpenseCategoryAsync(short id, string group);
    }

    public sealed class LookupValidator : ILookupValidator
    {
        private readonly AppDbContext _db;

        public LookupValidator(AppDbContext db) => _db = db;

        public async Task RequireAsync(string table, string? code, string fieldName)
        {
            if (code == null) return;
            if (!await _db.Lookup(table).AnyAsync(l => l.Code == code))
            {
                throw new BadRequestException($"'{code}' is not a valid {fieldName}.");
            }
        }

        public async Task RequirePaymentModeAsync(string code)
        {
            if (!await _db.Set<PaymentMode>().AnyAsync(m => m.Code == code))
            {
                throw new BadRequestException($"'{code}' is not a valid payment mode.");
            }
        }

        public async Task<ExpenseCategory> RequireExpenseCategoryAsync(short id, string group) =>
            await _db.Set<ExpenseCategory>().AsNoTracking()
                .FirstOrDefaultAsync(c => c.ExpenseCategoryId == id && c.CategoryGroup == group && c.IsActive)
            ?? throw new BadRequestException("Choose an active expense category of the right type.");
    }
}
