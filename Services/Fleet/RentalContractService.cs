using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Fleet
{
    public interface IRentalContractService
    {
        Task<PagedResult<RentalContractDto>> GetAllAsync(RentalContractListQuery query);
        Task<RentalContractDto> CreateAsync(CreateRentalContractRequest request);
        Task ReleaseAsync(Guid id, DateOnly releasedOn);
        Task<MoneyDto> AddPaymentAsync(Guid id, RentalPaymentRequest request);
        /// <summary>Adds owner (re-used by phone) and contract to the unit of work without saving.</summary>
        Task<RentalContract> StageContractAsync(Guid vehicleId, RentalTermsInput terms);
    }

    public sealed class RentalContractService : IRentalContractService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IMoneyTransactionService _money;
        private readonly IAuditTrail _audit;

        public RentalContractService(AppDbContext db, ILookupValidator lookups, IMoneyTransactionService money, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _money = money;
            _audit = audit;
        }

        public Task<PagedResult<RentalContractDto>> GetAllAsync(RentalContractListQuery query)
        {
            var contracts = _db.Set<RentalContract>().AsNoTracking();
            if (query.VehicleId.HasValue) contracts = contracts.Where(c => c.VehicleId == query.VehicleId);
            if (query.ActiveOnly) contracts = contracts.Where(c => c.ReleasedOn == null);
            if (query.SearchPattern is { } p)
            {
                contracts = contracts.Where(c => EF.Functions.ILike(c.Owner!.FullName, p) || EF.Functions.ILike(c.Vehicle!.RegistrationNumber, p));
            }

            return (from c in contracts.OrderByDescending(c => c.HiredOn)
                    join b in _db.Set<RentalContractBalanceView>() on c.RentalContractId equals b.RentalContractId
                    select new RentalContractDto(c.RentalContractId, c.VehicleId, c.Vehicle!.RegistrationNumber, c.OwnerId,
                        c.Owner!.FullName, c.Owner.Phone, c.RentBasisCode, c.RentRate, c.HiredOn, c.ReleasedOn,
                        b.AccruedRent, b.AmountPaid, b.AccruedRent > b.AmountPaid ? b.AccruedRent - b.AmountPaid : 0, c.Notes))
                .ToPagedResultAsync(query);
        }

        public async Task<RentalContractDto> CreateAsync(CreateRentalContractRequest request)
        {
            var vehicle = await _db.Set<Vehicle>().AsNoTracking().Active().FirstOrDefaultAsync(v => v.VehicleId == request.VehicleId)
                ?? throw new NotFoundException("Vehicle", request.VehicleId);
            if (vehicle.OwnershipTypeCode != SchemaValues.OwnershipRented)
            {
                throw new BadRequestException("Rental contracts can only be added to rented vehicles.");
            }

            var contract = await StageContractAsync(vehicle.VehicleId, request);
            await _db.SaveChangesAsync();
            var page = await GetAllAsync(new RentalContractListQuery { VehicleId = vehicle.VehicleId, PageSize = PaginationParams.MaxPageSize });
            return page.Items.First(c => c.Id == contract.RentalContractId);
        }

        public async Task<RentalContract> StageContractAsync(Guid vehicleId, RentalTermsInput terms)
        {
            await _lookups.RequireAsync(LookupTables.RentBasis, terms.RentBasisCode, "rent basis");
            var phone = terms.OwnerPhone.TrimOrNull();
            var owner = phone == null ? null : await _db.Set<VehicleOwner>().FirstOrDefaultAsync(o => o.Phone == phone);
            if (owner == null)
            {
                owner = new VehicleOwner { FullName = terms.OwnerName.Trim(), Phone = phone };
                _db.Add(owner);
            }

            var contract = new RentalContract
            {
                VehicleId = vehicleId,
                OwnerId = owner.OwnerId,
                RentBasisCode = terms.RentBasisCode,
                RentRate = terms.RentRate,
                HiredOn = terms.HiredOn,
                Notes = terms.Notes.TrimOrNull()
            };
            _db.Add(contract);
            _audit.Record(AuditActions.Create, AuditModules.RentalContract, contract.RentalContractId, null,
                new { vehicleId, owner.FullName, contract.RentBasisCode, contract.RentRate, contract.HiredOn });
            return contract;
        }

        public async Task ReleaseAsync(Guid id, DateOnly releasedOn)
        {
            var contract = await _db.Set<RentalContract>().FindRequiredAsync(id);
            if (contract.ReleasedOn.HasValue) throw new ConflictException("This contract has already been released.");
            if (releasedOn < contract.HiredOn) throw new BadRequestException("Release date cannot be before the hire date.");

            contract.ReleasedOn = releasedOn;
            _audit.Record(AuditActions.Update, AuditModules.RentalContract, id, null, new { ReleasedOn = releasedOn });
            await _db.SaveChangesAsync();
        }

        public async Task<MoneyDto> AddPaymentAsync(Guid id, RentalPaymentRequest request)
        {
            await _db.Set<RentalContract>().FindRequiredAsync(id);
            var txn = await _money.CreateAsync(TransactionTypes.RentalPayment, request, request.Amount);
            _db.Add(new RentalPayment { Transaction = txn, TransactionTypeCode = txn.TransactionTypeCode, RentalContractId = id });
            await _db.SaveChangesAsync();
            return MoneyTransactionService.Map(txn);
        }
    }
}
