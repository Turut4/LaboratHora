using System.Security.Claims;
using LaboratHora.Web.Data;
using LaboratHora.Web.Services;
using LaboratHora.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Controllers;

[Authorize(Roles = "Admin")]
public class UsuariosController : Controller
{
    private readonly AppDbContext _context;
    private readonly UsuarioService _usuarioService;

    public UsuariosController(AppDbContext context, UsuarioService usuarioService)
    {
        _context = context;
        _usuarioService = usuarioService;
    }

    public async Task<IActionResult> Index()
    {
        var usuarios = await _context.Usuarios
            .AsNoTracking()
            .OrderBy(u => u.Nome)
            .ToListAsync();

        ViewBag.UsuarioAtualId = UsuarioAtualId;
        return View(usuarios);
    }

    public IActionResult Create()
    {
        return View(new UsuarioFormVM());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UsuarioFormVM model)
    {
        AdicionarErros(await _usuarioService.ValidarNovoAsync(model));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var erros = await _usuarioService.CriarAsync(model);
        if (erros.Count > 0)
        {
            AdicionarErros(erros);
            return View(model);
        }

        TempData["Sucesso"] = "Usuário criado com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var usuario = await _context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (usuario is null)
        {
            return NotFound();
        }

        return View(new UsuarioFormVM
        {
            Id = usuario.Id,
            Nome = usuario.Nome,
            Email = usuario.Email,
            Matricula = usuario.Matricula,
            Papel = usuario.Papel
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, UsuarioFormVM model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var usuario = await _context.Usuarios.FindAsync(id);
        if (usuario is null)
        {
            return NotFound();
        }

        AdicionarErros(await _usuarioService.ValidarEdicaoAsync(usuario, model, UsuarioAtualId));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var erros = await _usuarioService.AtualizarAsync(usuario, model);
        if (erros.Count > 0)
        {
            AdicionarErros(erros);
            return View(model);
        }

        TempData["Sucesso"] = "Usuário atualizado com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int id)
    {
        var usuario = await _context.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (usuario is null)
        {
            return NotFound();
        }

        if (usuario.Id == UsuarioAtualId)
        {
            TempData["Erro"] = UsuarioService.MensagemAutoExclusao;
            return RedirectToAction(nameof(Index));
        }

        return View(usuario);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var usuario = await _context.Usuarios.FindAsync(id);
        if (usuario is null)
        {
            return NotFound();
        }

        var resultado = await _usuarioService.ExcluirAsync(usuario, UsuarioAtualId);

        if (resultado.NaoAutorizado)
        {
            return Forbid();
        }

        if (!resultado.Sucesso)
        {
            TempData["Erro"] = resultado.Erro;
            return RedirectToAction(nameof(Index));
        }

        TempData["Sucesso"] = "Usuário excluído com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    private int UsuarioAtualId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private void AdicionarErros(List<(string Campo, string Mensagem)> erros)
    {
        foreach (var (campo, mensagem) in erros)
        {
            ModelState.AddModelError(campo, mensagem);
        }
    }
}
