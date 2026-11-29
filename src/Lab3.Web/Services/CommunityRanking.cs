using Lab3.Web.Data;
using Lab3.Web.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

public record RankedTitle(TitleCard Card, double Score, double Average, int Votes);

/// <summary>
/// "Top Lab3": ranking de la comunidad con el promedio bayesiano de IMDb
/// WR = v/(v+m)·R + m/(v+m)·C. Con pocos votos un título no puede saltar al primer puesto.
/// </summary>
public sealed class CommunityRanking(AppDbContext db)
{
    /// <summary>Votos mínimos "de confianza" (m). Bajo porque la comunidad es chica.</summary>
    public const int MinVotes = 3;

    public async Task<List<RankedTitle>> TopAsync(ExploreKind kind, int take = 100, CancellationToken ct = default)
    {
        // Solo puntajes de la película o serie completa (no de episodios).
        var ratings = db.Reviews.Where(r => r.EpisodeId == null);
        ratings = kind switch
        {
            ExploreKind.Pelicula => ratings.Where(r => r.Title.TmdbType == TmdbType.Movie && !r.Title.IsAnime),
            ExploreKind.Serie => ratings.Where(r => r.Title.TmdbType == TmdbType.Tv && !r.Title.IsAnime),
            _ => ratings.Where(r => r.Title.IsAnime),
        };

        var stats = await ratings
            .GroupBy(r => r.TitleId)
            .Select(g => new { TitleId = g.Key, Avg = g.Average(r => (double)r.Rating), Votes = g.Count() })
            .ToListAsync(ct);
        if (stats.Count == 0) return [];

        var totalVotes = stats.Sum(s => s.Votes);
        var c = stats.Sum(s => s.Avg * s.Votes) / totalVotes;
        const double m = MinVotes;

        var top = stats
            .Select(s => new { s.TitleId, s.Avg, s.Votes, Score = s.Votes / (s.Votes + m) * s.Avg + m / (s.Votes + m) * c })
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.Votes)
            .Take(take)
            .ToList();

        var ids = top.Select(t => t.TitleId).ToList();
        var titles = await db.Titles.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);

        return top
            .Where(t => titles.ContainsKey(t.TitleId))
            .Select(t =>
            {
                var title = titles[t.TitleId];
                var card = new TitleCard(title.TmdbType, title.TmdbId, title.Name, title.Year, title.PosterPath, Math.Round(t.Avg, 1), title.IsAnime);
                return new RankedTitle(card, Math.Round(t.Score, 2), Math.Round(t.Avg, 1), t.Votes);
            })
            .ToList();
    }
}
