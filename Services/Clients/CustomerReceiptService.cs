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

        public async Task<PagedSummaryResult<CustomerReceiptDto, AmountSummary>> GetAllAsync(CustomerReceiptListQuery query)
        {
            var receipts = _db.Set<CustomerReceipt>().AsNoTracking();
            if (query.CustomerId.HasValue) receipts = receipts.Where(r => r.CustomerId == query.CustomerId);
            if (query.TransactionTypeCode != null) receipts = receipts.Where(r => r.TransactionTypeCode == query.TransactionTypeCode);
            if (query.From.HasValue) receipts = receipts.Where(r => r.Transaction.TxnDate >= query.From);
            if (query.To.HasValue) receipts = receipts.Where(r => r.Transaction.TxnDate <= query.To);
            if (query.SearchPattern is { } p)
            {
                receipts = receipts.Where(r => EF.Functions.ILike(r.Customer!.ContactName, p) || EF.Functions.ILike(r.Transaction.ReferenceNumber!, p));
            }

            var active = receipts.Where(r => r.Transaction.CancelledAt == null);
            var summary = new AmountSummary(await active.CountAsync(), await active.SumAsync(r => (decimal?)r.Transaction.Amount) ?? 0);
            var page = await receipts.OrderByDescending(r => r.Transaction.TxnDate).ThenByDescending(r => r.Transaction.CreatedAt)
                .Select(r => new CustomerReceiptDto(r.TxnId, r.TransactionTypeCode, r.CustomerId, r.Customer!.ContactName,
                    r.SiteAllocation != null ? r.SiteAllocation.SiteId : null,
                    r.SiteAllocation != null ? r.SiteAllocation.Site!.SiteName : null,
                    new MoneyDto(r.TxnId, r.Transaction.TxnDate, r.Transaction.Amount, r.Transaction.PaymentModeCode, r.Transaction.ReferenceNumber,
                        r.Transaction.Remarks, r.Transaction.CancelledAt != null, r.Transaction.CancellationReason)))
                .ToPagedResultAsync(query);
            return new PagedSummaryResult<CustomerReceiptDto, AmountSummary>(page.Items, page.TotalCount, page.Page, page.PageSize, summary);
        }

        public async Task<CustomerReceiptDto> CreateAsync(CreateCustomerReceiptRequest r)
        {
            if (!TransactionTypes.CustomerReceipts.Contains(r.TransactionTypeCode))
            {
                throw new BadRequestException("Choose either a customer advance or a customer payment.");
            }

            var customer = await _db.Set<Customer>().AsNoTracking().Active().FirstOrDefaultAsync(c => c.CustomerId == r.CustomerId)
                ?? throw new NotFoundException("Customer", r.CustomerId);
            Site? site = null;
            if (r.SiteId.HasValue)
            {
                site = await _db.Set<Site>().AsNoTracking().Active().FirstOrDefaultAsync(s => s.SiteId == r.SiteId)
                    ?? throw new NotFoundException("Site", r.SiteId.Value);
                if (site.CustomerId != customer.CustomerId) throw new BadRequestException("The selected site does not belong to this customer.");
            }

            var txn = await _money.CreateAsync(r.TransactionTypeCode, r, r.Amount);
            var receipt = new CustomerReceipt { Transaction = txn, TransactionTypeCode = txn.TransactionTypeCode, CustomerId = customer.CustomerId };
            if (site != null) receipt.SiteAllocation = new CustomerReceiptSite { TxnId = txn.TxnId, SiteId = site.SiteId };
            _db.Add(receipt);
            await _db.SaveChangesAsync();

            return new CustomerReceiptDto(txn.TxnId, txn.TransactionTypeCode, customer.CustomerId, customer.ContactName, site?.SiteId, site?.SiteName,
                MoneyTransactionService.Map(txn));
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, TransactionTypes.CustomerReceipts, reason);
    }
}
