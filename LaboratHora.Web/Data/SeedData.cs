using LaboratHora.Web.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LaboratHora.Web.Data;

public static class SeedData
{
    public static async Task InicializarAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(nameof(SeedData));

        await context.Database.MigrateAsync();

        if (await context.Usuarios.AnyAsync(u => u.Papel == Papel.Admin))
        {
            return;
        }

        var senha = configuration["SeedAdmin:Senha"];
        if (string.IsNullOrWhiteSpace(senha))
        {
            throw new InvalidOperationException(
                "SeedAdmin:Senha não está configurada. Defina a senha do administrador via " +
                "user-secrets ou variável de ambiente antes de iniciar a aplicação.");
        }

        var admin = new Usuario
        {
            Nome = configuration["SeedAdmin:Nome"] ?? "Administrador",
            Email = (configuration["SeedAdmin:Email"] ?? "admin@labagenda.local").Trim().ToLowerInvariant(),
            Matricula = "ADMIN",
            Papel = Papel.Admin
        };
        admin.SenhaHash = new PasswordHasher<Usuario>().HashPassword(admin, senha);

        context.Usuarios.Add(admin);
        await context.SaveChangesAsync();

        logger.LogInformation("Administrador inicial criado com o e-mail {Email}.", admin.Email);
    }
}
