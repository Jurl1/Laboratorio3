using Lab3.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Services;

/// <summary>Promedio, cantidad y distribución (1 a 10) de los puntajes. Cuentan también los "solo puntaje".</summary>
public record RatingSummary(double? Average, int Count, int[] Distribution)
{
    public static RatingSummary Empty => new(null, 0, new int[11]);

    /// <summary>Porcentaje del puntaje <paramref name="rating"/> sobre el total (para el ancho de la barra).</summary>
    public int Percent(int rating) => Count == 0 ? 0 : (int)Math.Round(Distribution[rating] * 100.0 / Count);
}

public static class ReviewStats
{
    public static readonly string[] Sorts = ["utiles", "recientes", "alto", "bajo"];

    public static async Task<RatingSummary> SummaryAsync(IQueryable<Review> ratings, CancellationToken ct)
    {
        var counts = await ratings
            .GroupBy(r => r.Rating)
            .Select(g => new { Rating = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        if (counts.Count == 0) return RatingSummary.Empty;

        var dist = new int[11];
        foreach (var c in counts.Where(c => c.Rating is >= 1 and <= 10)) dist[c.Rating] = c.Count;
        var total = dist.Sum();
        var avg = Enumerable.Range(1, 10).Sum(i => i * dist[i]) / (double)total;
        return new RatingSummary(Math.Round(avg, 1), total, dist);
    }

    /// <summary>Solo las que tienen texto (las "solo puntaje" no se listan, pero cuentan en el promedio).</summary>
    public static IQueryable<Review> WithText(this IQueryable<Review> q) => q.Where(r => r.Body != "");

    public static IQueryable<Review> Sorted(this IQueryable<Review> q, string? sort) => sort switch
    {
        "recientes" => q.OrderByDescending(r => r.CreatedAt),
        "alto" => q.OrderByDescending(r => r.Rating).ThenByDescending(r => r.Likes.Count),
        "bajo" => q.OrderBy(r => r.Rating).ThenByDescending(r => r.Likes.Count),
        _ => q.OrderByDescending(r => r.Likes.Count).ThenByDescending(r => r.CreatedAt), // más útiles
    };

    public static string NormalizeSort(string? sort) => Sorts.Contains(sort) ? sort! : "utiles";
}
