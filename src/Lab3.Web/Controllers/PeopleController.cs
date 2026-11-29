using Lab3.Web.Data;
using Lab3.Web.Infrastructure;
using Lab3.Web.Models;
using Lab3.Web.Services.Catalog;
using Lab3.Web.Services.Tmdb;
using Microsoft.AspNetCore.Mvc;

namespace Lab3.Web.Controllers;

/// <summary>Actores, directores y equipo (PLAN-2 fase 12).</summary>
public class PeopleController(ICatalogService catalog) : Controller
{
    [HttpGet("/persona/{id:int}")]
    public async Task<IActionResult> Person(int id, CancellationToken ct)
    {
        try
        {
            var person = await catalog.GetPersonAsync(id, ct);
            return person is null ? NotFound() : View(person);
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("~/Views/Titles/CatalogUnavailable.cshtml");
        }
    }

    [HttpGet("/personas")]
    public async Task<IActionResult> Popular(int pagina = 1, CancellationToken ct = default)
    {
        try
        {
            var (people, pages) = await catalog.GetPopularPeopleAsync(pagina, ct);
            return View(new PeoplePageViewModel { People = people, Page = Math.Clamp(pagina, 1, pages), TotalPages = pages });
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("~/Views/Titles/CatalogUnavailable.cshtml");
        }
    }

    /// <summary>Reparto y equipo completos de un título.</summary>
    [HttpGet("/titulo/{tipo}/{id:int}/reparto")]
    public async Task<IActionResult> Credits(string tipo, int id, CancellationToken ct)
    {
        if (Display.ParseSlug(tipo) is not { } type) return NotFound();
        try
        {
            var detail = await catalog.GetDetailAsync(type, id, ct);
            if (detail is null) return NotFound();
            var credits = await catalog.GetFullCreditsAsync(type, id, ct);
            if (credits is null) return NotFound();
            return View(new CreditsViewModel { Detail = detail, Credits = credits });
        }
        catch (CatalogUnavailableException ex)
        {
            ViewData["CatalogError"] = ex.Message;
            return View("~/Views/Titles/CatalogUnavailable.cshtml");
        }
    }
}
