using System.Security.Claims;
using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using LaboratHora.Web.Services;
using LaboratHora.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Controllers;

[Authorize]
public class AgendamentosController : Controller
{
    private const string MensagemEmailFalhou =
        "Agendamento salvo, mas o e-mail não pôde ser enviado.";

    private const string MensagemEmailFalhouCancelamento =
        "Agendamento cancelado, mas o e-mail não pôde ser enviado.";

    private readonly AppDbContext _context;
    private readonly AgendamentoService _agendamentoService;

    public AgendamentosController(AppDbContext context, AgendamentoService agendamentoService)
    {
        _context = context;
        _agendamentoService = agendamentoService;
    }

    public async Task<IActionResult> Index(DateOnly? data, int? laboratorioId)
    {
        var consulta = _context.Agendamentos.AsNoTracking();

        if (data.HasValue)
        {
            consulta = consulta.Where(a => a.Data == data.Value);
        }
        else
        {
            var hoje = DateOnly.FromDateTime(DateTime.Today);
            consulta = consulta.Where(a => a.Data >= hoje);
        }

        if (laboratorioId.HasValue)
        {
            consulta = consulta.Where(a => a.LaboratorioId == laboratorioId.Value);
        }

        var agendamentos = await consulta
            .Include(a => a.Usuario)
            .Include(a => a.Laboratorio)
            .OrderBy(a => a.Data)
            .ThenBy(a => a.HoraInicio)
            .ThenBy(a => a.Laboratorio!.Numero)
            .ThenBy(a => a.Id)
            .ToListAsync();

        ViewBag.DataFiltro = data;
        ViewBag.LaboratorioFiltro = laboratorioId;
        await CarregarLaboratoriosAsync();

        return View(agendamentos);
    }

