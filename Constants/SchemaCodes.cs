namespace AshPro.Api.Constants
{
    // These are identifiers the database schema itself pins with CHECK constraints or seed rows
    // (schema.sql). They are part of the code ↔ schema contract, not configurable values:
    // all display labels, lists, thresholds and role assignments are read from the database.

    /// <summary>Capability codes from the <c>permission</c> table, checked by <c>[RequirePermission]</c>.</summary>
    public static class Permissions
    {
        public const string DataRead = "DATA_READ";
        public const string OperationsWrite = "OPERATIONS_WRITE";
        public const string MasterDataManage = "MASTER_DATA_MANAGE";
        public const string RecordsVoid = "RECORDS_VOID";
        public const string FinanceView = "FINANCE_VIEW";
        public const string FinancePost = "FINANCE_POST";
        public const string UsersManage = "USERS_MANAGE";
        public const string AuditView = "AUDIT_VIEW";
        public const string SettingsManage = "SETTINGS_MANAGE";
        public const string SuperAdminManage = "SUPER_ADMIN_MANAGE";
    }

    /// <summary>Codes of <c>transaction_type</c>; each maps to exactly one detail (subtype) table.</summary>
    public static class TransactionTypes
    {
        public const string CustomerAdvance = "CUSTOMER_ADVANCE";
        public const string CustomerPayment = "CUSTOMER_PAYMENT";
        public const string DriverAdvance = "DRIVER_ADVANCE";
        public const string RentalPayment = "RENTAL_PAYMENT";
        public const string FuelPurchase = "FUEL_PURCHASE";
        public const string VehicleExpense = "VEHICLE_EXPENSE";
        public const string OfficerPayment = "OFFICER_PAYMENT";
        public const string GeneralExpense = "GENERAL_EXPENSE";

        public static readonly string[] CustomerReceipts = [CustomerAdvance, CustomerPayment];
    }

    /// <summary>Values pinned by CHECK constraints in schema.sql.</summary>
    public static class SchemaValues
    {
        public const string OwnershipRented = "RENTED";
        public const string ExpenseGroupVehicle = "VEHICLE";
        public const string ExpenseGroupGeneral = "GENERAL";
        public const string DirectionIn = "IN";
        public const string DirectionOut = "OUT";
        public const string OtpPurposeLogin = "LOGIN";
        public const string OtpPurposePasswordReset = "PASSWORD_RESET";
    }

    /// <summary>Codes of <c>audit_action</c>.</summary>
    public static class AuditActions
    {
        public const string Create = "CREATE";
        public const string Update = "UPDATE";
        public const string Delete = "DELETE";
        public const string Cancel = "CANCEL";
        public const string StatusChange = "STATUS_CHANGE";
    }

    /// <summary>Codes of <c>audit_module</c>.</summary>
    public static class AuditModules
    {
        public const string Vehicle = "VEHICLE";
        public const string VehicleDocument = "VEHICLE_DOCUMENT";
        public const string RentalContract = "RENTAL_CONTRACT";
        public const string Driver = "DRIVER";
        public const string DriverAttendance = "DRIVER_ATTENDANCE";
        public const string Customer = "CUSTOMER";
        public const string Site = "SITE";
        public const string SiteRate = "SITE_RATE";
        public const string Trip = "TRIP";
        public const string Maintenance = "MAINTENANCE";
        public const string MoneyTransaction = "MONEY_TRANSACTION";
        public const string User = "USER";
        public const string Settings = "SETTINGS";
        public const string Officer = "OFFICER";
    }

    /// <summary>Lookup table names served by /reference-data and validated by <c>ILookupValidator</c>.</summary>
    public static class LookupTables
    {
        public const string VehicleType = "vehicle_type";
        public const string VehicleStatus = "vehicle_status";
        public const string OwnershipType = "ownership_type";
        public const string RentBasis = "rent_basis";
        public const string FuelType = "fuel_type";
        public const string DocumentType = "document_type";
        public const string ContractType = "contract_type";
        public const string PaymentTerm = "payment_term";
        public const string Shift = "shift";
        public const string DriverStatus = "driver_status";
        public const string DeductionType = "deduction_type";
        public const string AuditAction = "audit_action";
        public const string AuditModule = "audit_module";
        public const string Permission = "permission";

        /// <summary>Simple (code, label, sort_order) tables mapped to one shared EF entity type.</summary>
        public static readonly string[] Simple =
        [
            VehicleType, VehicleStatus, OwnershipType, RentBasis, FuelType, DocumentType, ContractType,
            PaymentTerm, Shift, DriverStatus, DeductionType, AuditAction, AuditModule, Permission
        ];
    }
}
