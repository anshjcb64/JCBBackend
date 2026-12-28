using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Turns invalid codes into clear 400 responses before the database's foreign keys reject them.</summary>
    public interface ILookupValidator
    {
        /// <summary>Validates a code against a simple lookup table (see <c>LookupTables.Simple</c>). Null passes.</summary>
        Task RequireAsync(string table, string? code, string fieldName);

        /// <summary>Validates a code against a typed lookup entity such as <see cref="PaymentMode"/>. Null passes.</summary>
        Task RequireAsync<T>(string? code, string fieldName) where T : class, ICodedLookup;

        Task<ExpenseCategory> RequireExpenseCategoryAsync(short id, string group);
    }

    public sealed class LookupValidator : ILookupValidator
    {
        private readonly AppDbContext _db;

        public LookupValidator(AppDbContext db) => _db = db;

        public Task RequireAsync(string table, string? code, string fieldName) => EnsureAsync(_db.Lookup(table), code, fieldName);

        public Task RequireAsync<T>(string? code, string fieldName) where T : class, ICodedLookup =>
            EnsureAsync(_db.Set<T>().AsNoTracking(), code, fieldName);

        public async Task<ExpenseCategory> RequireExpenseCategoryAsync(short id, string group) =>
            await _db.Set<ExpenseCategory>().AsNoTracking()
                .FirstOrDefaultAsync(c => c.ExpenseCategoryId == id && c.CategoryGroup == group && c.IsActive)
            ?? throw new BadRequestException("Choose an active expense category of the right type.");

        private static async Task EnsureAsync<T>(IQueryable<T> rows, string? code, string fieldName) where T : ICodedLookup
        {
            if (code != null && !await rows.AnyAsync(l => l.Code == code))
            {
                throw new BadRequestException($"'{code}' is not a valid {fieldName}.");
            }
        }
    }
}
