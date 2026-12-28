namespace AshPro.Api.Constants
{
    /// <summary>Versioned route prefixes for every API controller.</summary>
    public static class ApiRoutes
    {
        public const string Base = "api/v1";

        public const string Auth = $"{Base}/auth";
        public const string ReferenceData = $"{Base}/reference-data";
        public const string Settings = $"{Base}/settings";
        public const string ExpenseCategories = $"{Base}/expense-categories";
        public const string Vehicles = $"{Base}/vehicles";
        public const string RentalContracts = $"{Base}/rental-contracts";
        public const string VehicleDocuments = $"{Base}/vehicle-documents";
        public const string MaintenanceServices = $"{Base}/maintenance-services";
        public const string Drivers = $"{Base}/drivers";
        public const string DriverAttendance = $"{Base}/driver-attendance";
        public const string DriverAdvances = $"{Base}/driver-advances";
        public const string Customers = $"{Base}/customers";
        public const string CustomerReceipts = $"{Base}/customer-receipts";
        public const string Sites = $"{Base}/sites";
        public const string Trips = $"{Base}/trips";
        public const string FuelPurchases = $"{Base}/fuel-purchases";
        public const string VehicleExpenses = $"{Base}/vehicle-expenses";
        public const string Officers = $"{Base}/officers";
        public const string OfficerPayments = $"{Base}/officer-payments";
        public const string GeneralExpenses = $"{Base}/general-expenses";
        public const string FinancialTransactions = $"{Base}/financial-transactions";
        public const string Dashboard = $"{Base}/dashboard";
        public const string Reports = $"{Base}/reports";
        public const string Users = $"{Base}/users";
        public const string AuditLogs = $"{Base}/audit-logs";
    }
}
