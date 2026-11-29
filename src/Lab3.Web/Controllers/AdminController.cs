using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Panel de moderación (PLAN-2 fase 17). Solo rol Admin.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin")]
public class AdminController(AppDbContext db, ModerationTargets targets, UserManager<ApplicationUser> users, TimeProvider clock) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var since = clock.GetUtcNow().UtcDateTime.Date.AddDays(-13);
        var perDay = await db.Reviews.IgnoreQueryFilters()
            .Where(r => r.CreatedAt >= since)
            .GroupBy(r => r.CreatedAt.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return View(new AdminDashboardViewModel
        {
            Users = await db.Users.CountAsync(ct),
            Reviews = await db.Reviews.IgnoreQueryFilters().CountAsync(ct),
            ReviewsWithText = await db.Reviews.IgnoreQueryFilters().CountAsync(r => r.Body != "", ct),
            HiddenReviews = await db.Reviews.IgnoreQueryFilters().CountAsync(r => r.IsHidden, ct),
            Comments = await db.ReviewComments.IgnoreQueryFilters().CountAsync(ct),
            Lists = await db.UserLists.IgnoreQueryFilters().CountAsync(ct),
            PendingReports = await db.Reports.CountAsync(r => r.ResolvedAt == null, ct),
            CachedResponses = await db.ApiCache.CountAsync(ct),
            ReviewsPerDay = Enumerable.Range(0, 14)
                .Select(i => since.AddDays(i))
                .Select(d => (d, perDay.FirstOrDefault(p => p.Day == d)?.Count ?? 0))
                .ToList(),
        });
    }

    // ---------- Denuncias ----------

    [HttpGet("reportes")]
    public async Task<IActionResult> Reports(bool resueltas = false, CancellationToken ct = default)
    {
        var reports = await db.Reports
            .Where(r => resueltas ? r.ResolvedAt != null : r.ResolvedAt == null)
            .OrderByDescending(r => r.CreatedAt)
            .Take(100)
            .Select(r => new { r.Id, r.TargetType, r.TargetId, r.Reason, r.Details, r.CreatedAt, r.ResolvedAt, r.Resolution, Reporter = r.Reporter.UserName })
            .ToListAsync(ct);

        var items = new List<AdminReportItem>();
        foreach (var r in reports)
        {
            var preview = await targets.PreviewAsync(r.TargetType, r.TargetId, ct);
            items.Add(new AdminReportItem(r.Id, r.Reason, r.Details, r.Reporter ?? "", r.CreatedAt, r.ResolvedAt, r.Resolution, r.TargetType, r.TargetId, preview));
        }
        return View(new AdminReportsViewModel { Resolved = resueltas, Items = items });
    }

    [HttpPost("reportes/{id:int}/resolver")]
    public async Task<IActionResult> Resolve(int id, string accion, CancellationToken ct)
    {
        var report = await db.Reports.FindAsync([id], ct);
        if (report is null) return NotFound();

        var applied = accion == "descartar" || await targets.ApplyAsync(report.TargetType, report.TargetId, accion, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var label = accion switch
        {
            "ocultar" => "Contenido ocultado",
            "spoiler" => "Marcada con spoilers",
            "borrar" => "Contenido borrado",
            "descartar" => "Descartada",
            _ => accion,
        };

        // Una acción resuelve todas las denuncias pendientes del mismo contenido.
        var related = await db.Reports
            .Where(r => r.ResolvedAt == null && r.TargetType == report.TargetType && r.TargetId == report.TargetId)
            .ToListAsync(ct);
        foreach (var r in related)
        {
            r.ResolvedAt = now;
            r.ResolvedById = User.UserId();
            r.Resolution = applied ? label : "El contenido ya no existe";
        }
        Log(accion, report.TargetType.ToString(), report.TargetId.ToString(), $"Denuncia #{report.Id}: {report.Reason}");
        await db.SaveChangesAsync(ct);

        TempData["Flash"] = $"Denuncia resuelta: {label.ToLowerInvariant()}.";
        return RedirectToAction(nameof(Reports));
    }

    /// <summary>Deshacer: volver a mostrar un contenido ocultado.</summary>
    [HttpPost("contenido/{tipo}/{id:int}/mostrar")]
    public async Task<IActionResult> Unhide(string tipo, int id, CancellationToken ct)
    {
        if (ReportsController.ParseTarget(tipo) is not { } type) return NotFound();
        if (!await targets.ApplyAsync(type, id, "mostrar", ct)) return NotFound();
        Log("mostrar", type.ToString(), id.ToString(), null);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "El contenido volvió a estar visible.";
        return RedirectToAction(nameof(Reports), new { resueltas = true });
    }

    // ---------- Usuarios ----------

    [HttpGet("usuarios")]
    public async Task<IActionResult> Users(string? q, CancellationToken ct)
    {
        q = (q ?? "").Trim();
        var query = db.Users.AsQueryable();
        if (q.Length > 0)
        {
            var upper = q.ToUpperInvariant();
            query = query.Where(u => u.NormalizedUserName!.Contains(upper) || u.NormalizedEmail!.Contains(upper) || u.DisplayName.Contains(q));
        }

        var list = await query
            .OrderByDescending(u => u.CreatedAt)
            .Take(100)
            .Select(u => new AdminUserItem(u.Id, u.UserName!, u.DisplayName, u.Email!, u.CreatedAt, u.LockoutEnd,
                db.Reviews.IgnoreQueryFilters().Count(r => r.UserId == u.Id),
                db.Reports.Count(r => r.ResolvedAt != null && r.Resolution != "Descartada"
                    && r.TargetType == ReportTarget.Review
                    && db.Reviews.IgnoreQueryFilters().Any(rv => rv.Id == r.TargetId && rv.UserId == u.Id))))
            .ToListAsync(ct);

        var admins = (await users.GetUsersInRoleAsync(Roles.Admin)).Select(a => a.Id).ToHashSet();
        return View(new AdminUsersViewModel { Query = q, Items = list, AdminIds = admins });
    }

    [HttpPost("usuarios/{id}/suspender")]
    public async Task<IActionResult> Suspend(string id, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (user.Id == User.UserId() || await users.IsInRoleAsync(user, Roles.Admin))
        {
            TempData["FlashError"] = "No se puede suspender a un admin.";
            return RedirectToAction(nameof(Users));
        }
        await Suspension.SuspendAsync(users, user);
        Log("suspender", "Usuario", user.UserName!, null);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = $"{user.UserName} quedó suspendido.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost("usuarios/{id}/reactivar")]
    public async Task<IActionResult> Reactivate(string id, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        await Suspension.ReactivateAsync(users, user);
        Log("reactivar", "Usuario", user.UserName!, null);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = $"{user.UserName} fue reactivado.";
        return RedirectToAction(nameof(Users));
    }

    // ---------- Registro ----------

    [HttpGet("registro")]
    public async Task<IActionResult> Log(CancellationToken ct)
    {
        var entries = await db.ModerationLogs
            .OrderByDescending(l => l.CreatedAt)
            .Take(200)
            .Select(l => new AdminLogItem(l.Admin.UserName!, l.Action, l.TargetType, l.TargetId, l.Details, l.CreatedAt))
            .ToListAsync(ct);
        return View(entries);
    }

    private void Log(string action, string targetType, string targetId, string? details) =>
        db.ModerationLogs.Add(new ModerationLog
        {
            AdminId = User.UserId()!,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Details = details,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        });
}
