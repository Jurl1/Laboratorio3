using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;

namespace Lab3.Web.Services.Catalog;

/// <summary>Personas (actores, directores…) y créditos completos de TMDB → DTOs del sitio.</summary>
public static class PeopleMapper
{
    private static readonly Dictionary<string, string> Departments = new()
    {
        ["Acting"] = "Actuación",
        ["Directing"] = "Dirección",
        ["Writing"] = "Guion",
        ["Production"] = "Producción",
        ["Sound"] = "Música y sonido",
        ["Camera"] = "Fotografía",
        ["Editing"] = "Montaje",
        ["Art"] = "Arte",
        ["Costume & Make-Up"] = "Vestuario y maquillaje",
        ["Visual Effects"] = "Efectos visuales",
        ["Lighting"] = "Iluminación",
        ["Crew"] = "Equipo",
        ["Creator"] = "Creación",
    };

    private static readonly Dictionary<string, string> Jobs = new()
    {
        ["Director"] = "Dirección",
        ["Screenplay"] = "Guion",
        ["Writer"] = "Guion",
        ["Teleplay"] = "Guion",
        ["Story"] = "Historia",
        ["Novel"] = "Novela",
        ["Characters"] = "Personajes",
        ["Producer"] = "Producción",
        ["Executive Producer"] = "Producción ejecutiva",
        ["Co-Producer"] = "Coproducción",
        ["Original Music Composer"] = "Música",
        ["Music"] = "Música",
        ["Director of Photography"] = "Dirección de fotografía",
        ["Editor"] = "Montaje",
        ["Casting"] = "Casting",
        ["Creator"] = "Creación",
        ["Production Design"] = "Diseño de producción",
        ["Costume Design"] = "Diseño de vestuario",
        ["Animation Director"] = "Dirección de animación",
        ["Series Composition"] = "Composición de la serie",
    };

    /// <summary>Orden de los departamentos en las páginas (los más buscados primero).</summary>
    private static readonly string[] DepartmentOrder = ["Directing", "Writing", "Creator", "Production", "Sound", "Camera", "Editing", "Art"];

    public static string Department(string? d) => d is not null && Departments.TryGetValue(d, out var es) ? es : d ?? "Equipo";

    public static string Job(string? j) => j is not null && Jobs.TryGetValue(j, out var es) ? es : j ?? "";

    public static PersonCard ToCard(TmdbItem p) => new(
        p.Id,
        p.Name ?? "(sin nombre)",
        p.ProfilePath,
        p.KnownForDepartment is null ? null : Department(p.KnownForDepartment),
        p.KnownFor is { Count: > 0 } kf
            ? string.Join(", ", kf.Take(3).Select(k => k.Title ?? k.Name).Where(n => !string.IsNullOrEmpty(n)))
            : null);

    /// <summary>
    /// Arma la persona. <paramref name="english"/> solo se usa si no hay biografía en español.
    /// Filmografía: sin duplicados, de la más nueva a la más vieja; "Conocido por" = lo más votado.
    /// </summary>
    public static PersonDetail ToPerson(TmdbPerson p, TmdbPerson? english = null)
    {
        var cast = p.CombinedCredits?.Cast ?? [];
        var crew = p.CombinedCredits?.Crew ?? [];

        var acting = cast
            .Where(c => TmdbMapper.TypeOf(c) is not null)
            .GroupBy(c => (c.MediaType, c.Id))
            .Select(g => g.First())
            .Select(c => new PersonCredit(TmdbMapper.ToCard(c, TmdbMapper.TypeOf(c)!.Value), Clean(c.Character), c.EpisodeCount))
            .OrderByDescending(c => c.Card.Year ?? 9999)
            .ToList();

        var crewGroups = crew
            .Where(c => TmdbMapper.TypeOf(c) is not null)
            .GroupBy(c => c.Department ?? "Crew")
            .OrderBy(g => Array.IndexOf(DepartmentOrder, g.Key) is var i && i >= 0 ? i : 99)
            .Select(g => new CreditGroup<PersonCredit>(
                Department(g.Key),
                g.GroupBy(c => (c.MediaType, c.Id))
                    .Select(t => new PersonCredit(
                        TmdbMapper.ToCard(t.First(), TmdbMapper.TypeOf(t.First())!.Value),
                        string.Join(", ", t.Select(c => Job(c.Job)).Where(j => j != "").Distinct()),
                        t.First().EpisodeCount))
                    .OrderByDescending(c => c.Card.Year ?? 9999)
                    .ToList()))
            .ToList();

        var knownFor = (p.KnownForDepartment == "Acting" || crew.Count == 0 ? cast : crew)
            .Where(c => TmdbMapper.TypeOf(c) is not null && !string.IsNullOrEmpty(c.PosterPath))
            .GroupBy(c => (c.MediaType, c.Id))
            .Select(g => g.First())
            .OrderByDescending(c => c.VoteCount)
            .Take(8)
            .Select(c => TmdbMapper.ToCard(c, TmdbMapper.TypeOf(c)!.Value))
            .ToList();

        return new PersonDetail(
            p.Id,
            p.Name,
            Clean(p.Biography) ?? Clean(english?.Biography),
            TmdbMapper.DateOf(p.Birthday),
            TmdbMapper.DateOf(p.Deathday),
            Clean(p.PlaceOfBirth),
            p.ProfilePath,
            p.KnownForDepartment is null ? null : Department(p.KnownForDepartment),
            Clean(p.ImdbId),
            knownFor,
            acting,
            crewGroups);
    }

    /// <summary>Reparto y equipo completos de un título (en series, sumando todas las temporadas).</summary>
    public static FullCredits ToFullCredits(TmdbCredits credits)
    {
        var cast = credits.Cast
            .OrderBy(c => c.Order)
            .ThenByDescending(c => c.TotalEpisodeCount)
            .Select(c => new CreditPerson(
                c.Id,
                c.Name,
                c.ProfilePath,
                Clean(c.Character) ?? (c.Roles is { Count: > 0 } r ? string.Join(" / ", r.Select(x => x.Character).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(3)) : null),
                c.TotalEpisodeCount > 0 ? c.TotalEpisodeCount : null))
            .ToList();

        var crew = credits.Crew
            .GroupBy(c => c.Department ?? "Crew")
            .OrderBy(g => Array.IndexOf(DepartmentOrder, g.Key) is var i && i >= 0 ? i : 99)
            .Select(g => new CreditGroup<CreditPerson>(
                Department(g.Key),
                g.GroupBy(c => c.Id)
                    .Select(p => new CreditPerson(
                        p.Key,
                        p.First().Name,
                        p.First().ProfilePath,
                        string.Join(", ", p.SelectMany(c => c.Jobs?.Select(j => j.Job) ?? [c.Job]).Select(Job).Where(j => j != "").Distinct()),
                        p.Max(c => c.TotalEpisodeCount) is > 0 and var n ? n : null))
                    .ToList()))
            .ToList();

        return new FullCredits(cast, crew);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
