using System.ComponentModel.DataAnnotations;
using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.YouTube;
using Lab3.Web.Services;

namespace Lab3.Web.Models;

// ---------- Cuenta ----------

public class RegisterViewModel
{
    [Required(ErrorMessage = "Elegí un nombre de usuario.")]
    [StringLength(30, MinimumLength = 3, ErrorMessage = "Entre 3 y 30 caracteres.")]
    [RegularExpression("^[a-zA-Z0-9._-]+$", ErrorMessage = "Solo letras, números, punto, guion y guion bajo.")]
    [Display(Name = "Usuario")]
    public string UserName { get; set; } = "";

    [Required(ErrorMessage = "Ingresá tu nombre.")]
    [StringLength(50, ErrorMessage = "Máximo 50 caracteres.")]
    [Display(Name = "Nombre para mostrar")]
    public string DisplayName { get; set; } = "";

    [Required(ErrorMessage = "Ingresá tu mail.")]
    [EmailAddress(ErrorMessage = "El mail no es válido.")]
    [StringLength(256)]
    [Display(Name = "Mail")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Ingresá una contraseña.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mínimo 8 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Repetí la contraseña.")]
    [Compare(nameof(Password), ErrorMessage = "Las contraseñas no coinciden.")]
    [DataType(DataType.Password)]
    [Display(Name = "Repetir contraseña")]
    public string ConfirmPassword { get; set; } = "";
}

public class LoginViewModel
{
    [Required(ErrorMessage = "Ingresá tu usuario o mail.")]
    [Display(Name = "Usuario o mail")]
    public string Login { get; set; } = "";

    [Required(ErrorMessage = "Ingresá tu contraseña.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña")]
    public string Password { get; set; } = "";

