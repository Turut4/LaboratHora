using System.Net;
using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Services;

public class AgendamentoService
{
    private readonly AppDbContext _context;
    private readonly IEmailService _emailService;
    private readonly ILogger<AgendamentoService> _logger;

    public AgendamentoService(
        AppDbContext context,
        IEmailService emailService,
        ILogger<AgendamentoService> logger)
    {
        _context = context;
        _emailService = emailService;
        _logger = logger;
    }

    public async Task<Resultado> CriarAsync(Agendamento novo)
    {
        var erro = await ValidarHorarioAsync(novo);
        if (erro is not null)
        {
            return new Resultado(false, erro);
        }

        novo.Status = StatusAgendamento.Confirmado;
        novo.CriadoEm = DateTime.UtcNow;
        _context.Agendamentos.Add(novo);
        await _context.SaveChangesAsync();

        var salvo = await _context.Agendamentos
            .AsNoTracking()
            .Include(a => a.Usuario)
            .Include(a => a.Laboratorio)
            .FirstAsync(a => a.Id == novo.Id);

        return await EnviarEmailAsync(
            salvo.Usuario!.Email,
            "Agendamento confirmado — LaboratHora",
            MontarHtmlConfirmacao(salvo, "Agendamento confirmado", "foi confirmado"));
    }

    public static string? MotivoBloqueioEdicao(Agendamento agendamento)
    {
        if (agendamento.Status == StatusAgendamento.Cancelado)
        {
            return "Agendamento cancelado não pode ser editado.";
        }

        if (agendamento.Data.ToDateTime(agendamento.HoraInicio) < DateTime.Now)
        {
            return "Agendamento já iniciado não pode ser editado.";
        }

        return null;
    }

    public async Task<Resultado> EditarAsync(Agendamento dados, int usuarioId, bool isAdmin)
    {
        var agendamento = await _context.Agendamentos.FindAsync(dados.Id);

        if (agendamento is null)
        {
            return new Resultado(false, "Agendamento não encontrado.");
        }

        if (!isAdmin && agendamento.UsuarioId != usuarioId)
        {
            return new Resultado(false, NaoAutorizado: true);
        }

        var bloqueio = MotivoBloqueioEdicao(agendamento);
        if (bloqueio is not null)
        {
            return new Resultado(false, bloqueio);
        }

        var erro = await ValidarHorarioAsync(dados);
        if (erro is not null)
        {
            return new Resultado(false, erro);
        }

        // Dono, status e data de criação não mudam na edição.
        agendamento.LaboratorioId = dados.LaboratorioId;
        agendamento.Data = dados.Data;
        agendamento.HoraInicio = dados.HoraInicio;
        agendamento.HoraFim = dados.HoraFim;
        agendamento.Motivo = dados.Motivo;
        await _context.SaveChangesAsync();

        var salvo = await _context.Agendamentos
            .AsNoTracking()
            .Include(a => a.Usuario)
            .Include(a => a.Laboratorio)
            .FirstAsync(a => a.Id == agendamento.Id);

        return await EnviarEmailAsync(
            salvo.Usuario!.Email,
            "Agendamento alterado — LaboratHora",
            MontarHtmlConfirmacao(salvo, "Agendamento alterado", "foi alterado"));
    }

    public async Task<Resultado> CancelarAsync(
        int agendamentoId,
        int usuarioId,
        string usuarioNome,
        bool isAdmin,
        string justificativa)
    {
        justificativa = (justificativa ?? string.Empty).Trim();

        if (justificativa.Length < 5)
        {
            return new Resultado(false, "A justificativa deve ter pelo menos 5 caracteres.");
        }

        if (justificativa.Length > 300)
        {
            return new Resultado(false, "A justificativa deve ter no máximo 300 caracteres.");
        }

        var agendamento = await _context.Agendamentos
            .Include(a => a.Usuario)
            .Include(a => a.Laboratorio)
            .FirstOrDefaultAsync(a => a.Id == agendamentoId);

        if (agendamento is null)
        {
            return new Resultado(false, "Agendamento não encontrado.");
        }

        if (!isAdmin && agendamento.UsuarioId != usuarioId)
        {
            return new Resultado(false, NaoAutorizado: true);
        }

        if (agendamento.Status == StatusAgendamento.Cancelado)
        {
            return new Resultado(false, "Este agendamento já está cancelado.");
        }

        agendamento.Status = StatusAgendamento.Cancelado;
        agendamento.JustificativaCancelamento = justificativa;
        await _context.SaveChangesAsync();

        return await EnviarEmailAsync(
            agendamento.Usuario!.Email,
            "Agendamento cancelado — LaboratHora",
            MontarHtmlCancelamento(agendamento, usuarioNome));
    }

