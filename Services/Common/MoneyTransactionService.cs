using System.Linq.Expressions;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Common
{
    /// <summary>Creates and voids rows of the money_transaction supertype shared by every financial module.</summary>
    public interface IMoneyTransactionService
    {
        Task<MoneyTransaction> CreateAsync(string transactionTypeCode, MoneyFieldsInput input, decimal amount);
        Task CancelAsync(Guid txnId, IReadOnlyCollection<string> allowedTypes, string reason);
    }

    public sealed class MoneyTransactionService : IMoneyTransactionService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IUserContext _user;
        private readonly IAuditTrail _audit;

        public MoneyTransactionService(AppDbContext db, ILookupValidator lookups, IUserContext user, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _user = user;
            _audit = audit;
        }

        public async Task<MoneyTransaction> CreateAsync(string transactionTypeCode, MoneyFieldsInput input, decimal amount)
        {
            await _lookups.RequirePaymentModeAsync(input.PaymentModeCode);
            var txn = new MoneyTransaction
            {
                TransactionTypeCode = transactionTypeCode,
                TxnDate = input.Date,
                Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero),
                PaymentModeCode = input.PaymentModeCode,
                ReferenceNumber = input.ReferenceNumber.TrimOrNull(),
                Remarks = input.Remarks.TrimOrNull()
            };
            _db.Add(txn);
            _audit.Record(AuditActions.Create, AuditModules.MoneyTransaction, txn.TxnId, null,
                new { txn.TransactionTypeCode, txn.TxnDate, txn.Amount, txn.PaymentModeCode });
            return txn;
        }

        public async Task CancelAsync(Guid txnId, IReadOnlyCollection<string> allowedTypes, string reason)
        {
            var txn = await _db.Set<MoneyTransaction>().FirstOrDefaultAsync(t => t.TxnId == txnId && allowedTypes.Contains(t.TransactionTypeCode))
                ?? throw new NotFoundException("Transaction", txnId);
            if (txn.CancelledAt.HasValue)
            {
                throw new ConflictException("This transaction is already cancelled.");
            }

            txn.CancelledAt = DateTime.UtcNow;
            txn.CancelledBy = _user.UserId;
            txn.CancellationReason = reason.Trim();
            _audit.Record(AuditActions.Cancel, AuditModules.MoneyTransaction, txn.TxnId, null, new { txn.CancellationReason });
            await _db.SaveChangesAsync();
        }

        /// <summary>Projection used by every money list so the shape is defined once.</summary>
        public static readonly Expression<Func<MoneyTransaction, MoneyDto>> ToDto = m =>
            new MoneyDto(m.TxnId, m.TxnDate, m.Amount, m.PaymentModeCode, m.ReferenceNumber, m.Remarks, m.CancelledAt != null, m.CancellationReason);

        public static readonly Func<MoneyTransaction, MoneyDto> Map = ToDto.Compile();
    }

    public static class StringExtensions
    {
        public static string? TrimOrNull(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
