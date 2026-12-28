using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Officers
{
    public interface IOfficerPaymentService
    {
        Task<PagedSummaryResult<OfficerPaymentDto, AmountSummary>> GetAllAsync(OfficerPaymentListQuery query);
        Task<OfficerPaymentDto> CreateAsync(CreateOfficerPaymentRequest request);
        Task CancelAsync(Guid id, string reason);
    }

    /// <summary>Money given to officers. Each payment is a money_transaction (cash/bank outflow) plus its detail row.</summary>
    public sealed class OfficerPaymentService : IOfficerPaymentService
    {
        private static readonly string[] Types = [TransactionTypes.OfficerPayment];
        private readonly AppDbContext _db;
        private readonly IMoneyTransactionService _money;

        public OfficerPaymentService(AppDbContext db, IMoneyTransactionService money)
        {
            _db = db;
            _money = money;
        }

        public Task<PagedSummaryResult<OfficerPaymentDto, AmountSummary>> GetAllAsync(OfficerPaymentListQuery q)
        {
            var rows = _db.Set<OfficerPayment>().AsNoTracking().InDateRange(q);
            if (q.OfficerId.HasValue) rows = rows.Where(p => p.OfficerId == q.OfficerId);
            if (q.VehicleId.HasValue) rows = rows.Where(p => p.VehicleId == q.VehicleId);
            if (q.SearchPattern is { } s)
            {
                rows = rows.Where(p => EF.Functions.ILike(p.Officer!.FullName, s) || EF.Functions.ILike(p.Purpose, s)
                    || EF.Functions.ILike(p.Transaction.ReferenceNumber!, s));
            }
            return rows.ToMoneyPageAsync(q, p => new OfficerPaymentDto(p.TxnId, p.OfficerId, p.Officer!.FullName, p.Purpose, p.VehicleId,
                p.Vehicle != null ? p.Vehicle.RegistrationNumber : null, p.Transaction.ToDto()));
        }

        public async Task<OfficerPaymentDto> CreateAsync(CreateOfficerPaymentRequest r)
        {
            var officer = await _db.GetActiveAsync<Officer>(r.OfficerId);
            var vehicle = await _db.GetActiveOrNullAsync<Vehicle>(r.VehicleId);
            var txn = await _money.CreateAsync(TransactionTypes.OfficerPayment, r, r.Amount);
            var payment = new OfficerPayment
            {
                Transaction = txn,
                TransactionTypeCode = txn.TransactionTypeCode,
                OfficerId = officer.OfficerId,
                Purpose = r.Purpose.Trim(),
                VehicleId = vehicle?.VehicleId
            };
            _db.Add(payment);
            await _db.SaveChangesAsync();
            return new OfficerPaymentDto(txn.TxnId, officer.OfficerId, officer.FullName, payment.Purpose, vehicle?.VehicleId, vehicle?.RegistrationNumber, txn.ToDto());
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, Types, reason);
    }
}
