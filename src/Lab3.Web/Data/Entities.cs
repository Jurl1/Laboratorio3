using Microsoft.AspNetCore.Identity;

namespace Lab3.Web.Data;

// Modelo de datos de PLAN.md §5.

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<Review> Reviews { get; set; } = [];
    public List<Bookmark> Bookmarks { get; set; } = [];
}

/// <summary>Endpoint de TMDB al que pertenece el título.</summary>
public enum TmdbType
{
    Movie = 0,
    Tv = 1,
}

/// <summary>Cache local de un título de TMDB.</summary>
public class Title
{
    public int Id { get; set; }
    public int TmdbId { get; set; }
    public TmdbType TmdbType { get; set; }
    public bool IsAnime { get; set; }
    public string? ImdbId { get; set; }
    public string Name { get; set; } = "";
    public string? OriginalName { get; set; }
    public int? Year { get; set; }
    /// <summary>Estreno o primera emisión. Sin fecha o en el futuro: todavía no se puede reseñar.</summary>
    public DateOnly? ReleaseDate { get; set; }
    public string? Overview { get; set; }
    public string? PosterPath { get; set; }
    public string? BackdropPath { get; set; }
    public string GenresJson { get; set; } = "[]";
    public string? TrailerYoutubeKey { get; set; }
    /// <summary>Duración (películas) o duración de episodio (series), para las estadísticas.</summary>
    public int? RuntimeMinutes { get; set; }
    /// <summary>Saga de TMDB (belongs_to_collection). Solo películas. Sirve para detectar secuelas (PLAN-3 fase 21).</summary>
    public int? CollectionId { get; set; }
    public string? CollectionName { get; set; }
    public DateTime LastSyncedAt { get; set; }

    public List<Review> Reviews { get; set; } = [];
    public List<Bookmark> Bookmarks { get; set; } = [];
    public List<Episode> Episodes { get; set; } = [];

    public bool IsReleased(DateOnly today) => Release.IsReleased(ReleaseDate, today);
}

/// <summary>Regla de estreno: solo se reseña lo que ya salió (fecha de TMDB hoy o antes).</summary>
public static class Release
{
    public static bool IsReleased(DateOnly? releaseDate, DateOnly today) =>
        releaseDate is { } d && d <= today;
}

public class Review
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;

    /// <summary>Null: review de la película o serie completa. Con valor: review de un episodio.</summary>
    public int? EpisodeId { get; set; }
    public Episode? Episode { get; set; }

    /// <summary>Puntaje de 1 a 10.</summary>
    public int Rating { get; set; }
    public string Body { get; set; } = "";
    public bool HasSpoilers { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Oculta por moderación: no aparece en ningún listado (filtro global en AppDbContext).</summary>
    public bool IsHidden { get; set; }

    public List<ReviewLike> Likes { get; set; } = [];
    public List<ReviewComment> Comments { get; set; } = [];
}

