using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Denunciar reviews, comentarios o listas (PLAN-2 fase 17).</summary>
[Authorize]
[Route("reportar")]
public class ReportsController(AppDbContext db, ModerationTargets targets) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Create(string? tipo, int id, string? volver, CancellationToken ct)
    {
        if (ParseTarget(tipo) is not { } type) return NotFound();
        var preview = await targets.PreviewAsync(type, id, ct);
        if (preview is null || preview.IsHidden) return NotFound();
        if (preview.AuthorId == User.UserId()) return BadRequest();

        return View(new ReportFormViewModel { Target = preview, Tipo = tipo!, Id = id, ReturnUrl = LocalOr(volver, preview.Url) });
    }

    [HttpPost("")]
    [EnableRateLimiting(RateLimits.Social)]
    public async Task<IActionResult> Create(ReportFormViewModel input, CancellationToken ct)
    {
        if (ParseTarget(input.Tipo) is not { } type) return NotFound();
        var preview = await targets.PreviewAsync(type, input.Id, ct);
        if (preview is null) return NotFound();
        var me = User.UserId()!;
        if (preview.AuthorId == me) return BadRequest();

        if (!ModelState.IsValid)
        {
            input.Target = preview;
            return View(input);
        }

        var exists = await db.Reports.AnyAsync(r => r.ReporterId == me && r.TargetType == type && r.TargetId == input.Id, ct);
        if (!exists)
        {
            db.Reports.Add(new Report
            {
                ReporterId = me,
                TargetType = type,
                TargetId = input.Id,
                Reason = input.Reason!.Value,
                Details = string.IsNullOrWhiteSpace(input.Details) ? null : input.Details.Trim(),
            });
            await db.SaveChangesAsync(ct);
        }

        TempData["Flash"] = exists ? "Ya lo habías denunciado. Lo está revisando la moderación." : "Gracias por avisar. Lo va a revisar la moderación.";
        return LocalRedirect(LocalOr(input.ReturnUrl, preview.Url));
    }

    public static ReportTarget? ParseTarget(string? tipo) => tipo switch
    {
        "review" => ReportTarget.Review,
        "comentario" => ReportTarget.Comment,
        "lista" => ReportTarget.List,
        _ => null,
    };

    private string LocalOr(string? url, string fallback) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : fallback;
}
