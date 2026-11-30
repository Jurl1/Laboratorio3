using Lab3.Web.Data;
using Microsoft.AspNetCore.Identity;

namespace Lab3.Web.Services;

public static class Roles
{
    public const string Admin = "Admin";
}

/// <summary>
/// Crea el rol Admin y se lo da al usuario de Admin__UserName (si existe).
/// Así el primer admin se define por variable de entorno, sin tocar la base a mano.
/// </summary>
public sealed class AdminSeeder(RoleManager<IdentityRole> roles, UserManager<ApplicationUser> users, IConfiguration config, ILogger<AdminSeeder> logger)
{
    public async Task SeedAsync()
    {
        if (!await roles.RoleExistsAsync(Roles.Admin))
            await roles.CreateAsync(new IdentityRole(Roles.Admin));

        var userName = config["Admin:UserName"];
        if (string.IsNullOrWhiteSpace(userName)) return;

        var user = await users.FindByNameAsync(userName.Trim());
        if (user is null)
        {
            logger.LogWarning("Admin__UserName={UserName}: el usuario no existe todavía (registralo y reiniciá la app).", userName);
            return;
        }
        if (!await users.IsInRoleAsync(user, Roles.Admin))
        {
            await users.AddToRoleAsync(user, Roles.Admin);
            logger.LogInformation("{UserName} ahora es admin.", user.UserName);
        }
    }
}

/// <summary>Suspensión de cuentas con el lockout de Identity (sin columnas nuevas).</summary>
public static class Suspension
{
    /// <summary>Un lockout más allá de esta fecha se considera suspensión (no intentos fallidos).</summary>
    public static readonly DateTimeOffset Threshold = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Fecha de fin del lockout de una cuenta suspendida.</summary>
    public static readonly DateTimeOffset SuspendedUntil = new(2999, 12, 31, 0, 0, 0, TimeSpan.Zero);

    public static bool IsSuspended(ApplicationUser u) => u.LockoutEnd is { } end && end >= Threshold;

    public static async Task SuspendAsync(UserManager<ApplicationUser> users, ApplicationUser user)
    {
        await users.SetLockoutEnabledAsync(user, true);
        // No DateTimeOffset.MaxValue: se sale del rango del DATETIME de MySQL.
        await users.SetLockoutEndDateAsync(user, SuspendedUntil);
        // Cambiar el security stamp cierra las sesiones abiertas (se valida cada minuto).
        await users.UpdateSecurityStampAsync(user);
    }

    public static async Task ReactivateAsync(UserManager<ApplicationUser> users, ApplicationUser user)
    {
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
    }
}
