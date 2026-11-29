using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

/// <summary>Notificaciones en el sitio (PLAN-2 fase 15). No manda mails.</summary>
public sealed class Notifier(AppDbContext db, IHttpContextAccessor http)
{
    private int? _unread;

    /// <summary>Agrega la notificación (se guarda con el SaveChanges del que llama). Nunca a uno mismo.</summary>
    public async Task NotifyAsync(string recipientId, string actorId, NotificationType type, int? reviewId, CancellationToken ct = default)
    {
        if (recipientId == actorId) return;
        // Evitar repetidas sin leer (ej: like, quitar like, like otra vez).
        var duplicate = await db.Notifications.AnyAsync(n => n.UserId == recipientId && n.ActorId == actorId
            && n.Type == type && n.ReviewId == reviewId && n.ReadAt == null, ct);
        if (duplicate) return;
        db.Notifications.Add(new Notification { UserId = recipientId, ActorId = actorId, Type = type, ReviewId = reviewId, CreatedAt = DateTime.UtcNow });
    }

    /// <summary>Cantidad sin leer del usuario actual (una consulta por request, para la campanita).</summary>
    public async Task<int> UnreadAsync()
    {
        if (_unread is { } n) return n;
        var me = http.HttpContext?.User.UserId();
        _unread = me is null ? 0 : await db.Notifications.CountAsync(x => x.UserId == me && x.ReadAt == null);
        return _unread.Value;
    }
}
