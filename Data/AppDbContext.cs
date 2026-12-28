using System.Data;
using System.Linq.Expressions;
using AshPro.Api.Constants;
using AshPro.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace AshPro.Api.Data
{
    /// <summary>
    /// EF Core mapping onto the Supabase PostgreSQL schema defined in backend/database/schema.sql.
    /// The database owns the schema (no EF migrations); table/column names follow snake_case via
    /// UseSnakeCaseNamingConvention, so only keys, relationships and views are configured here.
    /// Soft-deleted master rows are excluded explicitly with <see cref="QueryExtensions.Active{T}"/> rather than a
    /// global filter, so historical trips and transactions of an archived vehicle or driver stay visible.
    /// </summary>
    public class AppDbContext : DbContext
    {
        public const string Schema = "ashpro";

        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        /// <summary>Rows of a simple lookup table such as <c>vehicle_status</c>.</summary>
        public IQueryable<LookupItem> Lookup(string table) => Set<LookupItem>(table).AsNoTracking();

        /// <summary>SQL <c>CAST(json AS text)</c>, so jsonb columns can be searched with ILIKE. Query use only.</summary>
        public static string JsonText(string? json) => throw new NotSupportedException("Only for use inside LINQ queries.");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultSchema(Schema);
            modelBuilder.HasDbFunction(typeof(AppDbContext).GetMethod(nameof(JsonText))!)
                .HasTranslation(args => new SqlUnaryExpression(ExpressionType.Convert, args[0], typeof(string), new StringTypeMapping("text", DbType.String)));

            ConfigureLookups(modelBuilder);
            ConfigureIdentity(modelBuilder);
            ConfigureClients(modelBuilder);
            ConfigureFleet(modelBuilder);
            ConfigureCrew(modelBuilder);
            ConfigureMoney(modelBuilder);
            ConfigureViews(modelBuilder);
        }

        private static void ConfigureLookups(ModelBuilder b)
        {
            foreach (var table in LookupTables.Simple)
            {
                b.SharedTypeEntity<LookupItem>(table, e =>
                {
                    e.ToTable(table);
                    e.HasKey(x => x.Code);
                });
            }

            b.Entity<Role>(e =>
            {
                e.HasKey(x => x.Code);
                e.HasMany(x => x.Permissions).WithOne().HasForeignKey(x => x.RoleCode);
            });
            b.Entity<RolePermission>().HasKey(x => new { x.RoleCode, x.PermissionCode });
            b.Entity<PaymentMode>().HasKey(x => x.Code);
            b.Entity<TransactionType>().HasKey(x => x.Code);
            b.Entity<SiteStatus>().HasKey(x => x.Code);
            b.Entity<AttendanceStatus>().HasKey(x => x.Code);
            b.Entity<ExpenseCategory>(e =>
            {
                e.HasKey(x => x.ExpenseCategoryId);
                e.Property(x => x.ExpenseCategoryId).UseIdentityAlwaysColumn();
                e.HasAlternateKey(x => new { x.ExpenseCategoryId, x.CategoryGroup });
            });
            b.Entity<AppSetting>(e =>
            {
                e.HasKey(x => x.AppSettingId);
                e.Property(x => x.UpdatedAt).ValueGeneratedOnAddOrUpdate();
            });
        }

        private static void ConfigureIdentity(ModelBuilder b)
        {
            b.Entity<AppUser>(e =>
            {
                e.HasKey(x => x.UserId);
                e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleCode);
            });
            b.Entity<OneTimeCode>().HasKey(x => x.OneTimeCodeId);
            b.Entity<AuditLog>(e =>
            {
                e.HasKey(x => x.AuditLogId);
                e.Property(x => x.AuditLogId).UseIdentityAlwaysColumn();
                e.Property(x => x.OldValue).HasColumnType("jsonb");
                e.Property(x => x.NewValue).HasColumnType("jsonb");
                e.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorUserId);
            });
        }

        private static void ConfigureClients(ModelBuilder b)
        {
            b.Entity<Customer>().HasKey(x => x.CustomerId);
            b.Entity<Site>(e =>
            {
                e.HasKey(x => x.SiteId);
                e.Property(x => x.SiteStatusCode).ValueGeneratedOnAdd();
                e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId);
                e.HasMany(x => x.Rates).WithOne().HasForeignKey(x => x.SiteId);
            });
            b.Entity<SiteRate>().HasKey(x => x.SiteRateId);
        }

        private static void ConfigureFleet(ModelBuilder b)
        {
            b.Entity<Vehicle>(e =>
            {
                e.HasKey(x => x.VehicleId);
                e.Property(x => x.VehicleStatusCode).ValueGeneratedOnAdd();
                e.HasMany(x => x.RentalContracts).WithOne(x => x.Vehicle).HasForeignKey(x => x.VehicleId);
            });
            b.Entity<VehicleOwner>().HasKey(x => x.OwnerId);
            b.Entity<RentalContract>(e =>
            {
                e.HasKey(x => x.RentalContractId);
                e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId);
            });
            b.Entity<VehicleDocument>(e =>
            {
                e.HasKey(x => x.VehicleDocumentId);
                e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);
            });
            b.Entity<MaintenanceEntry>(e =>
            {
                e.ToTable("maintenance_service");
                e.HasKey(x => x.MaintenanceServiceId);
                e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);
                e.HasOne(x => x.VehicleExpense).WithMany().HasForeignKey(x => x.VehicleExpenseTxnId);
            });
        }

        private static void ConfigureCrew(ModelBuilder b)
        {
            b.Entity<Driver>(e =>
            {
                e.HasKey(x => x.DriverId);
                e.Property(x => x.DriverStatusCode).ValueGeneratedOnAdd();
                e.HasOne(x => x.AssignedVehicle).WithMany().HasForeignKey(x => x.AssignedVehicleId);
                e.HasOne(x => x.BankAccount).WithOne().HasForeignKey<DriverBankAccount>(x => x.DriverId);
                e.HasMany(x => x.WageRates).WithOne().HasForeignKey(x => x.DriverId);
            });
            b.Entity<DriverBankAccount>().HasKey(x => x.DriverId);
            b.Entity<DriverWageRate>().HasKey(x => x.DriverWageRateId);
            b.Entity<DriverAttendance>(e =>
            {
                e.HasKey(x => x.DriverAttendanceId);
                e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId);
                e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);
                e.HasMany(x => x.Deductions).WithOne().HasForeignKey(x => x.DriverAttendanceId);
            });
            b.Entity<AttendanceDeduction>().HasKey(x => new { x.DriverAttendanceId, x.DeductionTypeCode });
            b.Entity<Trip>(e =>
            {
                e.HasKey(x => x.TripId);
                e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);
                e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId);
                e.HasOne(x => x.Site).WithMany().HasForeignKey(x => x.SiteId);
            });
        }

        private static void ConfigureMoney(ModelBuilder b)
        {
            b.Entity<MoneyTransaction>().HasKey(x => x.TxnId);

            ConfigureDetail<CustomerReceipt>(b).HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId);
            b.Entity<CustomerReceipt>().HasOne(x => x.SiteAllocation).WithOne().HasForeignKey<CustomerReceiptSite>(x => x.TxnId);
            b.Entity<CustomerReceiptSite>(e =>
            {
                e.HasKey(x => x.TxnId);
                e.HasOne(x => x.Site).WithMany().HasForeignKey(x => x.SiteId);
            });

            ConfigureDetail<DriverAdvance>(b).HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId);
            ConfigureDetail<RentalPayment>(b).HasOne(x => x.RentalContract).WithMany().HasForeignKey(x => x.RentalContractId);

            var fuel = ConfigureDetail<FuelPurchase>(b);
            fuel.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);
            fuel.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId);

            var vehicleExpense = ConfigureDetail<VehicleExpense>(b);
            vehicleExpense.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);
            vehicleExpense.HasOne(x => x.ExpenseCategory).WithMany().HasForeignKey(x => x.ExpenseCategoryId);

            b.Entity<Officer>(e =>
            {
                e.HasKey(x => x.OfficerId);
                e.HasMany(x => x.Payments).WithOne(x => x.Officer).HasForeignKey(x => x.OfficerId);
            });
            ConfigureDetail<OfficerPayment>(b).HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId);

            ConfigureDetail<GeneralExpense>(b).HasOne(x => x.ExpenseCategory).WithMany().HasForeignKey(x => x.ExpenseCategoryId);
        }

        private static Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> ConfigureDetail<T>(ModelBuilder b)
            where T : MoneyTransactionDetail
        {
            var e = b.Entity<T>();
            e.HasKey(x => x.TxnId);
            e.HasOne(x => x.Transaction).WithOne().HasForeignKey<T>(x => x.TxnId);
            return e;
        }

        private static void ConfigureViews(ModelBuilder b)
        {
            b.Entity<TripBillingView>().HasNoKey().ToView("v_trip_billing");
            b.Entity<AttendanceWageView>().HasNoKey().ToView("v_attendance_wage");
            b.Entity<DriverCurrentWageView>().HasNoKey().ToView("v_driver_current_wage");
            b.Entity<LedgerView>().HasNoKey().ToView("v_ledger");
            b.Entity<CustomerBalanceView>().HasNoKey().ToView("v_customer_balance");
            b.Entity<SiteProgressView>().HasNoKey().ToView("v_site_progress");
            b.Entity<VehicleOdometerView>().HasNoKey().ToView("v_vehicle_odometer");
            b.Entity<RentalContractBalanceView>().HasNoKey().ToView("v_rental_contract_balance");
        }
    }
}
