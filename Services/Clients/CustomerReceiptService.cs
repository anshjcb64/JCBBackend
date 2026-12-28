using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Clients
{
    public interface ICustomerReceiptService
    {
        Task<PagedSummaryResult<CustomerReceiptDto, AmountSummary>> GetAllAsync(CustomerReceiptListQuery query);
        Task<CustomerReceiptDto> CreateAsync(CreateCustomerReceiptRequest request);
        Task CancelAsync(Guid id, string reason);
    }

    /// <summary>Advances and payments from customers (one table, distinguished by transaction type).</summary>
    public sealed class CustomerReceiptService : ICustomerReceiptService
    {
        private readonly AppDbContext _db;
        private readonly IMoneyTransactionService _money;

        public CustomerReceiptService(AppDbContext db, IMoneyTransactionService money)
        {
            _db = db;
            _money = money;
        }

        public Task<PagedSummaryResult<CustomerReceiptDto, AmountSummary>> GetAllAsync(CustomerReceiptListQuery query)
        {
            var receipts = _db.Set<CustomerReceipt>().AsNoTracking().InDateRange(query);
            if (query.CustomerId.HasValue) receipts = receipts.Where(r => r.CustomerId == query.CustomerId);
            if (query.TransactionTypeCode != null) receipts = receipts.Where(r => r.TransactionTypeCode == query.TransactionTypeCode);
            if (query.SearchPattern is { } p)
            {
                receipts = receipts.Where(r => EF.Functions.ILike(r.Customer!.ContactName, p) || EF.Functions.ILike(r.Transaction.ReferenceNumber!, p));
            }
            return receipts.ToMoneyPageAsync(query, r => new CustomerReceiptDto(r.TxnId, r.TransactionTypeCode, r.CustomerId, r.Customer!.ContactName,
                r.SiteAllocation != null ? r.SiteAllocation.SiteId : null,
                r.SiteAllocation != null ? r.SiteAllocation.Site!.SiteName : null,
                r.Transaction.ToDto()));
        }

        public async Task<CustomerReceiptDto> CreateAsync(CreateCustomerReceiptRequest r)
        {
            if (!TransactionTypes.CustomerReceipts.Contains(r.TransactionTypeCode))
            {
                throw new BadRequestException("Choose either a customer advance or a customer payment.");
            }
            var customer = await _db.GetActiveAsync<Customer>(r.CustomerId);
            var site = await _db.GetActiveOrNullAsync<Site>(r.SiteId);
            if (site != null && site.CustomerId != customer.CustomerId)
            {
                throw new BadRequestException("The selected site does not belong to this customer.");
            }
            var txn = await _money.CreateAsync(r.TransactionTypeCode, r, r.Amount);
            var receipt = new CustomerReceipt { Transaction = txn, TransactionTypeCode = txn.TransactionTypeCode, CustomerId = customer.CustomerId };
            if (site != null) receipt.SiteAllocation = new CustomerReceiptSite { TxnId = txn.TxnId, SiteId = site.SiteId };
            _db.Add(receipt);
            await _db.SaveChangesAsync();
            return new CustomerReceiptDto(txn.TxnId, txn.TransactionTypeCode, customer.CustomerId, customer.ContactName, site?.SiteId, site?.SiteName, txn.ToDto());
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, TransactionTypes.CustomerReceipts, reason);
    }
}
