using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lab3.Web.Controllers;

/// <summary>Listas personalizadas (PLAN-2 fase 14): públicas o privadas, ordenables, con notas.</summary>
public class ListsController(AppDbContext db, ICatalogService catalog) : Controller
{
    private const int MaxListsPerUser = 50;
    private const int MaxItemsPerList = 500;

    [Authorize]
    [HttpGet("/listas")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var me = User.UserId()!;
        return View(await SummariesAsync(db.UserLists.Where(l => l.UserId == me), ct));
    }

    [HttpGet("/usuario/{username}/listas")]
    public async Task<IActionResult> OfUser(string username, CancellationToken ct)
    {
        var normalized = username.ToUpperInvariant();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, ct);
        if (user is null) return NotFound();
        var isMe = user.Id == User.UserId();
        var lists = await SummariesAsync(db.UserLists.Where(l => l.UserId == user.Id && (isMe || l.IsPublic)), ct);
        ViewData["Owner"] = user.UserName;
        ViewData["OwnerName"] = user.DisplayName;
        return View(lists);
    }

    [Authorize]
    [HttpPost("/listas")]
    public async Task<IActionResult> Create(ListFormViewModel input, CancellationToken ct)
    {
        var me = User.UserId()!;
        if (!ModelState.IsValid)
        {
            TempData["FlashError"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage ?? "Revisá los datos de la lista.";
            return Redirect("/listas");
        }
        if (await db.UserLists.CountAsync(l => l.UserId == me, ct) >= MaxListsPerUser)
        {
            TempData["FlashError"] = $"Llegaste al máximo de {MaxListsPerUser} listas.";
            return Redirect("/listas");
        }
        var list = new UserList { UserId = me, Name = input.Name.Trim(), Description = Clean(input.Description), IsPublic = input.IsPublic };
        db.UserLists.Add(list);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "Lista creada.";
        return Redirect($"/listas/{list.Id}");
    }

    [HttpGet("/listas/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var list = await db.UserLists.AsNoTracking()
            .Where(l => l.Id == id)
            .Select(l => new { l.Id, l.Name, l.Description, l.IsPublic, l.UserId, l.User.UserName, l.User.DisplayName, l.UpdatedAt })
            .FirstOrDefaultAsync(ct);
        var me = User.UserId();
        if (list is null || (!list.IsPublic && list.UserId != me)) return NotFound();

        var items = await db.UserListItems
            .Where(i => i.ListId == id)
            .OrderBy(i => i.Position)
            .Select(i => new ListItemView(i.TitleId, i.Title.TmdbType, i.Title.TmdbId, i.Title.Name, i.Title.Year, i.Title.PosterPath, i.Title.IsAnime, i.Note, i.Position))
            .ToListAsync(ct);

        return View(new ListDetailViewModel
        {
            Id = list.Id,
            Name = list.Name,
            Description = list.Description,
            IsPublic = list.IsPublic,
            OwnerUserName = list.UserName!,
            OwnerDisplayName = list.DisplayName,
            UpdatedAt = list.UpdatedAt,
            IsMine = list.UserId == me,
            Items = items,
        });
    }

    [Authorize]
    [HttpPost("/listas/{id:int}/editar")]
    public async Task<IActionResult> Edit(int id, ListFormViewModel input, CancellationToken ct)
    {
        var list = await OwnListAsync(id, ct);
        if (list is null) return NotFound();
        if (ModelState.IsValid)
        {
            list.Name = input.Name.Trim();
            list.Description = Clean(input.Description);
            list.IsPublic = input.IsPublic;
            list.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            TempData["Flash"] = "Lista actualizada.";
        }
        else
        {
            TempData["FlashError"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
        }
        return Redirect($"/listas/{id}");
    }

    [Authorize]
    [HttpPost("/listas/{id:int}/borrar")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var list = await OwnListAsync(id, ct);
        if (list is null) return NotFound();
        db.UserLists.Remove(list);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "Lista borrada.";
        return Redirect("/listas");
    }

    /// <summary>Agregar un título desde su página (a una lista existente o a una nueva).</summary>
    [Authorize]
    [HttpPost("/listas/agregar")]
    public async Task<IActionResult> Add(AddToListViewModel input, CancellationToken ct)
    {
        if (Display.ParseSlug(input.Tipo) is not { } type) return BadRequest();
        var back = Display.TitleUrl(type, input.TmdbId);
        var me = User.UserId()!;

        Title? title;
        try { title = await catalog.EnsureTitleAsync(type, input.TmdbId, ct); }
        catch (CatalogUnavailableException) { title = await db.Titles.FirstOrDefaultAsync(t => t.TmdbType == type && t.TmdbId == input.TmdbId, ct); }
        if (title is null) return NotFound();

        UserList? list;
        if (!string.IsNullOrWhiteSpace(input.NewListName))
        {
            if (await db.UserLists.CountAsync(l => l.UserId == me, ct) >= MaxListsPerUser)
            {
                TempData["FlashError"] = $"Llegaste al máximo de {MaxListsPerUser} listas.";
                return Redirect(back);
            }
            var name = input.NewListName.Trim();
            list = new UserList { UserId = me, Name = name.Length > 100 ? name[..100] : name, IsPublic = true };
            db.UserLists.Add(list);
        }
        else
        {
            list = await db.UserLists.FirstOrDefaultAsync(l => l.Id == input.ListId && l.UserId == me, ct);
            if (list is null)
            {
                TempData["FlashError"] = "Elegí una lista o escribí el nombre de una nueva.";
                return Redirect(back);
            }
        }

        if (list.Id != 0 && await db.UserListItems.AnyAsync(i => i.ListId == list.Id && i.TitleId == title.Id, ct))
        {
            TempData["Flash"] = $"Ya estaba en “{list.Name}”.";
            return Redirect(back);
        }
        var count = list.Id == 0 ? 0 : await db.UserListItems.CountAsync(i => i.ListId == list.Id, ct);
        if (count >= MaxItemsPerList)
        {
            TempData["FlashError"] = $"La lista llegó al máximo de {MaxItemsPerList} títulos.";
            return Redirect(back);
        }

        list.Items.Add(new UserListItem { TitleId = title.Id, Position = count, AddedAt = DateTime.UtcNow });
        list.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = $"Agregado a “{list.Name}”.";
        return Redirect(back);
    }

    [Authorize]
    [HttpPost("/listas/{id:int}/quitar")]
    public async Task<IActionResult> Remove(int id, int titleId, CancellationToken ct)
    {
        var list = await OwnListAsync(id, ct);
        if (list is null) return NotFound();
        var items = await db.UserListItems.Where(i => i.ListId == id).OrderBy(i => i.Position).ToListAsync(ct);
        var item = items.FirstOrDefault(i => i.TitleId == titleId);
        if (item is not null)
        {
            db.UserListItems.Remove(item);
            items.Remove(item);
            Renumber(items);
            list.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return Redirect($"/listas/{id}");
    }

    /// <summary>Subir o bajar un título una posición (sin JS: formularios con flechas).</summary>
    [Authorize]
    [HttpPost("/listas/{id:int}/mover")]
    public async Task<IActionResult> Move(int id, int titleId, string dir, CancellationToken ct)
    {
        var list = await OwnListAsync(id, ct);
        if (list is null) return NotFound();
        var items = await db.UserListItems.Where(i => i.ListId == id).OrderBy(i => i.Position).ToListAsync(ct);
        var index = items.FindIndex(i => i.TitleId == titleId);
        var target = dir == "arriba" ? index - 1 : index + 1;
        if (index >= 0 && target >= 0 && target < items.Count)
        {
            (items[index], items[target]) = (items[target], items[index]);
            Renumber(items);
            list.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return Redirect($"/listas/{id}#item-{titleId}");
    }

    [Authorize]
    [HttpPost("/listas/{id:int}/nota")]
    public async Task<IActionResult> Note(int id, int titleId, string? note, CancellationToken ct)
    {
        var list = await OwnListAsync(id, ct);
        if (list is null) return NotFound();
        var item = await db.UserListItems.FirstOrDefaultAsync(i => i.ListId == id && i.TitleId == titleId, ct);
        if (item is not null)
        {
            var clean = Clean(note);
            item.Note = clean is { Length: > 300 } ? clean[..300] : clean;
            list.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return Redirect($"/listas/{id}#item-{titleId}");
    }

    private Task<UserList?> OwnListAsync(int id, CancellationToken ct)
    {
        var me = User.UserId();
        return db.UserLists.FirstOrDefaultAsync(l => l.Id == id && l.UserId == me, ct);
    }

    private static void Renumber(List<UserListItem> items)
    {
        for (var i = 0; i < items.Count; i++) items[i].Position = i;
    }

    private static async Task<List<ListSummary>> SummariesAsync(IQueryable<UserList> query, CancellationToken ct) =>
        await query
            .OrderByDescending(l => l.UpdatedAt)
            .Select(l => new ListSummary(
                l.Id, l.Name, l.Description, l.IsPublic, l.Items.Count, l.UpdatedAt,
                l.Items.OrderBy(i => i.Position).Select(i => i.Title.PosterPath).Where(p => p != null).Take(4).ToList()))
            .ToListAsync(ct);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
