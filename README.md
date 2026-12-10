# LaboratHora

![Logo do LaboratHora, um relógio com um chip no centro](LaboratHora.Web/wwwroot/images/laborathora.png)

Sistema web de agendamento de laboratórios acadêmicos. Permite que administradores
gerenciem usuários e laboratórios e que professores reservem e editem horários, com bloqueio
de conflitos, cancelamento com justificativa e notificações por e-mail.

## Stack

- **.NET 10** (LTS) com **ASP.NET Core MVC** (Razor + Bootstrap 5)
- **PostgreSQL 17** via Docker Compose
- **Entity Framework Core** com **Npgsql** (Code First + migrations)
- Autenticação por **cookie** com claims e `PasswordHasher<Usuario>` (PBKDF2)
- E-mail pela API HTTP do **Resend**, via `HttpClient` tipado

## Pré-requisitos

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- Docker com Docker Compose
- Porta **5433** livre no host

## 1. Subir o PostgreSQL

Na raiz do repositório:

```bash
docker compose up -d
```

O serviço `postgres` do compose publica a porta **5433** no host (mapeada para a 5432
dentro do container), evitando conflito com um PostgreSQL que já esteja usando a porta
5432. O container do projeto é o `labagenda-postgres`. Se a porta 5433 também estiver
ocupada, ajuste a porta publicada no `docker-compose.yml` e a connection string nos
user-secrets (seção 2).

Para conferir:

```bash
docker compose ps
```

## 2. Restaurar as ferramentas e configurar os segredos

Restaure a ferramenta local `dotnet-ef` (útil para comandos manuais de migration):

```bash
dotnet tool restore
```

Os segredos ficam em **user-secrets**, fora do Git. Rode na raiz do repositório:

```bash
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5433;Database=labagenda;Username=labagenda;Password=labagenda" --project LaboratHora.Web
dotnet user-secrets set "SeedAdmin:Email" "admin@labagenda.local" --project LaboratHora.Web
dotnet user-secrets set "SeedAdmin:Senha" "Admin@123" --project LaboratHora.Web
```

Opcional, para envio real de e-mail (veja a seção do Resend):

```bash
dotnet user-secrets set "Resend:ApiKey" "re_sua_chave_aqui" --project LaboratHora.Web
```

`SeedAdmin:Nome` já tem o valor padrão `Administrador` em `appsettings.json`. O
`Resend:From` também já vem configurado como `LaboratHora <onboarding@resend.dev>`.

## 3. Rodar a aplicação

```bash
dotnet run --project LaboratHora.Web
```

Ao iniciar, o `SeedData` aplica automaticamente as migrations pendentes
(`Database.MigrateAsync()`) e cria o administrador caso ainda não exista nenhum.

Acesse <http://localhost:5028>.

Para usar o perfil HTTPS (`https://localhost:7014`), rode
`dotnet run --project LaboratHora.Web --launch-profile https`; ele exige um
certificado de desenvolvimento confiável (`dotnet dev-certs https --trust`).

Para usar outra porta (por exemplo, 5080), informe `--urls`:

```bash
dotnet run --project LaboratHora.Web --urls http://localhost:5080
```

Se preferir aplicar as migrations manualmente:

```bash
dotnet ef database update --project LaboratHora.Web --startup-project LaboratHora.Web
```

### Credenciais do seed local

| Campo | Valor |
|---|---|
| E-mail | `admin@labagenda.local` |
| Senha | `Admin@123` |

A senha **não** está no `appsettings.json` nem no código: ela vem do user-secret
`SeedAdmin:Senha` (configurado acima). A credencial `Admin@123` é apenas o exemplo
local deste roteiro; troque a senha fora desse cenário.

## 4. Resend (e-mail)

O aplicativo sobe normalmente **sem** `Resend:ApiKey`. Nesse caso, o agendamento é
salvo e a falha de envio é apenas registrada no log, com um aviso ao usuário
(“Agendamento salvo, mas o e-mail não pôde ser enviado.”). O envio real de e-mail não
faz parte do fluxo obrigatório para a demonstração.

Limitações do Resend sem domínio verificado:

- O remetente precisa ser `onboarding@resend.dev`.
- Só é possível enviar para o **e-mail da própria conta Resend**.

