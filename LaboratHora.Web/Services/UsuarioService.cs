using LaboratHora.Web.Data;
using LaboratHora.Web.Models;
using LaboratHora.Web.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Services;

public class UsuarioService
{
    public const string MensagemAutoExclusao =
        "Você não pode excluir o próprio usuário.";

    private const string MensagemVinculo =
        "Não é possível excluir: existem agendamentos vinculados.";

    private const string MensagemEmailDuplicado =
        "Já existe um usuário com este e-mail.";

    private const string MensagemMatriculaDuplicada =
        "Já existe um usuário com esta matrícula.";

    private readonly AppDbContext _context;
    private readonly PasswordHasher<Usuario> _passwordHasher = new();

    public UsuarioService(AppDbContext context)
    {
        _context = context;
    }

    // As validações também normalizam o model, para o formulário reexibir os valores já tratados.
    public async Task<List<(string Campo, string Mensagem)>> ValidarNovoAsync(UsuarioFormVM model)
    {
        Normalizar(model);
        var erros = new List<(string Campo, string Mensagem)>();

        if (string.IsNullOrWhiteSpace(model.Senha))
        {
            erros.Add((nameof(model.Senha), "A senha é obrigatória."));
        }

        ValidarTamanhoDaSenha(model, erros);
        await ValidarDuplicidadeAsync(model, null, erros);
        return erros;
    }

    public async Task<List<(string Campo, string Mensagem)>> ValidarEdicaoAsync(
        Usuario usuario, UsuarioFormVM model, int usuarioAtualId)
    {
        Normalizar(model);
        var erros = new List<(string Campo, string Mensagem)>();

        ValidarTamanhoDaSenha(model, erros);
        await ValidarDuplicidadeAsync(model, usuario.Id, erros);

        if (usuario.Id == usuarioAtualId && model.Papel != usuario.Papel)
        {
            // Evita que o cookie com o claim antigo continue permitindo ações de Admin.
            erros.Add((nameof(model.Papel), "Você não pode alterar o próprio papel."));
        }
        else if (usuario.Papel == Papel.Admin && model.Papel != Papel.Admin)
        {
            var outrosAdmins = await _context.Usuarios
                .CountAsync(u => u.Papel == Papel.Admin && u.Id != usuario.Id);

            if (outrosAdmins == 0)
            {
                erros.Add((nameof(model.Papel), "Não é possível rebaixar o último administrador do sistema."));
            }
        }

        return erros;
    }

    public Task<List<(string Campo, string Mensagem)>> CriarAsync(UsuarioFormVM model)
    {
        var usuario = new Usuario
        {
            Nome = model.Nome,
            Email = model.Email,
            Matricula = model.Matricula,
            Papel = model.Papel
        };
        usuario.SenhaHash = _passwordHasher.HashPassword(usuario, model.Senha!);

        _context.Usuarios.Add(usuario);
        return SalvarAsync();
    }

    public Task<List<(string Campo, string Mensagem)>> AtualizarAsync(Usuario usuario, UsuarioFormVM model)
    {
        usuario.Nome = model.Nome;
        usuario.Email = model.Email;
        usuario.Matricula = model.Matricula;
        usuario.Papel = model.Papel;

        // Senha vazia na edição mantém a atual.
        if (!string.IsNullOrWhiteSpace(model.Senha))
        {
            usuario.SenhaHash = _passwordHasher.HashPassword(usuario, model.Senha);
        }

        return SalvarAsync();
    }

    public async Task<Resultado> ExcluirAsync(Usuario usuario, int usuarioAtualId)
    {
        if (usuario.Id == usuarioAtualId)
        {
            return new Resultado(false, MensagemAutoExclusao);
        }

        // O claim do cookie pode estar desatualizado após um rebaixamento; confere no banco.
        var usuarioAtual = await _context.Usuarios
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == usuarioAtualId);

        if (usuarioAtual?.Papel != Papel.Admin)
        {
            return new Resultado(false, NaoAutorizado: true);
        }

        if (await _context.Agendamentos.AnyAsync(a => a.UsuarioId == usuario.Id))
        {
            return new Resultado(false, MensagemVinculo);
        }

        _context.Usuarios.Remove(usuario);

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
        catch (DbUpdateException ex) when (ex.EhViolacaoDeUnicidade(out var constraintName))
        {
            // Corrida entre a checagem e a gravação: o índice único é a garantia final.
            return [ErroDeDuplicidade(constraintName)];
        }

        return [];
    }

    private async Task ValidarDuplicidadeAsync(
        UsuarioFormVM model, int? idIgnorado, List<(string Campo, string Mensagem)> erros)
    {
        if (await _context.Usuarios.AnyAsync(u => u.Email == model.Email && u.Id != idIgnorado))
        {
            erros.Add((nameof(model.Email), MensagemEmailDuplicado));
        }

        if (await _context.Usuarios.AnyAsync(u => u.Matricula == model.Matricula && u.Id != idIgnorado))
        {
            erros.Add((nameof(model.Matricula), MensagemMatriculaDuplicada));
        }
    }

    private static void ValidarTamanhoDaSenha(
        UsuarioFormVM model, List<(string Campo, string Mensagem)> erros)
    {
        if (!string.IsNullOrWhiteSpace(model.Senha) && model.Senha.Length < 6)
        {
            erros.Add((nameof(model.Senha), "A senha deve ter pelo menos 6 caracteres."));
        }
    }

    private static (string Campo, string Mensagem) ErroDeDuplicidade(string? constraintName)
    {
        if (constraintName?.Contains("Email", StringComparison.OrdinalIgnoreCase) == true)
        {
            return ("Email", MensagemEmailDuplicado);
        }

        if (constraintName?.Contains("Matricula", StringComparison.OrdinalIgnoreCase) == true)
        {
            return ("Matricula", MensagemMatriculaDuplicada);
        }

        return (string.Empty, "Já existe um usuário com este e-mail ou matrícula.");
    }

    private static void Normalizar(UsuarioFormVM model)
    {
        model.Nome = (model.Nome ?? string.Empty).Trim();
        model.Email = (model.Email ?? string.Empty).Trim().ToLowerInvariant();
        model.Matricula = (model.Matricula ?? string.Empty).Trim();
    }
}
