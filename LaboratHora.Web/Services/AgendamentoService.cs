using System.Net;
using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Services;

public record Resultado(
    bool Sucesso,
    string? Erro = null,
    bool NaoAutorizado = false,
    bool EmailFalhou = false);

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
        if (novo.HoraFim <= novo.HoraInicio)
        {
            return new Resultado(false, "O horário de fim deve ser depois do horário de início.");
        }

        if (novo.Data.ToDateTime(novo.HoraInicio) < DateTime.Now)
        {
            return new Resultado(false, "O início do agendamento não pode estar no passado.");
        }

        var conflito = await _context.Agendamentos
            .AsNoTracking()
            .Where(a => a.LaboratorioId == novo.LaboratorioId
                        && a.Data == novo.Data
                        && a.Status == StatusAgendamento.Confirmado
                        && novo.HoraInicio < a.HoraFim
                        && novo.HoraFim > a.HoraInicio)
            .Select(a => new
            {
                a.HoraInicio,
                a.HoraFim,
                UsuarioNome = a.Usuario!.Nome
            })
            .FirstOrDefaultAsync();

        if (conflito is not null)
        {
            return new Resultado(
                false,
                $"Laboratório já reservado nesse horário " +
                $"({conflito.HoraInicio:HH:mm}\u2013{conflito.HoraFim:HH:mm} por {conflito.UsuarioNome}).");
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
            MontarHtmlConfirmacao(salvo));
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

    private static string MontarHtmlConfirmacao(Agendamento agendamento)
    {
        var usuario = WebUtility.HtmlEncode(agendamento.Usuario!.Nome);
        var laboratorio = WebUtility.HtmlEncode(agendamento.Laboratorio!.Numero);
        var motivo = WebUtility.HtmlEncode(agendamento.Motivo);

        return $"""
            <div style="font-family: Arial, sans-serif; color: #222; line-height: 1.5;">
              <h2 style="color: #198754;">Agendamento confirmado</h2>
              <p>Olá, {usuario}!</p>
              <p>Seu agendamento no LaboratHora foi confirmado.</p>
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