    public async Task<IActionResult> Create()
    {
        await CarregarFormularioAsync();
        return View(new AgendamentoFormVM
        {
            UsuarioId = UsuarioAtualId,
            Data = DateOnly.FromDateTime(DateTime.Today)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AgendamentoFormVM model)
    {
        if (model.LaboratorioId.HasValue
            && !await _context.Laboratorios.AnyAsync(l => l.Id == model.LaboratorioId.Value))
        {
            ModelState.AddModelError(nameof(model.LaboratorioId), "Laboratório inválido.");
        }

        // Professor agenda sempre em nome próprio, mesmo que forje o UsuarioId no POST.
        var donoId = User.IsInRole("Admin") ? model.UsuarioId : UsuarioAtualId;
        if (donoId is null || !await _context.Usuarios.AnyAsync(u => u.Id == donoId.Value))
        {
            ModelState.AddModelError(nameof(model.UsuarioId), "Selecione o usuário.");
        }

        if (!ModelState.IsValid)
        {
            await CarregarFormularioAsync();
            return View(model);
        }

        var agendamento = new Agendamento
        {
            UsuarioId = donoId!.Value,
            LaboratorioId = model.LaboratorioId!.Value,
            Data = model.Data!.Value,
            HoraInicio = model.HoraInicio!.Value,
            HoraFim = model.HoraFim!.Value,
            Motivo = model.Motivo.Trim()
        };

        var resultado = await _agendamentoService.CriarAsync(agendamento);

        if (!resultado.Sucesso)
        {
            ModelState.AddModelError(
                string.Empty,
                resultado.Erro ?? "Não foi possível criar o agendamento.");
            await CarregarFormularioAsync();
            return View(model);
        }

        TempData[resultado.EmailFalhou ? "Aviso" : "Sucesso"] = resultado.EmailFalhou
            ? MensagemEmailFalhou
            : "Agendamento criado com sucesso.";

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var agendamento = await BuscarComDetalhesAsync(id);
        if (agendamento is null)
        {
            return NotFound();
        }

        if (!PodeAlterar(agendamento))
        {
            return Forbid();
        }

        var bloqueio = AgendamentoService.MotivoBloqueioEdicao(agendamento);
        if (bloqueio is not null)
        {
            TempData["Erro"] = bloqueio;
            return RedirectToAction(nameof(Index));
        }

        await CarregarLaboratoriosAsync();
        return View(new AgendamentoFormVM
        {
            Id = agendamento.Id,
            LaboratorioId = agendamento.LaboratorioId,
            Data = agendamento.Data,
            HoraInicio = agendamento.HoraInicio,
            HoraFim = agendamento.HoraFim,
            Motivo = agendamento.Motivo
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int id, AgendamentoFormVM model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        if (model.LaboratorioId.HasValue
            && !await _context.Laboratorios.AnyAsync(l => l.Id == model.LaboratorioId.Value))
        {
            ModelState.AddModelError(nameof(model.LaboratorioId), "Laboratório inválido.");
        }

        if (!ModelState.IsValid)
        {
            await CarregarLaboratoriosAsync();
            return View(model);
        }

        var resultado = await _agendamentoService.EditarAsync(
            new Agendamento
            {
                Id = id,
                LaboratorioId = model.LaboratorioId!.Value,
                Data = model.Data!.Value,
                HoraInicio = model.HoraInicio!.Value,
                HoraFim = model.HoraFim!.Value,
                Motivo = model.Motivo.Trim()
            },
            UsuarioAtualId,
            User.IsInRole("Admin"));

        if (resultado.NaoAutorizado)
        {
            return Forbid();
        }

        if (!resultado.Sucesso)
        {
            ModelState.AddModelError(
                string.Empty,
                resultado.Erro ?? "Não foi possível editar o agendamento.");
            await CarregarLaboratoriosAsync();
            return View(model);
        }

        TempData[resultado.EmailFalhou ? "Aviso" : "Sucesso"] = resultado.EmailFalhou
            ? MensagemEmailFalhou
            : "Agendamento atualizado com sucesso.";

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Cancelar(int id)
    {
        var agendamento = await BuscarComDetalhesAsync(id);
        if (agendamento is null)
        {
            return NotFound();
        }

        if (!PodeAlterar(agendamento))
        {
            return Forbid();
        }

        if (agendamento.Status == StatusAgendamento.Cancelado)
        {
            TempData["Erro"] = "Este agendamento já está cancelado.";
            return RedirectToAction(nameof(Index));
        }

        return View(new CancelamentoVM
        {
            AgendamentoId = agendamento.Id,
            Agendamento = agendamento
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancelar(int id, CancelamentoVM model)
    {
        if (id != model.AgendamentoId)
        {
            return BadRequest();
        }

        var agendamento = await BuscarComDetalhesAsync(id);
        if (agendamento is null)
        {
            return NotFound();
        }

        if (!PodeAlterar(agendamento))
        {
            return Forbid();
        }

        if (agendamento.Status == StatusAgendamento.Cancelado)
        {
            TempData["Erro"] = "Este agendamento já está cancelado.";
            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            model.Agendamento = agendamento;
            return View(model);
        }

        var resultado = await _agendamentoService.CancelarAsync(
            id,
            UsuarioAtualId,
            User.Identity?.Name ?? "Usuário",
            User.IsInRole("Admin"),
            model.Justificativa);

        if (resultado.NaoAutorizado)
        {
            return Forbid();
        }

        if (!resultado.Sucesso)
        {
            ModelState.AddModelError(
                string.Empty,
                resultado.Erro ?? "Não foi possível cancelar o agendamento.");
            model.Agendamento = agendamento;
            return View(model);
        }

        TempData[resultado.EmailFalhou ? "Aviso" : "Sucesso"] = resultado.EmailFalhou
            ? MensagemEmailFalhouCancelamento
            : "Agendamento cancelado com sucesso.";

        return RedirectToAction(nameof(Index));
    }

    private int UsuarioAtualId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private bool PodeAlterar(Agendamento agendamento) =>
        User.IsInRole("Admin") || agendamento.UsuarioId == UsuarioAtualId;

    private async Task<Agendamento?> BuscarComDetalhesAsync(int id) =>
        await _context.Agendamentos
            .AsNoTracking()
            .Include(a => a.Usuario)
            .Include(a => a.Laboratorio)
            .FirstOrDefaultAsync(a => a.Id == id);

    private async Task CarregarLaboratoriosAsync()
    {
        ViewBag.Laboratorios = await _context.Laboratorios
            .AsNoTracking()
            .OrderBy(l => l.Numero)
            .ToListAsync();
    }

    private async Task CarregarFormularioAsync()
    {
        await CarregarLaboratoriosAsync();
        if (User.IsInRole("Admin"))
        {
            ViewBag.Usuarios = await _context.Usuarios
                .AsNoTracking()
                .OrderBy(u => u.Nome)
                .ToListAsync();
        }
    }
}
