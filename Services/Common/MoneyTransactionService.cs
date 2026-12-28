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
        /// <summary>Stages the supertype row (not saved) after validating the payment mode.</summary>
        Task<MoneyTransaction> CreateAsync(string transactionTypeCode, MoneyFieldsInput input, decimal amount);

        /// <summary>Cancels a transaction whose type is one of <paramref name="allowedTypes"/>.</summary>
        Task CancelAsync(Guid txnId, IReadOnlyCollection<string> allowedTypes, string reason);
    }

    public sealed class MoneyTransactionService : IMoneyTransactionService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IAuditTrail _audit;
        private readonly IRecordLifecycle _lifecycle;

        public MoneyTransactionService(AppDbContext db, ILookupValidator lookups, IAuditTrail audit, IRecordLifecycle lifecycle)
        {
            _db = db;
            _lookups = lookups;
            _audit = audit;
            _lifecycle = lifecycle;
        }

        public async Task<MoneyTransaction> CreateAsync(string transactionTypeCode, MoneyFieldsInput input, decimal amount)
        {
            await _lookups.RequireAsync<PaymentMode>(input.PaymentModeCode, "payment mode");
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
            await _lifecycle.CancelAsync(txn, txn.TxnId, AuditModules.MoneyTransaction, reason);
        }
    }

    /// <summary>The single definition of how a money transaction is returned to clients.</summary>
    public static class MoneyMapping
    {
        public static MoneyDto ToDto(this MoneyTransaction t) =>
            new(t.TxnId, t.TxnDate, t.Amount, t.PaymentModeCode, t.ReferenceNumber, t.Remarks, t.CancelledAt != null, t.CancellationReason);
    }
}