    private async Task<string?> ValidarHorarioAsync(Agendamento agendamento)
    {
        if (agendamento.HoraFim <= agendamento.HoraInicio)
        {
            return "O horário de fim deve ser depois do horário de início.";
        }

        if (agendamento.Data.ToDateTime(agendamento.HoraInicio) < DateTime.Now)
        {
            return "O início do agendamento não pode estar no passado.";
        }

        var conflito = await _context.Agendamentos
            .AsNoTracking()
            .Where(a => a.Id != agendamento.Id
                        && a.LaboratorioId == agendamento.LaboratorioId
                        && a.Data == agendamento.Data
                        && a.Status == StatusAgendamento.Confirmado
                        && agendamento.HoraInicio < a.HoraFim
                        && agendamento.HoraFim > a.HoraInicio)
            .Select(a => new
            {
                a.HoraInicio,
                a.HoraFim,
                UsuarioNome = a.Usuario!.Nome
            })
            .FirstOrDefaultAsync();

        if (conflito is not null)
        {
            return $"Laboratório já reservado nesse horário " +
                $"({conflito.HoraInicio:HH:mm}\u2013{conflito.HoraFim:HH:mm} por {conflito.UsuarioNome}).";
        }

        return null;
    }

    private async Task<Resultado> EnviarEmailAsync(string para, string assunto, string html)
    {
        try
        {
            await _emailService.EnviarAsync(para, assunto, html);
            return new Resultado(true);
        }
        catch (Exception ex)
        {
            // Regra do SPEC: a falha no e-mail não desfaz o agendamento já salvo.
            _logger.LogError(ex, "Falha ao enviar o e-mail \"{Assunto}\" para {Destinatario}.", assunto, para);
            return new Resultado(true, EmailFalhou: true);
        }
    }

    private static string MontarHtmlConfirmacao(Agendamento agendamento, string titulo, string situacao)
    {
        var usuario = WebUtility.HtmlEncode(agendamento.Usuario!.Nome);
        var laboratorio = WebUtility.HtmlEncode(agendamento.Laboratorio!.Numero);
        var motivo = WebUtility.HtmlEncode(agendamento.Motivo);

        return $"""
            <div style="font-family: Arial, sans-serif; color: #222; line-height: 1.5;">
              <h2 style="color: #198754;">{titulo}</h2>
              <p>Olá, {usuario}!</p>
              <p>Seu agendamento no LaboratHora {situacao}.</p>
              <ul>
                <li><strong>Laboratório:</strong> {laboratorio}</li>
                <li><strong>Data:</strong> {agendamento.Data:dd/MM/yyyy}</li>
                <li><strong>Horário:</strong> {agendamento.HoraInicio:HH:mm}–{agendamento.HoraFim:HH:mm}</li>
                <li><strong>Motivo:</strong> {motivo}</li>
              </ul>
            </div>
            """;
    }

    private static string MontarHtmlCancelamento(Agendamento agendamento, string canceladoPor)
    {
        var usuario = WebUtility.HtmlEncode(agendamento.Usuario!.Nome);
        var laboratorio = WebUtility.HtmlEncode(agendamento.Laboratorio!.Numero);
        var motivo = WebUtility.HtmlEncode(agendamento.Motivo);
        var justificativa = WebUtility.HtmlEncode(agendamento.JustificativaCancelamento ?? string.Empty);
        var quemCancelou = WebUtility.HtmlEncode(canceladoPor);

        return $"""
            <div style="font-family: Arial, sans-serif; color: #222; line-height: 1.5;">
              <h2 style="color: #dc3545;">Agendamento cancelado</h2>
              <p>Olá, {usuario}!</p>
              <p>Seu agendamento no LaboratHora foi cancelado.</p>
              <ul>
                <li><strong>Laboratório:</strong> {laboratorio}</li>
                <li><strong>Data:</strong> {agendamento.Data:dd/MM/yyyy}</li>
                <li><strong>Horário:</strong> {agendamento.HoraInicio:HH:mm}–{agendamento.HoraFim:HH:mm}</li>
                <li><strong>Motivo do agendamento:</strong> {motivo}</li>
                <li><strong>Justificativa do cancelamento:</strong> {justificativa}</li>
                <li><strong>Cancelado por:</strong> {quemCancelou}</li>
              </ul>
            </div>
            """;
    }
}
