namespace AshPro.Api.Contracts
{
    /// <summary>
    /// Input formats that mirror the CHECK constraints and domains in schema.sql, so bad input gets a clear
    /// 400 message from the API instead of a database error. Keep each pattern identical to its SQL counterpart.
    /// </summary>
    public static class Formats
    {
        public const string Phone = @"^\+?[0-9]{10,15}$";                 // domain phone_number
        public const string PhoneMessage = "Enter a phone number of 10 to 15 digits, optionally starting with +.";

        public const string Upi = @"^[A-Za-z0-9._-]{2,}@[A-Za-z]{2,}$";    // driver.upi_id
        public const string UpiMessage = "Enter a UPI ID like name@okaxis (letters, digits, dot, dash or underscore before @, letters after).";

        public const string Gstin = "^[0-9]{2}[A-Za-z]{5}[0-9]{4}[A-Za-z][1-9A-Za-z][Zz][0-9A-Za-z]$";   // domain gstin_code (stored upper-case)
        public const string GstinMessage = "Enter a 15-character GSTIN, for example 22AAAAA0000A1Z5.";

        public const string Ifsc = "^[A-Za-z]{4}0[A-Za-z0-9]{6}$";         // domain ifsc_code (stored upper-case)
        public const string IfscMessage = "Enter an 11-character IFSC, for example SBIN0001234.";

        public const string AccountNumber = "^[0-9]{9,18}$";               // driver_bank_account.account_number
        public const string AccountNumberMessage = "Enter a bank account number of 9 to 18 digits.";

        public const string Registration = "^[A-Za-z0-9-]{4,20}$";         // domain registration_number (stored upper-case)
        public const string RegistrationMessage = "Enter a registration number of 4 to 20 letters, digits or dashes, without spaces.";
    }
}