/// <summary>
/// Episodio de una serie. Igual que Title: se crea la primera vez que alguien lo reseña.
/// La lista completa de episodios sale de TMDB (cacheada), no de esta tabla.
/// </summary>
public class Episode
{
    public int Id { get; set; }
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;
    public int SeasonNumber { get; set; }
    public int EpisodeNumber { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Nombre en el idioma original de la serie (subtítulo).</summary>
    public string? OriginalName { get; set; }
    public DateOnly? AirDate { get; set; }
    public string? StillPath { get; set; }
    public DateTime LastSyncedAt { get; set; }

    public List<Review> Reviews { get; set; } = [];
}

public class ReviewLike
{
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int ReviewId { get; set; }
    public Review Review { get; set; } = null!;
}

public enum BookmarkStatus
{
    Pendiente = 0,
    Viendo = 1,
    Visto = 2,
    Abandonado = 3,
}

public class Bookmark
{
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;
    public BookmarkStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Respuestas de APIs externas cacheadas (TMDB, YouTube).</summary>
public class ApiCacheEntry
{
    public string Key { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}

// ---------- Moderación (PLAN-2 fase 17) ----------

public enum ReportTarget
{
    Review = 0,
    Comment = 1,
    List = 2,
}

public enum ReportReason
{
    SpoilerSinMarcar = 0,
    Ofensivo = 1,
    Spam = 2,
    Otro = 3,
}

/// <summary>Denuncia de un usuario sobre una review, comentario o lista.</summary>
public class Report
{
    public int Id { get; set; }
    public string ReporterId { get; set; } = "";
    public ApplicationUser Reporter { get; set; } = null!;
    public ReportTarget TargetType { get; set; }
    public int TargetId { get; set; }
    public ReportReason Reason { get; set; }
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedById { get; set; }
    public string? Resolution { get; set; }
}

/// <summary>Registro de cada acción de un admin.</summary>
public class ModerationLog
{
    public int Id { get; set; }
    public string AdminId { get; set; } = "";
    public ApplicationUser Admin { get; set; } = null!;
    public string Action { get; set; } = "";
    public string TargetType { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---------- Listas propias y diario (PLAN-2 fase 14) ----------

/// <summary>Lista personalizada (como las listas de IMDb): pública o privada, ordenable.</summary>
public class UserList
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsPublic { get; set; } = true;
    /// <summary>Oculta por moderación.</summary>
    public bool IsHidden { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<UserListItem> Items { get; set; } = [];
}

public class UserListItem
{
    public int ListId { get; set; }
    public UserList List { get; set; } = null!;
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;
    public int Position { get; set; }
    public string? Note { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Diario: cada vez que alguien vio un título, con fecha.</summary>
public class WatchLog
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;
    public DateOnly WatchedOn { get; set; }
    public bool IsRewatch { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---------- Social (PLAN-2 fase 15) ----------

public class UserFollow
{
    public string FollowerId { get; set; } = "";
    public ApplicationUser Follower { get; set; } = null!;
    public string FollowedId { get; set; } = "";
    public ApplicationUser Followed { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ReviewComment
{
    public int Id { get; set; }
    public int ReviewId { get; set; }
    public Review Review { get; set; } = null!;
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public string Body { get; set; } = "";
    /// <summary>Oculto por moderación.</summary>
    public bool IsHidden { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum NotificationType
{
    Follow = 0,
    Like = 1,
    Comment = 2,
}

/// <summary>Notificación en el sitio (la campanita): te siguieron, les gustó o comentaron tu review.</summary>
public class Notification
{
    public int Id { get; set; }
    /// <summary>Quien la recibe.</summary>
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    /// <summary>Quien la causó.</summary>
    public string ActorId { get; set; } = "";
    public ApplicationUser Actor { get; set; } = null!;
    public NotificationType Type { get; set; }
    public int? ReviewId { get; set; }
    public Review? Review { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}

// ---------- Importar de IMDb (PLAN-2 fase 16) ----------

public enum ImportStatus
{
    Pendiente = 0,
    Procesando = 1,
    Terminado = 2,
    Error = 3,
}

public class ImportJob
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public ImportStatus Status { get; set; }
    public int Total { get; set; }
    public int Processed { get; set; }
    public int Imported { get; set; }
    public int Skipped { get; set; }
    public string? Error { get; set; }
    /// <summary>Contenido del CSV (se borra al terminar).</summary>
    public string? Csv { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
}

/// <summary>Episodio marcado como visto por un usuario (el ✓ de cada episodio, como en Jellyfin).</summary>
public class EpisodeWatch
{
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int EpisodeId { get; set; }
    public Episode Episode { get; set; } = null!;
    public DateTime WatchedAt { get; set; } = DateTime.UtcNow;
}

// ---------- Favoritos (PLAN-3 fases 19 a 21) ----------

/// <summary>Película, serie o anime favorito de un usuario. PK (UserId, TitleId).</summary>
public class FavoriteTitle
{
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Persona de TMDB guardada en la base (PLAN-3 fase 20). Solo lo mínimo para listar y relacionar:
/// la biografía y la filmografía siguen saliendo del cache de TMDB.
/// </summary>
public class Person
{
    public int Id { get; set; }
    public int TmdbId { get; set; }
    public string Name { get; set; } = "";
    public string? ProfilePath { get; set; }
    public string? KnownForDepartment { get; set; }
    public DateTime LastSyncedAt { get; set; }
}

/// <summary>Actor favorito de un usuario. PK (UserId, PersonId).</summary>
public class FavoritePerson
{
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public int PersonId { get; set; }
    public Person Person { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Por qué una película es novedad para quien tiene favoritos (PLAN-3 fase 21).</summary>
public enum ReleaseReason
{
    /// <summary>Otra entrega de la saga de una película favorita.</summary>
    Saga = 0,
    /// <summary>Película nueva de un actor favorito.</summary>
    Actor = 1,
}

/// <summary>
/// Novedad detectada en TMDB: "la saga X tiene una película nueva" o "el actor Z tiene una película nueva".
/// Es global (no por usuario): el feed de cada uno se arma cruzando con sus favoritos.
/// Únicos: (TitleId, CollectionId) y (TitleId, PersonId). Los NULL no chocan entre sí, así que cada
/// tipo de novedad queda protegido por su índice sin índices filtrados (SQL portable).
/// </summary>
public class RelatedRelease
{
    public int Id { get; set; }
    public int TitleId { get; set; }
    public Title Title { get; set; } = null!;
    public ReleaseReason Reason { get; set; }
    public int? CollectionId { get; set; }
    public string? CollectionName { get; set; }
    public int? PersonId { get; set; }
    public Person? Person { get; set; }
    /// <summary>Papel del actor (solo Reason = Actor).</summary>
    public string? Character { get; set; }
    public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Una búsqueda de actor por foto (PLAN-3 fase 22). La foto no se guarda nunca: solo su hash.
/// Sirve para el tope diario y para ver el uso en phpMyAdmin.
/// </summary>
public class PhotoSearch
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    /// <summary>SHA-256 de la imagen (hex, 64 caracteres).</summary>
    public string ImageHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>El candidato más probable, si TMDB lo encontró.</summary>
    public int? MatchedPersonId { get; set; }
    public Person? MatchedPerson { get; set; }
}
