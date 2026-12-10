using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Services;

public class LaboratorioService
{
    private const string MensagemVinculo =
        "Não é possível excluir: existem agendamentos vinculados.";

    private const string MensagemNumeroDuplicado =
        "Já existe um laboratório com este número.";

    private readonly AppDbContext _context;

    public LaboratorioService(AppDbContext context)
    {
        _context = context;
    }

    // Também normaliza o model, para o formulário reexibir os valores já tratados.
    public async Task<List<(string Campo, string Mensagem)>> ValidarAsync(Laboratorio model)
    {
        model.Numero = (model.Numero ?? string.Empty).Trim();
        model.Equipamentos = string.IsNullOrWhiteSpace(model.Equipamentos)
            ? null
            : model.Equipamentos.Trim();

        var erros = new List<(string Campo, string Mensagem)>();

        // No cadastro o Id é 0, então a comparação vale para todos os laboratórios.
        if (await _context.Laboratorios.AnyAsync(l => l.Numero == model.Numero && l.Id != model.Id))
        {
            erros.Add((nameof(model.Numero), MensagemNumeroDuplicado));
        }

        return erros;
    }

    public Task<List<(string Campo, string Mensagem)>> CriarAsync(Laboratorio model)
    {
        _context.Laboratorios.Add(model);
        return SalvarAsync();
    }

    public Task<List<(string Campo, string Mensagem)>> AtualizarAsync(
        Laboratorio laboratorio, Laboratorio model)
    {
        laboratorio.Numero = model.Numero;
        laboratorio.Capacidade = model.Capacidade;
        laboratorio.Equipamentos = model.Equipamentos;
        return SalvarAsync();
    }

    public async Task<Resultado> ExcluirAsync(Laboratorio laboratorio)
    {
        if (await _context.Agendamentos.AnyAsync(a => a.LaboratorioId == laboratorio.Id))
        {
            return new Resultado(false, MensagemVinculo);
        }

        _context.Laboratorios.Remove(laboratorio);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeChaveEstrangeira())
        {
            // Corrida com a criação de um agendamento entre a checagem e o DELETE.
            return new Resultado(false, MensagemVinculo);
        }

        return new Resultado(true);
    }

    private async Task<List<(string Campo, string Mensagem)>> SalvarAsync()
    {
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.EhViolacaoDeUnicidade(out _))
        {
            // Corrida entre a checagem e a gravação: o índice único é a garantia final.
            return [(nameof(Laboratorio.Numero), MensagemNumeroDuplicado)];
        }

        return [];
    }
}
