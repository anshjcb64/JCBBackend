using AshPro.Api.Data;
using AshPro.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Cached read of the single app_setting row (invalidated when settings are saved).</summary>
    public interface IAppSettingsProvider
    {
        Task<AppSetting> GetAsync();
        void Invalidate();
    }

    public sealed class AppSettingsProvider : IAppSettingsProvider
    {
        private const string CacheKey = "app-settings";
        private readonly IMemoryCache _cache;
        private readonly IServiceScopeFactory _scopes;

        public AppSettingsProvider(IMemoryCache cache, IServiceScopeFactory scopes)
        {
            _cache = cache;
            _scopes = scopes;
        }

        public async Task<AppSetting> GetAsync() =>
            (await _cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                return await db.Set<AppSetting>().AsNoTracking().SingleOrDefaultAsync()
                    ?? throw new InvalidOperationException("app_setting has no row. Run backend/database/schema.sql.");
            }))!;

        public void Invalidate() => _cache.Remove(CacheKey);
    }
}
