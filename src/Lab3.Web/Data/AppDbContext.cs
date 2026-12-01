using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Lab3.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Title> Titles => Set<Title>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Episode> Episodes => Set<Episode>();
    public DbSet<ReviewLike> ReviewLikes => Set<ReviewLike>();
    public DbSet<Bookmark> Bookmarks => Set<Bookmark>();
    public DbSet<ApiCacheEntry> ApiCache => Set<ApiCacheEntry>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ModerationLog> ModerationLogs => Set<ModerationLog>();
    public DbSet<UserList> UserLists => Set<UserList>();
    public DbSet<UserListItem> UserListItems => Set<UserListItem>();
    public DbSet<WatchLog> WatchLogs => Set<WatchLog>();
    public DbSet<UserFollow> UserFollows => Set<UserFollow>();
    public DbSet<ReviewComment> ReviewComments => Set<ReviewComment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();
    public DbSet<EpisodeWatch> EpisodeWatches => Set<EpisodeWatch>();
    public DbSet<FavoriteTitle> FavoriteTitles => Set<FavoriteTitle>();
    public DbSet<Person> People => Set<Person>();
    public DbSet<FavoritePerson> FavoritePeople => Set<FavoritePerson>();
    public DbSet<RelatedRelease> RelatedReleases => Set<RelatedRelease>();
    public DbSet<PhotoSearch> PhotoSearches => Set<PhotoSearch>();

    /// <summary>
    /// Columna auxiliar de Reviews: EpisodeId o 0. MySQL no tiene índices filtrados y trata los NULL como distintos,
    /// así que "una review por título" + "una por episodio" se arma con un único índice (UserId, TitleId, EpisodeKey).
    /// </summary>
    public const string ReviewEpisodeKey = "EpisodeKey";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // MySQL guarda DATETIME sin zona: todas las fechas de la app son UTC, así que se leen como UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
        // El proveedor de MySQL crea columnas DATE para DateOnly pero no sabe leerlas: se guardan como DateTime.
        configurationBuilder.Properties<DateOnly>().HaveConversion<DateOnlyConverter>().HaveColumnType("date");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetReviewEpisodeKeys();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        SetReviewEpisodeKeys();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void SetReviewEpisodeKeys()
    {
        foreach (var entry in ChangeTracker.Entries<Review>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Property<int>(ReviewEpisodeKey).CurrentValue = entry.Entity.EpisodeId ?? 0;
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.DisplayName).HasMaxLength(50);
            e.Property(u => u.AvatarUrl).HasMaxLength(500);
            e.Property(u => u.Bio).HasMaxLength(500);
        });

        builder.Entity<Title>(e =>
        {
            e.HasIndex(t => new { t.TmdbType, t.TmdbId }).IsUnique();
            e.Property(t => t.Name).HasMaxLength(300);
            e.Property(t => t.OriginalName).HasMaxLength(300);
            e.Property(t => t.ImdbId).HasMaxLength(20);
            e.Property(t => t.PosterPath).HasMaxLength(200);
            e.Property(t => t.BackdropPath).HasMaxLength(200);
            e.Property(t => t.TrailerYoutubeKey).HasMaxLength(50);
            e.Property(t => t.CollectionName).HasMaxLength(200);
            e.HasIndex(t => t.CollectionId);
        });

        builder.Entity<Review>(e =>
        {
            // Lo ocultado por moderación no aparece en ningún lado. Admin y dueño usan IgnoreQueryFilters().
            e.HasQueryFilter(r => !r.IsHidden);
            // Una review por usuario por título (EpisodeKey = 0) y otra por cada episodio (EpisodeKey = EpisodeId).
            e.Property<int>(ReviewEpisodeKey);
            e.HasIndex("UserId", "TitleId", ReviewEpisodeKey)
                .IsUnique()
                .HasDatabaseName("IX_Reviews_UserId_TitleId_EpisodeKey");
            e.HasIndex(r => r.EpisodeId);
            e.HasOne(r => r.Episode).WithMany(ep => ep.Reviews).HasForeignKey(r => r.EpisodeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(r => r.CreatedAt);
            e.Property(r => r.Body).HasMaxLength(5000);
            e.ToTable(t => t.HasCheckConstraint("CK_Reviews_Rating", "Rating BETWEEN 1 AND 10"));
            e.HasOne(r => r.User).WithMany(u => u.Reviews).HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.Title).WithMany(t => t.Reviews).HasForeignKey(r => r.TitleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Episode>(e =>
        {
            e.HasIndex(ep => new { ep.TitleId, ep.SeasonNumber, ep.EpisodeNumber }).IsUnique();
            e.Property(ep => ep.Name).HasMaxLength(300);
            e.Property(ep => ep.OriginalName).HasMaxLength(300);
            e.Property(ep => ep.StillPath).HasMaxLength(200);
            e.HasOne(ep => ep.Title).WithMany(t => t.Episodes).HasForeignKey(ep => ep.TitleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ReviewLike>(e =>
        {
            e.HasKey(l => new { l.UserId, l.ReviewId });
            // Mismo filtro que la review: los likes de una review oculta no cuentan.
            e.HasQueryFilter(l => !l.Review.IsHidden);
            e.HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(l => l.Review).WithMany(r => r.Likes).HasForeignKey(l => l.ReviewId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Bookmark>(e =>
        {
            e.HasKey(b => new { b.UserId, b.TitleId });
            e.HasOne(b => b.User).WithMany(u => u.Bookmarks).HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(b => b.Title).WithMany(t => t.Bookmarks).HasForeignKey(b => b.TitleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Report>(e =>
        {
            e.Property(r => r.Details).HasMaxLength(500);
            e.Property(r => r.Resolution).HasMaxLength(100);
            // Una denuncia por usuario por contenido.
            e.HasIndex(r => new { r.ReporterId, r.TargetType, r.TargetId }).IsUnique();
            e.HasIndex(r => r.ResolvedAt);
            e.HasOne(r => r.Reporter).WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ResolvedById).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ModerationLog>(e =>
        {
            e.Property(l => l.Action).HasMaxLength(50);
            e.Property(l => l.TargetType).HasMaxLength(30);
            e.Property(l => l.TargetId).HasMaxLength(100);
            e.Property(l => l.Details).HasMaxLength(500);
            e.HasIndex(l => l.CreatedAt);
            e.HasOne(l => l.Admin).WithMany().HasForeignKey(l => l.AdminId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserList>(e =>
        {
            e.HasQueryFilter(l => !l.IsHidden);
            e.Property(l => l.Name).HasMaxLength(100);
            e.Property(l => l.Description).HasMaxLength(500);
            e.HasIndex(l => new { l.UserId, l.UpdatedAt });
            e.HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserListItem>(e =>
        {
            e.HasKey(i => new { i.ListId, i.TitleId });
            // Mismo filtro que la lista: si la lista está oculta, sus ítems también.
            e.HasQueryFilter(i => !i.List.IsHidden);
            e.Property(i => i.Note).HasMaxLength(300);
            e.HasOne(i => i.List).WithMany(l => l.Items).HasForeignKey(i => i.ListId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.Title).WithMany().HasForeignKey(i => i.TitleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WatchLog>(e =>
        {
            e.HasIndex(w => new { w.UserId, w.WatchedOn });
            e.HasOne(w => w.User).WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(w => w.Title).WithMany().HasForeignKey(w => w.TitleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserFollow>(e =>
        {
            e.HasKey(f => new { f.FollowerId, f.FollowedId });
            e.HasIndex(f => f.FollowedId);
            e.HasOne(f => f.Follower).WithMany().HasForeignKey(f => f.FollowerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(f => f.Followed).WithMany().HasForeignKey(f => f.FollowedId).OnDelete(DeleteBehavior.Cascade);
            // Seguirse a uno mismo lo frena SocialController. MySQL no permite un CHECK sobre columnas con FK en cascada.
        });

        builder.Entity<ReviewComment>(e =>
        {
            e.HasQueryFilter(c => !c.IsHidden && !c.Review.IsHidden);
            e.Property(c => c.Body).HasMaxLength(2000);
            e.HasIndex(c => new { c.ReviewId, c.CreatedAt });
            e.HasOne(c => c.Review).WithMany(r => r.Comments).HasForeignKey(c => c.ReviewId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Notification>(e =>
        {
            e.HasIndex(n => new { n.UserId, n.ReadAt });
            e.HasOne(n => n.User).WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(n => n.Actor).WithMany().HasForeignKey(n => n.ActorId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(n => n.Review).WithMany().HasForeignKey(n => n.ReviewId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ImportJob>(e =>
        {
            e.Property(j => j.Error).HasMaxLength(500);
            e.HasIndex(j => j.Status);
            e.HasOne(j => j.User).WithMany().HasForeignKey(j => j.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EpisodeWatch>(e =>
        {
            e.HasKey(w => new { w.UserId, w.EpisodeId });
            e.HasIndex(w => w.EpisodeId);
            e.HasOne(w => w.User).WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(w => w.Episode).WithMany().HasForeignKey(w => w.EpisodeId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FavoriteTitle>(e =>
        {
            e.HasKey(f => new { f.UserId, f.TitleId });
            e.HasIndex(f => f.TitleId);
            e.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(f => f.Title).WithMany().HasForeignKey(f => f.TitleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Person>(e =>
        {
            e.ToTable("People");
            e.HasIndex(p => p.TmdbId).IsUnique();
            e.Property(p => p.Name).HasMaxLength(200);
            e.Property(p => p.ProfilePath).HasMaxLength(200);
            e.Property(p => p.KnownForDepartment).HasMaxLength(50);
        });

        builder.Entity<FavoritePerson>(e =>
        {
            e.HasKey(f => new { f.UserId, f.PersonId });
            e.HasIndex(f => f.PersonId);
            e.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(f => f.Person).WithMany().HasForeignKey(f => f.PersonId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RelatedRelease>(e =>
        {
            e.Property(r => r.CollectionName).HasMaxLength(200);
            e.Property(r => r.Character).HasMaxLength(200);
            e.HasIndex(r => new { r.TitleId, r.CollectionId }).IsUnique();
            e.HasIndex(r => new { r.TitleId, r.PersonId }).IsUnique();
            e.HasIndex(r => r.CollectionId);
            e.HasIndex(r => r.PersonId);
            e.HasIndex(r => r.DetectedAt);
            e.HasOne(r => r.Title).WithMany().HasForeignKey(r => r.TitleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.Person).WithMany().HasForeignKey(r => r.PersonId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PhotoSearch>(e =>
        {
            e.Property(p => p.ImageHash).HasMaxLength(64);
            e.HasIndex(p => new { p.UserId, p.CreatedAt });
            e.HasIndex(p => p.CreatedAt);
            e.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(p => p.MatchedPerson).WithMany().HasForeignKey(p => p.MatchedPersonId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ApiCacheEntry>(e =>
        {
            e.ToTable("ApiCache");
            e.HasKey(c => c.Key);
            e.Property(c => c.Key).HasMaxLength(200);
            e.HasIndex(c => c.ExpiresAt);
        });
    }
}

/// <summary>Fechas guardadas en UTC: al leerlas de MySQL se marcan como UTC.</summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

public sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
    v => v == null ? v : v.Value.Kind == DateTimeKind.Utc ? v : v.Value.ToUniversalTime(),
    v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

/// <summary>DateOnly ↔ DateTime (medianoche) para columnas DATE.</summary>
public sealed class DateOnlyConverter() : ValueConverter<DateOnly, DateTime>(
    d => d.ToDateTime(TimeOnly.MinValue),
    d => DateOnly.FromDateTime(d));
