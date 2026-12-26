using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Admin
{
    public interface ISettingsService
    {
        Task<AppSettingsDto> UpdateAsync(UpdateSettingsRequest request);
        Task<ExpenseCategoryDto> CreateCategoryAsync(CreateExpenseCategoryRequest request);
        Task ToggleCategoryAsync(short id);
    }

    public sealed class SettingsService : ISettingsService
    {
        private readonly AppDbContext _db;
        private readonly IAppSettingsProvider _settings;
        private readonly IAuditTrail _audit;

        public SettingsService(AppDbContext db, IAppSettingsProvider settings, IAuditTrail audit)
        {
            _db = db;
            _settings = settings;
            _audit = audit;
        }

        public async Task<AppSettingsDto> UpdateAsync(UpdateSettingsRequest r)
        {
            var s = await _db.Set<AppSetting>().SingleAsync();
            s.CompanyName = r.CompanyName.Trim();
            s.Tagline = r.Tagline.TrimOrNull();
            s.SupportPhone = r.SupportPhone.TrimOrNull();
            s.SupportEmail = r.SupportEmail.TrimOrNull()?.ToLowerInvariant();
            s.DispatchPhone = r.DispatchPhone.TrimOrNull();
            s.OperationsEmail = r.OperationsEmail.TrimOrNull()?.ToLowerInvariant();
            s.CurrencyCode = r.CurrencyCode;
            s.Locale = r.Locale.Trim();
            s.DocumentExpiryWarningDays = r.DocumentExpiryWarningDays;
            s.DefaultReportRangeDays = r.DefaultReportRangeDays;
            s.OtpExpiryMinutes = r.OtpExpiryMinutes;
            s.OtpLength = r.OtpLength;
            _audit.Record(AuditActions.Update, AuditModules.Settings, null, null, r);
            await _db.SaveChangesAsync();
            _settings.Invalidate();
            return ReferenceDataService.ToDto(s);
        }

        public async Task<ExpenseCategoryDto> CreateCategoryAsync(CreateExpenseCategoryRequest request)
        {
            var name = request.Name.Trim();
            if (await _db.Set<ExpenseCategory>().AnyAsync(c => c.CategoryGroup == request.Group && c.Name.ToLower() == name.ToLower()))
            {
                throw new ConflictException($"Category '{name}' already exists.");
            }

            var category = new ExpenseCategory { CategoryGroup = request.Group, Name = name };
            _db.Add(category);
            _audit.Record(AuditActions.Create, AuditModules.Settings, null, null, new { category.CategoryGroup, category.Name });
            await _db.SaveChangesAsync();
            return new ExpenseCategoryDto(category.ExpenseCategoryId, category.CategoryGroup, category.Name, category.IsActive);
        }

        public async Task ToggleCategoryAsync(short id)
        {
            var category = await _db.Set<ExpenseCategory>().FindAsync(id) ?? throw new NotFoundException("ExpenseCategory", id);
            category.IsActive = !category.IsActive;
            _audit.Record(AuditActions.StatusChange, AuditModules.Settings, null, null, new { category.Name, category.IsActive });
            await _db.SaveChangesAsync();
        }
    }
}