Por isso, para demonstrar o envio real, cadastre como usuário de teste o mesmo e-mail
da conta Resend. Com uma chave válida e um usuário com esse e-mail, a confirmação e o
cancelamento enviam mensagens de verdade.

## 5. Onde cada requisito da prova está implementado

| Requisito | Arquivo / trecho |
|---|---|
| Login, logout e acesso negado | `LaboratHora.Web/Controllers/AccountController.cs`; views em `Views/Account/` |
| Autenticação por cookie e claims | `LaboratHora.Web/Program.cs` (`AddAuthentication().AddCookie()`); claims em `AccountController.Login` |
| Hash de senha (nunca texto puro) | `LaboratHora.Web/Controllers/AccountController.cs` e `Services/UsuarioService.cs` (`PasswordHasher<Usuario>`) |
| CRUD de usuários (somente Admin) | `LaboratHora.Web/Controllers/UsuariosController.cs`; regras em `Services/UsuarioService.cs`; views em `Views/Usuarios/` |
| CRUD de laboratórios | `LaboratHora.Web/Controllers/LaboratoriosController.cs`; regras em `Services/LaboratorioService.cs`; views em `Views/Laboratorios/` |
| Criação e listagem de agendamentos | `LaboratHora.Web/Controllers/AgendamentosController.cs`; `Views/Agendamentos/` |
| Regra de conflito de horário | `LaboratHora.Web/Services/AgendamentoService.cs` (`ValidarHorarioAsync`) |
| Edição de agendamento (dono ou Admin, antes do início) | `AgendamentoService.EditarAsync`; `AgendamentosController.Edit` (GET/POST) |
| Cancelamento com justificativa e autorização | `AgendamentoService.CancelarAsync`; `AgendamentosController.Cancelar` (GET/POST) |
| Envio de e-mail (Resend) | `LaboratHora.Web/Services/ResendEmailService.cs`, `IEmailService.cs` e templates em `AgendamentoService` |
| Seed do administrador | `LaboratHora.Web/Data/SeedData.cs`; configuração em `appsettings.json` |
| Banco, migrations e FKs Restrict | `LaboratHora.Web/Data/AppDbContext.cs`; `LaboratHora.Web/Migrations/`; `docker-compose.yml` |
| UX: navbar, alertas, responsividade, validação | `Views/Shared/_Layout.cshtml`; `Views/**/*.cshtml` (`table-responsive`, `_ValidationScriptsPartial`); `wwwroot/css/site.css` |

## 6. Verificação e aceite

Build sem warnings:

```bash
dotnet build LaboratHora.Web --nologo
```

Fluxo mínimo de aceite:

1. `docker compose up -d` e `dotnet run --project LaboratHora.Web`.
2. Entrar com o admin do seed.
3. Criar dois professores (por exemplo, `prof1` e `prof2`) em **Usuários** e um
   laboratório em **Laboratórios**.
4. Sair e entrar como `prof1`; criar um agendamento e guardar o `{id}` que aparece no
   link **Cancelar** (ou na URL da página de cancelamento).
5. Repetir o mesmo horário/laboratório: o sistema deve recusar com a mensagem de
   conflito. Horários encostados (10:00–11:00 e 11:00–12:00) são permitidos.
6. Sair e entrar como `prof2`; como o botão de cancelar não aparece para quem não é
   dono, acesse diretamente `/Agendamentos/Cancelar/{id}` do agendamento do `prof1` e
   confirme o acesso negado.
7. Sair e entrar como `prof1`; cancelar o próprio agendamento com justificativa.
8. Observar o aviso de e-mail, que aparece logo após criar ou cancelar um agendamento
   quando `Resend:ApiKey` não está configurada. Se ele já tiver sido exibido, repita
   uma dessas operações para vê-lo novamente.

## 7. Como parar

- Aplicação: `Ctrl+C` no terminal do `dotnet run`.
- PostgreSQL: `docker compose stop` (mantém o volume e os dados) ou
  `docker compose down` (remove o container, mas preserva o volume nomeado).
  Evite `docker compose down -v` se quiser manter os dados.

## 8. Documentação de estudo

O índice comentado, o glossário e as trilhas de estudo estão em
[docs/estudo/README.md](docs/estudo/README.md). Para o roteiro de demonstração e
as perguntas prováveis da apresentação, veja
[docs/estudo/09-guia-de-apresentacao.md](docs/estudo/09-guia-de-apresentacao.md).
