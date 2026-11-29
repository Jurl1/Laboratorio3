using Lab3.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

/// <summary>
/// Borra una vez por día las respuestas de APIs vencidas hace más de un día (PLAN-2 fase 18).
/// El cache funciona igual sin esto: solo evita que la tabla ApiCache crezca para siempre.
/// </summary>
public sealed class CacheCleanup(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CacheCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Primera pasada unos minutos después de arrancar, después cada 24 h.
        await Task.Delay(TimeSpan.FromMinutes(5), clock, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24), clock);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var limit = clock.GetUtcNow().UtcDateTime.AddDays(-1);
                var deleted = await db.ApiCache.Where(c => c.ExpiresAt < limit).ExecuteDeleteAsync(stoppingToken);
                if (deleted > 0) logger.LogInformation("Cache: {Count} respuestas vencidas borradas", deleted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "No se pudo limpiar el cache");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
