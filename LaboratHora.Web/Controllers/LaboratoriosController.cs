using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Controllers;

[Authorize]
public class LaboratoriosController : Controller
{
    private const string MensagemVinculo =
        "Não é possível excluir: existem agendamentos vinculados.";

    private const string MensagemNumeroDuplicado =
        "Já existe um laboratório com este número.";

    private readonly AppDbContext _context;

    public LaboratoriosController(AppDbContext context)
    {
        _context = context;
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
        model.Numero = (model.Numero ?? string.Empty).Trim();
        model.Equipamentos = string.IsNullOrWhiteSpace(model.Equipamentos)
            ? null
            : model.Equipamentos.Trim();

        if (await _context.Laboratorios.AnyAsync(l => l.Numero == model.Numero))
        {
            ModelState.AddModelError(nameof(model.Numero), MensagemNumeroDuplicado);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        _context.Laboratorios.Add(model);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeUnicidade(out _))
        {
            // Corrida entre a checagem acima e o INSERT: o índice único é a garantia final.
            ModelState.AddModelError(nameof(model.Numero), MensagemNumeroDuplicado);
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
        int id, [Bind("Id,Numero,Capacidade,Equipamentos")] Laboratorio model)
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

        model.Numero = (model.Numero ?? string.Empty).Trim();
        model.Equipamentos = string.IsNullOrWhiteSpace(model.Equipamentos)
            ? null
            : model.Equipamentos.Trim();

        if (await _context.Laboratorios.AnyAsync(l => l.Numero == model.Numero && l.Id != id))
        {
            ModelState.AddModelError(nameof(model.Numero), MensagemNumeroDuplicado);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        laboratorio.Numero = model.Numero;
        laboratorio.Capacidade = model.Capacidade;
        laboratorio.Equipamentos = model.Equipamentos;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeUnicidade(out _))
        {
            ModelState.AddModelError(nameof(model.Numero), MensagemNumeroDuplicado);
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

        if (await _context.Agendamentos.AnyAsync(a => a.LaboratorioId == id))
        {
            TempData["Erro"] = MensagemVinculo;
            return RedirectToAction(nameof(Index));
        }

        _context.Laboratorios.Remove(laboratorio);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeChaveEstrangeira())
        {
            // Corrida com a criação de um agendamento entre a checagem e o DELETE.
            TempData["Erro"] = MensagemVinculo;
            return RedirectToAction(nameof(Index));
        }

        TempData["Sucesso"] = "Laboratório excluído com sucesso.";
        return RedirectToAction(nameof(Index));
    }
}