    [Display(Name = "Recordarme")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ProfileViewModel
{
    public string? AvatarUrl { get; set; }
    public string UserName { get; set; } = "";
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Ingresá tu nombre.")]
    [StringLength(50, ErrorMessage = "Máximo 50 caracteres.")]
    [Display(Name = "Nombre para mostrar")]
    public string DisplayName { get; set; } = "";

    [StringLength(500, ErrorMessage = "Máximo 500 caracteres.")]
    [Display(Name = "Sobre mí")]
    public string? Bio { get; set; }
}

public class ChangePasswordViewModel
{
    [Required(ErrorMessage = "Ingresá tu contraseña actual.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña actual")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Ingresá la nueva contraseña.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mínimo 8 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Nueva contraseña")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "Repetí la nueva contraseña.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Las contraseñas no coinciden.")]
    [DataType(DataType.Password)]
    [Display(Name = "Repetir nueva contraseña")]
    public string ConfirmPassword { get; set; } = "";
}

public class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Ingresá tu mail.")]
    [EmailAddress(ErrorMessage = "El mail no es válido.")]
    [Display(Name = "Mail")]
    public string Email { get; set; } = "";
}

public class ResetPasswordViewModel
{
    [Required] public string UserId { get; set; } = "";
    [Required] public string Token { get; set; } = "";

    [Required(ErrorMessage = "Ingresá la nueva contraseña.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mínimo 8 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Nueva contraseña")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Repetí la contraseña.")]
    [Compare(nameof(Password), ErrorMessage = "Las contraseñas no coinciden.")]
    [DataType(DataType.Password)]
    [Display(Name = "Repetir contraseña")]
    public string ConfirmPassword { get; set; } = "";
}

// ---------- Catálogo ----------

/// <summary>Una review lista para mostrar.</summary>
public record ReviewItem(
    int Id,
    string UserName,
    string DisplayName,
    int Rating,
    string Body,
    bool HasSpoilers,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int LikeCount,
    bool LikedByMe,
    bool IsMine,
    // Datos del título (para el home y el perfil).
    TmdbType TitleType,
    int TitleTmdbId,
    string TitleName,
    string? TitlePoster,
    // Solo reviews de episodios.
    int? Season = null,
    int? Episode = null,
    string? EpisodeName = null,
    int CommentCount = 0,
    string? AuthorAvatar = null)
{
    public bool IsEpisode => Season is not null && Episode is not null;

    /// <summary>Solo puntaje, sin texto.</summary>
    public bool IsRatingOnly => string.IsNullOrWhiteSpace(Body);

    /// <summary>Página del título o del episodio reseñado.</summary>
    public string TargetUrl => IsEpisode
        ? Display.EpisodeUrl(TitleTmdbId, Season!.Value, Episode!.Value)
        : Display.TitleUrl(TitleType, TitleTmdbId);

    /// <summary>"T1 E3": para mostrar junto al nombre de la serie.</summary>
    public string? EpisodeCode => IsEpisode ? Display.EpisodeCode(Season!.Value, Episode!.Value) : null;
}

public class HomeViewModel
{
    /// <summary>"Porque le diste 9 a X": recomendaciones de TMDB a partir de un título que te gustó.</summary>
    public string? BecauseYouLiked { get; set; }
    public int? BecauseYouLikedRating { get; set; }
    public List<TitleCard> ForYou { get; set; } = [];
    /// <summary>Series que estás "Viendo".</summary>
    public List<TitleCard> ContinueWatching { get; set; } = [];
    public HomeLists? Lists { get; set; }
    public string? CatalogError { get; set; }
    public List<ReviewItem> LatestReviews { get; set; } = [];
}

public class SearchViewModel
{
    public string Query { get; set; } = "";
    public string Tab { get; set; } = "peliculas";
    public int Page { get; set; } = 1;
    public int TotalPages { get; set; }
    public List<TitleCard> Movies { get; set; } = [];
    public List<TitleCard> Series { get; set; } = [];
    public List<TitleCard> Anime { get; set; } = [];
    public List<PersonCard> People { get; set; } = [];
    public string? CatalogError { get; set; }

    public List<TitleCard> Current => Tab switch
    {
        "series" => Series,
        "anime" => Anime,
        _ => Movies,
    };
}

public class TitleViewModel
{
    public required TitleDetail Detail { get; init; }
    public required int TitleId { get; init; }
    public double? CommunityAverage { get; init; }
    public int CommunityCount { get; init; }
    public List<ReviewItem> Reviews { get; init; } = [];
    public ReviewItem? MyReview { get; init; }
    public BookmarkStatus? MyBookmark { get; init; }
    public bool YouTubeEnabled { get; init; }
    public Lab3.Web.Services.RatingSummary Summary { get; init; } = Lab3.Web.Services.RatingSummary.Empty;
    /// <summary>Reviews con texto (las listadas), con los filtros aplicados.</summary>
    public int ReviewCount { get; init; }
    public string ReviewSort { get; init; } = "utiles";
    public bool HideSpoilers { get; init; }
    public int ReviewPage { get; init; } = 1;
    public int ReviewPages { get; init; } = 1;
    /// <summary>Episodios vistos por temporada (para el progreso en la fila de temporadas).</summary>
    public Dictionary<int, int> WatchedBySeason { get; init; } = [];
    /// <summary>Mis listas (para "Agregar a una lista").</summary>
    public List<(int Id, string Name)> MyLists { get; init; } = [];
    /// <summary>False si todavía no se estrenó: no se puede reseñar.</summary>
    public bool IsReleased { get; init; } = true;
    public bool IsFavorite { get; init; }
}

public class ReviewFormViewModel
{
    public TmdbType Type { get; set; }
    public int TmdbId { get; set; }
    public string TitleName { get; set; } = "";
    public int? TitleYear { get; set; }
    public string? TitlePoster { get; set; }
    public bool IsEdit { get; set; }

    /// <summary>Página que se reseña (título o episodio). El form postea a {BaseUrl}/review.</summary>
    public string BaseUrl { get; set; } = "";
    /// <summary>Solo reviews de episodio: "T1 E3 · Nombre".</summary>
    public string? EpisodeLabel { get; set; }
    /// <summary>Nombre del episodio en el idioma original (subtítulo).</summary>
    public string? EpisodeOriginalName { get; set; }

    [Required(ErrorMessage = "Elegí un puntaje.")]
    [Range(1, 10, ErrorMessage = "El puntaje va de 1 a 10.")]
    [Display(Name = "Puntaje")]
    public int? Rating { get; set; }

    /// <summary>Opcional: sin texto queda como "solo puntaje" (como en IMDb).</summary>
    [StringLength(5000, ErrorMessage = "Máximo 5000 caracteres.")]
    [Display(Name = "Review (opcional)")]
    public string? Body { get; set; }

    [Display(Name = "Contiene spoilers")]
    public bool HasSpoilers { get; set; }
}

public class VideosViewModel
{
    public List<YouTubeVideo> Videos { get; set; } = [];
    public string? Error { get; set; }
}

// ---------- Usuarios y listas ----------

public record BookmarkItem(TmdbType Type, int TmdbId, string Name, int? Year, string? PosterPath, bool IsAnime, BookmarkStatus Status, DateTime CreatedAt);

public class UserProfileViewModel
{
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsMe { get; set; }
    /// <summary>Todos los puntajes (con o sin texto).</summary>
    public int RatingCount { get; set; }
    public int Followers { get; set; }
    public int Following { get; set; }
    public bool IAmFollowing { get; set; }
    public List<ReviewItem> Reviews { get; set; } = [];
    public List<BookmarkItem> Bookmarks { get; set; } = [];
}

public class MyListsViewModel
{
    public string Status { get; set; } = "todos";
    public Dictionary<BookmarkStatus, int> Counts { get; set; } = [];
    public List<BookmarkItem> Items { get; set; } = [];
}

// ---------- API (fetch) ----------

public record BookmarkRequest(string Tipo, int TmdbId, BookmarkStatus? Status);

public record WatchRequest(int TmdbId, int Temporada, int? Episodio, bool Visto);

public record RatingRequest(string Tipo, int TmdbId, int? Puntaje, int? Temporada = null, int? Episodio = null);

// ---------- Temporadas y episodios ----------

/// <summary>Un episodio en una lista, con los puntajes de la comunidad y el mío.</summary>
public record EpisodeRow(EpisodeSummary Episode, double? CommunityAverage, int CommunityCount, int? MyRating, bool IsReleased, bool Watched = false);

/// <summary>Lista paginada de episodios (temporada o grupo) + datos para las imágenes de reemplazo.</summary>
public class EpisodeListViewModel
{
    public required TitleDetail Series { get; init; }
    public List<EpisodeRow> Rows { get; init; } = [];
    /// <summary>Póster de la temporada: reemplazo si no hay imagen del episodio ni fondo de la serie.</summary>
    public string? SeasonPoster { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
    public int TotalCount { get; init; }
    public string Query { get; init; } = "";
    /// <summary>URL base para los links de paginación (sin ?pagina).</summary>
    public string BaseUrl { get; init; } = "";
}

public class SeasonViewModel
{
    public required TitleDetail Series { get; init; }
    public required SeasonDetail Season { get; init; }
    /// <summary>Episodios de la temporada que marqué como vistos (de los ya emitidos).</summary>
    public int WatchedCount { get; init; }
    public int ReleasedCount { get; init; }
    public required EpisodeListViewModel List { get; init; }
    public List<EpisodeGroupInfo> Groups { get; init; } = [];
}

public class EpisodeGroupViewModel
{
    public required TitleDetail Series { get; init; }
    public required EpisodeGroupDetail Group { get; init; }
    public required EpisodeGroupPart Part { get; init; }
    public int PartIndex { get; init; }
    public required EpisodeListViewModel List { get; init; }
    public List<EpisodeGroupInfo> Groups { get; init; } = [];
}

public class EpisodeViewModel
{
    public required TitleDetail Series { get; init; }
    public required SeasonDetail Season { get; init; }
    public required EpisodeSummary Episode { get; init; }
    public EpisodeSummary? Previous { get; init; }
    public EpisodeSummary? Next { get; init; }
    public EpisodeCredits? Credits { get; init; }
    public bool Watched { get; init; }
    public Lab3.Web.Services.RatingSummary Summary { get; init; } = Lab3.Web.Services.RatingSummary.Empty;
    public double? CommunityAverage { get; init; }
    public int CommunityCount { get; init; }
    public List<ReviewItem> Reviews { get; init; } = [];
    public ReviewItem? MyReview { get; init; }
    public bool IsReleased { get; init; }

    public string Url => Display.EpisodeUrl(Series.TmdbId, Episode.Season, Episode.Number);
}

// ---------- Explorar ----------

public class ExploreViewModel
{
    public required ExploreQuery Query { get; init; }
    public string Heading { get; init; } = "";
    public List<TitleCard> Items { get; init; } = [];
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
    /// <summary>Con valor: se muestra el puesto (#1, #2…) en listas tipo Top.</summary>
    public int? RankOffset { get; init; }
    /// <summary>Top Lab3: promedio y cantidad de votos de la comunidad por título.</summary>
    public Dictionary<(TmdbType, int), (double Avg, int Votes)> Community { get; init; } = [];
    public List<Lab3.Web.Services.Tmdb.TmdbGenre> Genres { get; init; } = [];
    public List<ProviderOption> Providers { get; init; } = [];
    public string? CatalogError { get; init; }
}

/// <summary>Estrellas para puntuar con un click (título o episodio).</summary>
public record QuickRatingModel(string Tipo, int TmdbId, int? Season, int? Episode, int? Current, bool CanRate, string LoginUrl);

// ---------- Personas ----------

public class PeoplePageViewModel
{
    public List<PersonCard> People { get; init; } = [];
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}

public class CreditsViewModel
{
    public required TitleDetail Detail { get; init; }
    public required FullCredits Credits { get; init; }
}

// ---------- Sagas y galería ----------

public class CollectionViewModel
{
    public required CollectionDetail Collection { get; init; }
    /// <summary>TMDB IDs de las películas de la saga que ya vi (puntuadas o en "Visto").</summary>
    public HashSet<int> Seen { get; init; } = [];
}

public class GalleryViewModel
{
    public required TitleDetail Detail { get; init; }
    public required Gallery Gallery { get; init; }
}

// ---------- Moderación ----------

public class ReportFormViewModel
{
    public TargetPreview? Target { get; set; }
    [Required] public string Tipo { get; set; } = "";
    public int Id { get; set; }
    public string? ReturnUrl { get; set; }

    [Required(ErrorMessage = "Elegí un motivo.")]
    [Display(Name = "Motivo")]
    public ReportReason? Reason { get; set; }

    [StringLength(500, ErrorMessage = "Máximo 500 caracteres.")]
    [Display(Name = "Detalles (opcional)")]
    public string? Details { get; set; }
}

public class AdminDashboardViewModel
{
    public int Users { get; init; }
    public int Reviews { get; init; }
    public int ReviewsWithText { get; init; }
    public int HiddenReviews { get; init; }
    public int Comments { get; init; }
    public int Lists { get; init; }
    public int PendingReports { get; init; }
    public int CachedResponses { get; init; }
    public List<(DateTime Day, int Count)> ReviewsPerDay { get; init; } = [];
}

public record AdminReportItem(int Id, ReportReason Reason, string? Details, string Reporter, DateTime CreatedAt, DateTime? ResolvedAt, string? Resolution,
    ReportTarget TargetType, int TargetId, TargetPreview? Target);

public class AdminReportsViewModel
{
    public bool Resolved { get; init; }
    public List<AdminReportItem> Items { get; init; } = [];
}

public record AdminUserItem(string Id, string UserName, string DisplayName, string Email, DateTime CreatedAt, DateTimeOffset? LockoutEnd, int Reviews, int Sanctions);

public class AdminUsersViewModel
{
    public string Query { get; init; } = "";
    public List<AdminUserItem> Items { get; init; } = [];
    public HashSet<string> AdminIds { get; init; } = [];
}

public record AdminLogItem(string Admin, string Action, string TargetType, string TargetId, string? Details, DateTime CreatedAt);

// ---------- Listas propias, diario y próximamente ----------

public class ListFormViewModel
{
    [Required(ErrorMessage = "Poné un nombre a la lista.")]
    [StringLength(100, ErrorMessage = "Máximo 100 caracteres.")]
    [Display(Name = "Nombre")]
    public string Name { get; set; } = "";

    [StringLength(500, ErrorMessage = "Máximo 500 caracteres.")]
    [Display(Name = "Descripción (opcional)")]
    public string? Description { get; set; }

    [Display(Name = "Pública (la ve cualquiera)")]
    public bool IsPublic { get; set; } = true;
}

public class AddToListViewModel
{
    public string Tipo { get; set; } = "";
    public int TmdbId { get; set; }
    public int? ListId { get; set; }
    [StringLength(100)]
    public string? NewListName { get; set; }
}

public record ListSummary(int Id, string Name, string? Description, bool IsPublic, int Count, DateTime UpdatedAt, List<string?> Posters);

public record ListItemView(int TitleId, TmdbType Type, int TmdbId, string Name, int? Year, string? PosterPath, bool IsAnime, string? Note, int Position);

public class ListDetailViewModel
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public bool IsPublic { get; init; }
    public string OwnerUserName { get; init; } = "";
    public string OwnerDisplayName { get; init; } = "";
    public DateTime UpdatedAt { get; init; }
    public bool IsMine { get; init; }
    public List<ListItemView> Items { get; init; } = [];
}

public record DiaryEntry(int Id, DateOnly WatchedOn, bool IsRewatch, TmdbType Type, int TmdbId, string Name, int? Year, string? PosterPath, int? MyRating);

public record UpcomingItem(DateOnly? Date, TmdbType Type, int TmdbId, string Name, string? PosterPath, string What, string Url);


// ---------- Social ----------

public record FollowPerson(string UserName, string DisplayName, string? Bio);

public class FollowListViewModel
{
    public string UserName { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public bool Followers { get; init; }
    public List<FollowPerson> People { get; init; } = [];
}

public class FeedViewModel
{
    /// <summary>todo, seguidos o favoritos.</summary>
    public string Filter { get; init; } = "todo";
    public int Following { get; init; }
    /// <summary>Títulos + actores favoritos.</summary>
    public int Favorites { get; init; }
    public List<FeedEntry> Entries { get; init; } = [];
    public DateOnly Today { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}

/// <summary>Una tarjeta del feed: una review de alguien que sigo o una novedad de mis favoritos.</summary>
public record FeedEntry(DateTime At, ReviewItem? Review, ReleaseItem? Release);

/// <summary>Película nueva relacionada con mis favoritos (PLAN-3 fase 21).</summary>
public record ReleaseItem(
    TmdbType Type,
    int TmdbId,
    string Name,
    int? Year,
    string? PosterPath,
    bool IsAnime,
    DateOnly? ReleaseDate,
    List<ReleaseReasonItem> Reasons,
    DateTime DetectedAt,
    BookmarkStatus? MyBookmark);

/// <summary>Saga: Source = nombre de la saga. Actor: Source = nombre del actor.</summary>
public record ReleaseReasonItem(ReleaseReason Reason, string? Source, int? PersonTmdbId, string? Character);

public record CommentItem(int Id, bool IsMine, string UserName, string DisplayName, string Body, DateTime CreatedAt);

public class ReviewThreadViewModel
{
    public required ReviewItem Review { get; init; }
    public List<CommentItem> Comments { get; init; } = [];
    public bool IsAdmin { get; init; }
}

public class CommentFormViewModel
{
    [Required(ErrorMessage = "Escribí un comentario.")]
    [StringLength(2000, MinimumLength = 2, ErrorMessage = "Entre 2 y 2000 caracteres.")]
    public string Body { get; set; } = "";
}

public record NotificationItem(NotificationType Type, string ActorUserName, string ActorName, int? ReviewId, string? TitleName, DateTime CreatedAt, bool Unread);


// ---------- Perfil: estadísticas, importar, borrar cuenta ----------

public record ImportJobItem(int Id, ImportStatus Status, int Total, int Processed, int Imported, int Skipped, string? Error, DateTime CreatedAt, DateTime? FinishedAt)
{
    public int Percent => Total == 0 ? 100 : (int)Math.Round(Processed * 100.0 / Total);
}

public class DeleteAccountViewModel
{
    [Required(ErrorMessage = "Ingresá tu contraseña para confirmar.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña")]
    public string Password { get; set; } = "";
}

public record StatBar(string Label, int Count);

public class StatsViewModel
{
    public string UserName { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public RatingSummary Summary { get; init; } = RatingSummary.Empty;
    public int WithText { get; init; }
    public int EpisodeRatings { get; init; }
    public int Movies { get; init; }
    public int Series { get; init; }
    public int Anime { get; init; }
    public int MovieHours { get; init; }
    public List<StatBar> Genres { get; init; } = [];
    public List<StatBar> Decades { get; init; } = [];
    public int Year { get; init; }
    public int RatingsThisYear { get; init; }
    public int DiaryThisYear { get; init; }
    public List<ReviewItem> TopThisYear { get; init; } = [];
}

// ---------- Favoritos (PLAN-3) ----------

public class FavoritesViewModel
{
    public string UserName { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public bool IsMe { get; init; }
    /// <summary>peliculas, series, anime o actores.</summary>
    public string Tab { get; init; } = "peliculas";
    public Dictionary<string, int> Counts { get; init; } = [];
    public List<TitleCard> Titles { get; init; } = [];
    public List<PersonCard> People { get; init; } = [];
}

/// <summary>Botón de favorito: a dónde postea, si ya es favorito y a dónde volver tras el login.</summary>
public record FavoriteButton(string Action, bool IsFavorite, string ReturnUrl);

// ---------- Búsqueda de actor por foto (PLAN-3 fase 22) ----------

public class PhotoSearchViewModel
{
    /// <summary>False si no hay Gemini__ApiKey: la página avisa que no está disponible.</summary>
    public bool Enabled { get; init; }
    public string? Error { get; set; }
    /// <summary>Motivo técnico del error (solo para el admin): key inválida, modelo inexistente, sin cuota…</summary>
    public string? ErrorDetail { get; set; }
    /// <summary>El primero es el más probable.</summary>
    public List<PhotoMatch> Matches { get; set; } = [];
    public int DailyLimit { get; init; }
    public int UsedToday { get; set; }
    /// <summary>True después de un POST (para mostrar resultados o el error).</summary>
    public bool Searched { get; set; }
}

/// <summary>Un candidato confirmado en TMDB. Confidence: "Alta", "Media" o "Baja".</summary>
public record PhotoMatch(PersonCard Person, string Confidence, bool Low, bool IsFavorite);
