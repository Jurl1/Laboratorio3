using System.Globalization;
using Lab3.Web.Data;
using Lab3.Web.Services.Tmdb;

namespace Lab3.Web.Services.Catalog;

/// <summary>Ficha técnica de un título (PLAN-2 fase 13).</summary>
public static class FactsMapper
{
    private static readonly Dictionary<string, string> Statuses = new()
    {
        ["Released"] = "Estrenada",
        ["Post Production"] = "En posproducción",
        ["In Production"] = "En producción",
        ["Planned"] = "Planeada",
        ["Rumored"] = "Rumor",
        ["Canceled"] = "Cancelada",
        ["Returning Series"] = "En emisión",
        ["Ended"] = "Finalizada",
        ["Pilot"] = "Piloto",
    };

    public static TitleFacts ToFacts(TmdbItem item, TmdbType type, string region)
    {
        var keywords = (item.Keywords?.Keywords ?? item.Keywords?.Results ?? [])
            .Where(k => k.Id != 210024) // "anime" ya se muestra como tipo
            .Take(15)
            .Select(k => new KeywordRef(k.Id, k.Name))
            .ToList();

        return new TitleFacts(
            Certification(item, type, region),
            item.Status is { } s ? Statuses.GetValueOrDefault(s, s) : null,
            item.Budget > 0 ? item.Budget : null,
            item.Revenue > 0 ? item.Revenue : null,
            (type == TmdbType.Tv ? item.Networks : item.ProductionCompanies)?.Select(c => c.Name).Where(n => n != "").Take(5).ToList() ?? [],
            item.CreatedBy?.Select(c => c.Name).Where(n => n != "").ToList() ?? [],
            item.ProductionCountries?.Select(c => CountryName(c.Iso, c.Name)).Distinct().ToList() ?? [],
            item.SpokenLanguages?.Select(l => LanguageName(l.Iso, l.EnglishName ?? l.Name)).Distinct().ToList() ?? [],
            item.BelongsToCollection is { } col ? new CollectionRef(col.Id, col.Name, col.PosterPath, col.BackdropPath) : null,
            keywords);
    }

    /// <summary>Clasificación de Argentina; si no hay, la de EE. UU. (aclarando el país).</summary>
    public static string? Certification(TmdbItem item, TmdbType type, string region)
    {
        string? For(string country) => type == TmdbType.Movie
            ? item.ReleaseDates?.Results.FirstOrDefault(r => r.Iso == country)?.ReleaseDates
                .Select(d => d.Certification?.Trim()).FirstOrDefault(c => !string.IsNullOrEmpty(c))
            : item.ContentRatings?.Results.FirstOrDefault(r => r.Iso == country)?.Rating?.Trim() is { Length: > 0 } r2 ? r2 : null;

        if (For(region) is { } local) return local;
        return For("US") is { } us ? $"{us} (EE. UU.)" : null;
    }

    // .NET devuelve los nombres de países e idiomas en inglés: se traducen los más comunes.
    private static readonly Dictionary<string, string> Countries = new()
    {
        ["AR"] = "Argentina", ["US"] = "Estados Unidos", ["GB"] = "Reino Unido", ["ES"] = "España", ["MX"] = "México",
        ["FR"] = "Francia", ["DE"] = "Alemania", ["IT"] = "Italia", ["JP"] = "Japón", ["KR"] = "Corea del Sur",
        ["CN"] = "China", ["HK"] = "Hong Kong", ["TW"] = "Taiwán", ["IN"] = "India", ["CA"] = "Canadá",
        ["AU"] = "Australia", ["NZ"] = "Nueva Zelanda", ["BR"] = "Brasil", ["CL"] = "Chile", ["CO"] = "Colombia",
        ["UY"] = "Uruguay", ["PE"] = "Perú", ["IE"] = "Irlanda", ["BE"] = "Bélgica", ["NL"] = "Países Bajos",
        ["SE"] = "Suecia", ["NO"] = "Noruega", ["DK"] = "Dinamarca", ["FI"] = "Finlandia", ["PL"] = "Polonia",
        ["RU"] = "Rusia", ["TR"] = "Turquía", ["CH"] = "Suiza", ["AT"] = "Austria", ["PT"] = "Portugal",
        ["CZ"] = "República Checa", ["HU"] = "Hungría", ["ZA"] = "Sudáfrica", ["TH"] = "Tailandia", ["IL"] = "Israel",
        ["IS"] = "Islandia", ["GR"] = "Grecia", ["RO"] = "Rumania", ["UA"] = "Ucrania", ["PH"] = "Filipinas",
    };

    private static readonly Dictionary<string, string> LanguageNames = new()
    {
        ["es"] = "Español", ["en"] = "Inglés", ["ja"] = "Japonés", ["ko"] = "Coreano", ["fr"] = "Francés",
        ["de"] = "Alemán", ["it"] = "Italiano", ["pt"] = "Portugués", ["zh"] = "Chino", ["cn"] = "Cantonés",
        ["ru"] = "Ruso", ["hi"] = "Hindi", ["ar"] = "Árabe", ["tr"] = "Turco", ["sv"] = "Sueco",
        ["no"] = "Noruego", ["da"] = "Danés", ["fi"] = "Finlandés", ["nl"] = "Neerlandés", ["pl"] = "Polaco",
        ["he"] = "Hebreo", ["th"] = "Tailandés", ["el"] = "Griego", ["la"] = "Latín", ["uk"] = "Ucraniano",
    };

    public static string CountryName(string iso, string fallback) => Countries.GetValueOrDefault(iso, fallback);

    public static string LanguageName(string iso, string? fallback) => LanguageNames.GetValueOrDefault(iso, fallback ?? iso);

    /// <summary>"US$ 63.000.000" (TMDB informa presupuesto y recaudación en dólares).</summary>
    public static string Money(long amount) => "US$ " + amount.ToString("N0", CultureInfo.GetCultureInfo("es-AR"));
}
