using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Seguir usuarios, actividad, comentarios y notificaciones (PLAN-2 fase 15).</summary>
public class SocialController(AppDbContext db, Notifier notifier, TimeProvider clock) : Controller
{
    private const int FeedPageSize = 20;

    // ---------- Seguir ----------

    [Authorize]
    [HttpPost("/usuario/{username}/seguir")]
    [EnableRateLimiting(RateLimits.Social)]
    public async Task<IActionResult> Follow(string username, CancellationToken ct)
    {
        var target = await FindUserAsync(username, ct);
        if (target is null) return NotFound();
        var me = User.UserId()!;
        if (target.Id == me) return BadRequest();

        var existing = await db.UserFollows.FindAsync([me, target.Id], ct);
        if (existing is null)
        {
            db.UserFollows.Add(new UserFollow { FollowerId = me, FollowedId = target.Id, CreatedAt = DateTime.UtcNow });
            await notifier.NotifyAsync(target.Id, me, NotificationType.Follow, null, ct);
            TempData["Flash"] = $"Ahora seguís a {target.DisplayName}.";
        }
        else
        {
            db.UserFollows.Remove(existing);
            TempData["Flash"] = $"Dejaste de seguir a {target.DisplayName}.";
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }
        return Redirect($"/usuario/{target.UserName}");
    }

    [HttpGet("/usuario/{username}/seguidores")]
    public Task<IActionResult> Followers(string username, CancellationToken ct) => PeopleListAsync(username, followers: true, ct);

    [HttpGet("/usuario/{username}/seguidos")]
    public Task<IActionResult> Following(string username, CancellationToken ct) => PeopleListAsync(username, followers: false, ct);

    private async Task<IActionResult> PeopleListAsync(string username, bool followers, CancellationToken ct)
    {
        var user = await FindUserAsync(username, ct);
        if (user is null) return NotFound();
        var people = followers
            ? db.UserFollows.Where(f => f.FollowedId == user.Id).OrderByDescending(f => f.CreatedAt).Select(f => f.Follower)
            : db.UserFollows.Where(f => f.FollowerId == user.Id).OrderByDescending(f => f.CreatedAt).Select(f => f.Followed);
        return View("People", new FollowListViewModel
        {
            UserName = user.UserName!,
            DisplayName = user.DisplayName,
            Followers = followers,
            People = await people.Take(200).Select(p => new FollowPerson(p.UserName!, p.DisplayName, p.Bio)).ToListAsync(ct),
        });
    }

    // ---------- Actividad de los que sigo ----------

    [Authorize]
    [HttpGet("/actividad")]
    public async Task<IActionResult> Feed(int pagina = 1, CancellationToken ct = default)
    {
        var me = User.UserId()!;
        var followed = db.UserFollows.Where(f => f.FollowerId == me).Select(f => f.FollowedId);
        var query = db.Reviews.Where(r => followed.Contains(r.UserId));
        var total = await query.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)FeedPageSize));
        pagina = Math.Clamp(pagina, 1, pages);

        return View(new FeedViewModel
        {
            Following = await db.UserFollows.CountAsync(f => f.FollowerId == me, ct),
            Items = await query.OrderByDescending(r => r.UpdatedAt)
                .Skip((pagina - 1) * FeedPageSize).Take(FeedPageSize)
                .ToItems(me).ToListAsync(ct),
            Page = pagina,
            TotalPages = pages,
        });
    }

    // ---------- Review con sus comentarios ----------

    [HttpGet("/reviews/{id:int}")]
    public async Task<IActionResult> Review(int id, CancellationToken ct)
    {
        var me = User.UserId();
        var review = await db.Reviews.Where(r => r.Id == id).ToItems(me).FirstOrDefaultAsync(ct);
        if (review is null) return NotFound();

        var comments = await db.ReviewComments
            .Where(c => c.ReviewId == id)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new CommentItem(c.Id, c.UserId == me, c.User.UserName!, c.User.DisplayName, c.Body, c.CreatedAt))
            .ToListAsync(ct);
        return View(new ReviewThreadViewModel { Review = review, Comments = comments, IsAdmin = User.IsInRole(Roles.Admin) });
    }

    [Authorize]
    [HttpPost("/reviews/{id:int}/comentarios")]
    [EnableRateLimiting(RateLimits.Social)]
    public async Task<IActionResult> Comment(int id, CommentFormViewModel input, CancellationToken ct)
    {
        var review = await db.Reviews.Where(r => r.Id == id).Select(r => new { r.Id, r.UserId }).FirstOrDefaultAsync(ct);
        if (review is null) return NotFound();
        if (!ModelState.IsValid)
        {
            TempData["FlashError"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
            return Redirect($"/reviews/{id}#comentar");
        }

        var me = User.UserId()!;
        var comment = new ReviewComment { ReviewId = id, UserId = me, Body = input.Body.Trim(), CreatedAt = clock.GetUtcNow().UtcDateTime };
        db.ReviewComments.Add(comment);
        await notifier.NotifyAsync(review.UserId, me, NotificationType.Comment, id, ct);
        await db.SaveChangesAsync(ct);
        return Redirect($"/reviews/{id}#comentario-{comment.Id}");
    }

    [Authorize]
    [HttpPost("/comentarios/{id:int}/borrar")]
    public async Task<IActionResult> DeleteComment(int id, CancellationToken ct)
    {
        var comment = await db.ReviewComments.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (comment is null) return NotFound();
        if (comment.UserId != User.UserId() && !User.IsInRole(Roles.Admin)) return StatusCode(StatusCodes.Status403Forbidden);
        db.ReviewComments.Remove(comment);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "Comentario borrado.";
        return Redirect($"/reviews/{comment.ReviewId}#comentarios");
    }

    // ---------- Notificaciones ----------

    [Authorize]
    [HttpGet("/notificaciones")]
    public async Task<IActionResult> Notifications(CancellationToken ct)
    {
        var me = User.UserId()!;
        var items = await db.Notifications
            .Where(n => n.UserId == me)
            .OrderByDescending(n => n.CreatedAt)
            .Take(50)
            .Select(n => new NotificationItem(n.Type, n.Actor.UserName!, n.Actor.DisplayName, n.ReviewId,
                n.Review != null ? n.Review.Title.Name : null, n.CreatedAt, n.ReadAt == null))
            .ToListAsync(ct);

        // Abrir la página las marca como leídas.
        await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, clock.GetUtcNow().UtcDateTime), ct);
        return View(items);
    }

    private Task<ApplicationUser?> FindUserAsync(string username, CancellationToken ct)
    {
        var normalized = username.ToUpperInvariant();
        return db.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, ct);
    }
}
