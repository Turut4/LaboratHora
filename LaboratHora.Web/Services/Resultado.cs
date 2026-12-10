namespace LaboratHora.Web.Services;

public record Resultado(
    bool Sucesso,
    string? Erro = null,
    bool NaoAutorizado = false,
    bool EmailFalhou = false);
