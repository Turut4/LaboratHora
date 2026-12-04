using System.Security.Claims;
using LabAgenda.Web.Data;
using LabAgenda.Web.Models;
using LabAgenda.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LabAgenda.Web.Controllers;

[Authorize(Roles = "Admin")]
public class UsuariosController : Controller
{
    private const string MensagemVinculo =
        "Não é possível excluir: existem agendamentos vinculados.";

    private readonly AppDbContext _context;
    private readonly PasswordHasher<Usuario> _passwordHasher = new();

    public UsuariosController(AppDbContext context)
    {
        _context = context;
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
        Normalizar(model);

        if (string.IsNullOrWhiteSpace(model.Senha))
        {
            ModelState.AddModelError(nameof(model.Senha), "A senha é obrigatória.");
        }
        else if (model.Senha.Length < 6)
        {
            ModelState.AddModelError(nameof(model.Senha), "A senha deve ter pelo menos 6 caracteres.");
        }

        if (await _context.Usuarios.AnyAsync(u => u.Email == model.Email))
        {
            ModelState.AddModelError(nameof(model.Email), "Já existe um usuário com este e-mail.");
        }

        if (await _context.Usuarios.AnyAsync(u => u.Matricula == model.Matricula))
        {
            ModelState.AddModelError(nameof(model.Matricula), "Já existe um usuário com esta matrícula.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var usuario = new Usuario
        {
            Nome = model.Nome,
            Email = model.Email,
            Matricula = model.Matricula,
            Papel = model.Papel
        };
        usuario.SenhaHash = _passwordHasher.HashPassword(usuario, model.Senha!);

        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();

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
    public async Task<IActionResult> Edit(int id, UsuarioFormVM model)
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

        Normalizar(model);

        if (!string.IsNullOrWhiteSpace(model.Senha) && model.Senha.Length < 6)
        {
            ModelState.AddModelError(nameof(model.Senha), "A senha deve ter pelo menos 6 caracteres.");
        }

        if (await _context.Usuarios.AnyAsync(u => u.Email == model.Email && u.Id != id))
        {
            ModelState.AddModelError(nameof(model.Email), "Já existe um usuário com este e-mail.");
        }

        if (await _context.Usuarios.AnyAsync(u => u.Matricula == model.Matricula && u.Id != id))
        {
            ModelState.AddModelError(nameof(model.Matricula), "Já existe um usuário com esta matrícula.");
        }

        if (usuario.Papel == Papel.Admin && model.Papel != Papel.Admin)
        {
            var outrosAdmins = await _context.Usuarios
                .CountAsync(u => u.Papel == Papel.Admin && u.Id != id);

            if (outrosAdmins == 0)
            {
                ModelState.AddModelError(
                    nameof(model.Papel),
                    "Não é possível rebaixar o último administrador do sistema.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        usuario.Nome = model.Nome;
        usuario.Email = model.Email;
        usuario.Matricula = model.Matricula;
        usuario.Papel = model.Papel;

        if (!string.IsNullOrWhiteSpace(model.Senha))
        {
            usuario.SenhaHash = _passwordHasher.HashPassword(usuario, model.Senha);
        }

        await _context.SaveChangesAsync();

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
            TempData["Erro"] = "Você não pode excluir o próprio usuário.";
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

        if (id == UsuarioAtualId)
        {
            TempData["Erro"] = "Você não pode excluir o próprio usuário.";
            return RedirectToAction(nameof(Index));
        }

        if (await _context.Agendamentos.AnyAsync(a => a.UsuarioId == id))
        {
            TempData["Erro"] = MensagemVinculo;
            return RedirectToAction(nameof(Index));
        }

        _context.Usuarios.Remove(usuario);
        await _context.SaveChangesAsync();

        TempData["Sucesso"] = "Usuário excluído com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    private int UsuarioAtualId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private static void Normalizar(UsuarioFormVM model)
    {
        model.Nome = (model.Nome ?? string.Empty).Trim();
        model.Email = (model.Email ?? string.Empty).Trim().ToLowerInvariant();
        model.Matricula = (model.Matricula ?? string.Empty).Trim();
    }
}
