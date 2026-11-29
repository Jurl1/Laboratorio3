using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

/// <summary>Contenido denunciable, listo para mostrar en el panel de moderación.</summary>
public record TargetPreview(ReportTarget Type, int Id, string Text, string AuthorId, string AuthorUserName, string Url, bool IsHidden, string Context);

/// <summary>Resuelve reviews, comentarios y listas por tipo + ID, y aplica las acciones de moderación.</summary>
public sealed class ModerationTargets(AppDbContext db)
{
    public async Task<TargetPreview?> PreviewAsync(ReportTarget type, int id, CancellationToken ct = default)
    {
        switch (type)
        {
            case ReportTarget.Review:
            {
                var r = await db.Reviews.IgnoreQueryFilters()
                    .Where(x => x.Id == id)
                    .Select(x => new
                    {
                        x.Id, x.Body, x.Rating, x.UserId, x.User.UserName, x.IsHidden,
                        TitleName = x.Title.Name, x.Title.TmdbType, x.Title.TmdbId,
                        Season = x.Episode != null ? x.Episode.SeasonNumber : (int?)null,
                        Episode = x.Episode != null ? x.Episode.EpisodeNumber : (int?)null,
                    })
                    .FirstOrDefaultAsync(ct);
                if (r is null) return null;
                var url = r.Season is { } s && r.Episode is { } e
                    ? Display.EpisodeUrl(r.TmdbId, s, e)
                    : Display.TitleUrl(r.TmdbType, r.TmdbId);
                var context = r.Season is { } s2 && r.Episode is { } e2 ? $"{r.TitleName} · {Display.EpisodeCode(s2, e2)}" : r.TitleName;
                return new TargetPreview(type, r.Id, r.Body.Length > 0 ? r.Body : $"(solo puntaje: {r.Rating}/10)", r.UserId, r.UserName ?? "", url + "#reviews", r.IsHidden, $"Review de {context}");
            }
            case ReportTarget.Comment:
            {
                var c = await db.ReviewComments.IgnoreQueryFilters()
                    .Where(x => x.Id == id)
                    .Select(x => new { x.Id, x.Body, x.UserId, x.User.UserName, x.IsHidden, x.ReviewId })
                    .FirstOrDefaultAsync(ct);
                return c is null ? null : new TargetPreview(type, c.Id, c.Body, c.UserId, c.UserName ?? "", $"/reviews/{c.ReviewId}#comentario-{c.Id}", c.IsHidden, "Comentario");
            }
            case ReportTarget.List:
            {
                var l = await db.UserLists.IgnoreQueryFilters()
                    .Where(x => x.Id == id)
                    .Select(x => new { x.Id, x.Name, x.Description, x.UserId, x.User.UserName, x.IsHidden })
                    .FirstOrDefaultAsync(ct);
                return l is null ? null : new TargetPreview(type, l.Id, $"{l.Name}{(l.Description is null ? "" : " — " + l.Description)}", l.UserId, l.UserName ?? "", $"/listas/{l.Id}", l.IsHidden, "Lista");
            }
            default:
                return null;
        }
    }

    /// <summary>Acciones: "ocultar", "mostrar", "spoiler" (solo reviews) y "borrar". Devuelve false si no aplica.</summary>
    public async Task<bool> ApplyAsync(ReportTarget type, int id, string action, CancellationToken ct = default)
    {
        switch (type)
        {
            case ReportTarget.Review:
            {
                var r = await db.Reviews.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
                if (r is null) return false;
                switch (action)
                {
                    case "ocultar": r.IsHidden = true; break;
                    case "mostrar": r.IsHidden = false; break;
                    case "spoiler": r.HasSpoilers = true; break;
                    case "borrar": db.Reviews.Remove(r); break;
                    default: return false;
                }
                break;
            }
            case ReportTarget.Comment:
            {
                var c = await db.ReviewComments.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
                if (c is null) return false;
                switch (action)
                {
                    case "ocultar": c.IsHidden = true; break;
                    case "mostrar": c.IsHidden = false; break;
                    case "borrar": db.ReviewComments.Remove(c); break;
                    default: return false;
                }
                break;
            }
            case ReportTarget.List:
            {
                var l = await db.UserLists.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
                if (l is null) return false;
                switch (action)
                {
                    case "ocultar": l.IsHidden = true; break;
                    case "mostrar": l.IsHidden = false; break;
                    case "borrar": db.UserLists.Remove(l); break;
                    default: return false;
                }
                break;
            }
            default:
                return false;
        }
        await db.SaveChangesAsync(ct);
        return true;
    }
}
