using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using LaboratHora.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Controllers;

[Authorize]
public class LaboratoriosController : Controller
{
    private readonly AppDbContext _context;
    private readonly LaboratorioService _laboratorioService;

    public LaboratoriosController(AppDbContext context, LaboratorioService laboratorioService)
    {
        _context = context;
        _laboratorioService = laboratorioService;
    }

    public async Task<IActionResult> Index()
    {
        var laboratorios = await _context.Laboratorios
            .AsNoTracking()
            .OrderBy(l => l.Numero)
            .ToListAsync();

        return View(laboratorios);
    }

    public async Task<IActionResult> Details(int id)
    {
        var laboratorio = await _context.Laboratorios
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id);

        if (laboratorio is null)
        {
            return NotFound();
        }

        return View(laboratorio);
    }

    [Authorize(Roles = "Admin")]
    public IActionResult Create()
    {
        return View(new Laboratorio());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(
        [Bind("Numero,Capacidade,Equipamentos")] Laboratorio model)
    {
        AdicionarErros(await _laboratorioService.ValidarAsync(model));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var erros = await _laboratorioService.CriarAsync(model);
        if (erros.Count > 0)
        {
            AdicionarErros(erros);
            return View(model);
        }

        TempData["Sucesso"] = "Laboratório criado com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(int id)
    {
        var laboratorio = await _context.Laboratorios.FindAsync(id);
        if (laboratorio is null)
        {
            return NotFound();
        }

        return View(laboratorio);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(
        [FromRoute] int id, [Bind("Id,Numero,Capacidade,Equipamentos")] Laboratorio model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var laboratorio = await _context.Laboratorios.FindAsync(id);
        if (laboratorio is null)
        {
            return NotFound();
        }

        AdicionarErros(await _laboratorioService.ValidarAsync(model));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var erros = await _laboratorioService.AtualizarAsync(laboratorio, model);
        if (erros.Count > 0)
        {
            AdicionarErros(erros);
            return View(model);
        }

        TempData["Sucesso"] = "Laboratório atualizado com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var laboratorio = await _context.Laboratorios
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id);

        if (laboratorio is null)
        {
            return NotFound();
        }

        return View(laboratorio);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var laboratorio = await _context.Laboratorios.FindAsync(id);
        if (laboratorio is null)
        {
            return NotFound();
        }

        var resultado = await _laboratorioService.ExcluirAsync(laboratorio);

        if (!resultado.Sucesso)
        {
            TempData["Erro"] = resultado.Erro;
            return RedirectToAction(nameof(Index));
        }

        TempData["Sucesso"] = "Laboratório excluído com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    private void AdicionarErros(List<(string Campo, string Mensagem)> erros)
    {
        foreach (var (campo, mensagem) in erros)
        {
            ModelState.AddModelError(campo, mensagem);
        }
    }
}
