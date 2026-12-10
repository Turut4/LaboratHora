using System.Security.Claims;
using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using LaboratHora.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Controllers;

[Authorize(Roles = "Admin")]
public class UsuariosController : Controller
{
    private const string MensagemVinculo =
        "Não é possível excluir: existem agendamentos vinculados.";

    private const string MensagemEmailDuplicado =
        "Já existe um usuário com este e-mail.";

    private const string MensagemMatriculaDuplicada =
        "Já existe um usuário com esta matrícula.";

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
            ModelState.AddModelError(nameof(model.Email), MensagemEmailDuplicado);
        }

        if (await _context.Usuarios.AnyAsync(u => u.Matricula == model.Matricula))
        {
            ModelState.AddModelError(nameof(model.Matricula), MensagemMatriculaDuplicada);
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

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeUnicidade(out var constraintName))
        {
            // Corrida entre a checagem acima e o INSERT: o índice único é a garantia final.
            AdicionarErroDuplicidade(ModelState, constraintName);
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
            ModelState.AddModelError(nameof(model.Email), MensagemEmailDuplicado);
        }

        if (await _context.Usuarios.AnyAsync(u => u.Matricula == model.Matricula && u.Id != id))
        {
            ModelState.AddModelError(nameof(model.Matricula), MensagemMatriculaDuplicada);
        }

        if (id == UsuarioAtualId && model.Papel != usuario.Papel)
        {
            // Evita que o cookie com o claim antigo continue permitindo ações de Admin.
            ModelState.AddModelError(
                nameof(model.Papel),
                "Você não pode alterar o próprio papel.");
        }
        else if (usuario.Papel == Papel.Admin && model.Papel != Papel.Admin)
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

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeUnicidade(out var constraintName))
        {
            AdicionarErroDuplicidade(ModelState, constraintName);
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

        // O claim do cookie pode estar desatualizado após um rebaixamento; confere no banco.
        var usuarioAtual = await _context.Usuarios
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == UsuarioAtualId);

        if (usuarioAtual?.Papel != Papel.Admin)
        {
            return Forbid();
        }

        if (await _context.Agendamentos.AnyAsync(a => a.UsuarioId == id))
        {
            TempData["Erro"] = MensagemVinculo;
            return RedirectToAction(nameof(Index));
        }

        _context.Usuarios.Remove(usuario);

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

        TempData["Sucesso"] = "Usuário excluído com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    private int UsuarioAtualId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private static void AdicionarErroDuplicidade(ModelStateDictionary modelState, string? constraintName)
    {
        if (constraintName?.Contains("Email", StringComparison.OrdinalIgnoreCase) == true)
        {
            modelState.AddModelError("Email", MensagemEmailDuplicado);
        }
        else if (constraintName?.Contains("Matricula", StringComparison.OrdinalIgnoreCase) == true)
        {
            modelState.AddModelError("Matricula", MensagemMatriculaDuplicada);
        }
        else
        {
            modelState.AddModelError(string.Empty, "Já existe um usuário com este e-mail ou matrícula.");
        }
    }

    private static void Normalizar(UsuarioFormVM model)
    {
        model.Nome = (model.Nome ?? string.Empty).Trim();
        model.Email = (model.Email ?? string.Empty).Trim().ToLowerInvariant();
        model.Matricula = (model.Matricula ?? string.Empty).Trim();
    }
}
