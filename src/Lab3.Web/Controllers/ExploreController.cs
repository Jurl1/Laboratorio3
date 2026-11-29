using Lab3.Web.Models;
using Lab3.Web.Services;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Mvc;

namespace Lab3.Web.Controllers;

/// <summary>Explorar el catálogo: listas (popular, Top 100, en cines…) y filtros (PLAN-2 fase 10).</summary>
public class ExploreController(IExploreService explore, CommunityRanking ranking) : Controller
{
    private const int CommunityPageSize = 20;

    [HttpGet("/explorar")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var query = ExploreQuery.Parse(Request.Query);

        List<Lab3.Web.Services.Tmdb.TmdbGenre> genres = [];
        List<ProviderOption> providers = [];
        try
        {
            genres = await explore.GetGenresAsync(query.Kind, ct);
            providers = await explore.GetProvidersAsync(query.Kind, ct);
        }
        catch (CatalogUnavailableException) { }

        var heading = Heading(query, genres);

        // Top Lab3: sale de la base, no de TMDB.
        if (!query.HasFilters && query.List == "comunidad")
        {
            var top = await ranking.TopAsync(query.Kind, 100, ct);
            var pages = Math.Max(1, (int)Math.Ceiling(top.Count / (double)CommunityPageSize));
            var page = Math.Clamp(query.Page, 1, pages);
            var slice = top.Skip((page - 1) * CommunityPageSize).Take(CommunityPageSize).ToList();
            return View(new ExploreViewModel
            {
                Query = query,
                Heading = heading,
                Items = slice.Select(r => r.Card).ToList(),
                Page = page,
                TotalPages = pages,
                RankOffset = (page - 1) * CommunityPageSize,
                Community = slice.ToDictionary(r => (r.Card.Type, r.Card.TmdbId), r => (r.Average, r.Votes)),
                Genres = genres,
                Providers = providers,
            });
        }

        try
        {
            var result = await explore.GetAsync(query, ct);
            return View(new ExploreViewModel
            {
                Query = query,
                Heading = heading,
                Items = result.Items,
                Page = result.Page,
                TotalPages = result.TotalPages,
                RankOffset = query.IsTopList ? (result.Page - 1) * 20 : null,
                Genres = genres,
                Providers = providers,
            });
        }
        catch (CatalogUnavailableException ex)
        {
            return View(new ExploreViewModel { Query = query, Heading = heading, CatalogError = ex.Message, Genres = genres, Providers = providers });
        }
    }

    private static string Heading(ExploreQuery q, List<Lab3.Web.Services.Tmdb.TmdbGenre> genres)
    {
        var kind = q.Kind switch { ExploreKind.Serie => "Series", ExploreKind.Anime => "Anime", _ => "Películas" };
        if (q.HasFilters)
        {
            var names = genres.Where(g => q.Genres.Contains(g.Id)).Select(g => g.Name).ToList();
            return names.Count > 0 ? $"{kind}: {string.Join(", ", names)}" : $"{kind} filtradas";
        }
        var list = ExploreQuery.ListsFor(q.Kind).FirstOrDefault(l => l.Key == q.List).Label ?? "Populares";
        return $"{kind} · {list}";
    }
}
