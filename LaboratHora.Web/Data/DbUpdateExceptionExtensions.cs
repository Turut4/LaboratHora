using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LaboratHora.Web.Data;

public static class DbUpdateExceptionExtensions
{
    /// <summary>Violação de índice único (SQLSTATE 23505).</summary>
    public static bool EhViolacaoDeUnicidade(this DbUpdateException ex, out string? constraintName)
    {
        if (ex.InnerException is PostgresException { SqlState: "23505" } postgres)
        {
            constraintName = postgres.ConstraintName;
            return true;
        }

        constraintName = null;
        return false;
    }

    /// <summary>Violação de chave estrangeira (SQLSTATE 23503).</summary>
    public static bool EhViolacaoDeChaveEstrangeira(this DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: "23503" };
}
