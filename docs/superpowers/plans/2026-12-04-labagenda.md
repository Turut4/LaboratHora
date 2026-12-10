# LaboratHora Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implementar o sistema LaboratHora de agendamento de laboratórios conforme o `SPEC.md`.

**Architecture:** Um único projeto ASP.NET Core MVC (.NET 10) com Razor + Bootstrap 5, EF Core/Npgsql sobre PostgreSQL, autenticação por cookie, `AgendamentoService` para as regras de negócio e envio de e-mail pela API HTTP do Resend.

**Tech Stack:** C#/.NET 10, ASP.NET Core MVC, EF Core, Npgsql, PostgreSQL (Docker), Bootstrap 5, Resend via `HttpClient`.

**Spec:** `SPEC.md` — é a autoridade. Se houver conflito entre este plano e o SPEC, o SPEC vence. Leia o SPEC inteiro antes de implementar cada tarefa.

## Global Constraints

- **Não fazer:** Repository/Unit of Work próprios, Clean Architecture, múltiplos projetos, CQRS, MediatR, AutoMapper, ASP.NET Identity completo, SPA, Web API separada, JWT, services que só repassam o `DbContext`, filas/background jobs/SignalR, testes automatizados elaborados.
- Um único projeto `LaboratHora.Web/` na raiz do repositório. Nomes de domínio em português.
- .NET 10 (`net10.0`). Use .NET 8 apenas se o ambiente não tiver o 10.
- EF Core Code First + migrations; tabelas `Usuarios`, `Laboratorios`, `Agendamentos`; `Email`, `Matricula` e `Numero` únicos; FKs com `DeleteBehavior.Restrict`.
- PostgreSQL via `docker-compose.yml` com **apenas** o Postgres. Porta do host **5433** (a 5432 já está ocupada nesta máquina); banco/usuário/senha `labagenda`.
- Cookie auth com claims `NameIdentifier`, `Name`, `Email`, `Role`; `PasswordHasher<Usuario>`; sem cadastro público; `[Authorize]`/roles no controller; checagem de dono no cancelamento; antiforgery em todo POST.
- Segredos fora do Git: `appsettings.json` com valores vazios; `ConnectionStrings:Default`, `Resend:ApiKey` e `SeedAdmin:Senha` via user-secrets em desenvolvimento.
- Sem `Resend:ApiKey`, o app sobe normalmente e o e-mail apenas não é enviado; falha de e-mail nunca desfaz o agendamento e gera aviso via TempData.
- Mensagens exatas do SPEC §4 e §6. Alertas TempData no layout; Bootstrap responsivo; `table-responsive`.
- Remover código morto do template (página Privacy etc.).
- Verificação por build + teste funcional real; não criar suíte de testes elaborada.

## Review Focus

- Sobreposição: `10:00–11:00` e `11:00–12:00` devem ser permitidos; `10:30–11:30` deve ser recusado, inclusive quando o existente está cancelado.
- Cancelamento forjado por outro professor deve retornar 403 no POST, não apenas esconder o botão.
- E-mail/matrícula/número de laboratório duplicados devem gerar erro de validação, nunca 500.
- Falha ou ausência da chave do Resend: registro permanece salvo e o usuário vê o aviso.
- Seed cria um único admin na primeira execução, não duplica ao reiniciar e falha com mensagem clara se a senha não estiver configurada.
- `DateOnly`/`TimeOnly` devem fazer binding nos formulários e mapear para `date`/`time` no Postgres.
- Exclusão de usuário/laboratório com agendamentos deve ser bloqueada com a mensagem do SPEC.

---

### Task 1: Fundação, banco, seed e autenticação

**Files:**
- Create: `LaboratHora.Web/` (template MVC), `LaboratHora.Web/Models/{Usuario,Laboratorio,Agendamento,Papel,StatusAgendamento}.cs`, `LaboratHora.Web/Data/{AppDbContext,SeedData}.cs`, `LaboratHora.Web/ViewModels/LoginVM.cs`, `LaboratHora.Web/Controllers/AccountController.cs`, `LaboratHora.Web/Views/Account/{Login,AcessoNegado}.cshtml`, `LaboratHora.Web/Migrations/*`, `docker-compose.yml`, `.config/dotnet-tools.json`, `.gitignore`.
- Modify: `LaboratHora.Web/Program.cs`, `LaboratHora.Web/appsettings.json`, `LaboratHora.Web/Views/Shared/_Layout.cshtml`, `LaboratHora.Web/Views/Home/Index.cshtml`, `LaboratHora.Web/Views/_ViewImports.cshtml`.

**Interfaces:**
- `Papel { Admin = 1, Professor = 2 }`; `StatusAgendamento { Confirmado = 1, Cancelado = 2 }`.
- `AppDbContext(DbContextOptions<AppDbContext>)` com `DbSet<Usuario> Usuarios`, `DbSet<Laboratorio> Laboratorios`, `DbSet<Agendamento> Agendamentos`; `OnModelCreating` configura índices únicos, tamanhos, enums como int e FKs `Restrict`.
- `Usuario` (`Id`, `Nome`, `Email`, `Matricula`, `SenhaHash`, `Papel`, `Agendamentos`), `Laboratorio` (`Id`, `Numero`, `Capacidade`, `Equipamentos`, `Agendamentos`), `Agendamento` (`Id`, `UsuarioId`, `Usuario`, `LaboratorioId`, `Laboratorio`, `Data`, `HoraInicio`, `HoraFim`, `Motivo`, `Status`, `JustificativaCancelamento`, `CriadoEm`).
- `SeedData.InicializarAsync(IServiceProvider services)`: aplica `Database.MigrateAsync()` e cria o admin se não existir nenhum; lê `SeedAdmin:*`; senha vazia lança `InvalidOperationException` com mensagem clara.
- Cookie: `LoginPath = "/Account/Login"`, `AccessDeniedPath = "/Account/AcessoNegado"`, `ExpireTimeSpan = 8h`, `SlidingExpiration = true`.
- `AccountController`: `GET/POST Login`, `POST Logout`, `GET AcessoNegado`; login por e-mail (minúsculo) e senha com mensagem genérica `"E-mail ou senha inválidos."`.

- [ ] **Step 1: Criar o projeto e a infraestrutura local**

```bash
dotnet new mvc -n LaboratHora.Web -f net10.0
dotnet new tool-manifest
dotnet tool install dotnet-ef
dotnet add LaboratHora.Web package Microsoft.EntityFrameworkCore
dotnet add LaboratHora.Web package Microsoft.EntityFrameworkCore.Design
dotnet add LaboratHora.Web package Npgsql.EntityFrameworkCore.PostgreSQL
```

Criar `docker-compose.yml` com `postgres:17`, banco/usuário/senha `labagenda`, volume nomeado e `"5433:5432"`; criar `.gitignore` para `bin/`, `obj/`, `.vs/`, `*.user`, `.superpowers/` e segredos locais. Ajustar `appsettings.json` conforme SPEC §8, sem segredos.

- [ ] **Step 2: Modelos, enums, DbContext e migration**

Implementar os modelos/enums e o `AppDbContext` com data annotations e configuração Fluent. Gerar a migration:

```bash
dotnet ef migrations add Inicial --project LaboratHora.Web
```

Conferir que a migration cria as três tabelas, os índices únicos e as FKs `Restrict`.

- [ ] **Step 3: Seed, Program.cs e autenticação por cookie**

Configurar `AddDbContext` com Npgsql, cookie auth, `UseAuthentication`/`UseAuthorization` na ordem correta, e chamar `SeedData.InicializarAsync` antes do `app.Run()`. Registrar o admin com `PasswordHasher<Usuario>`. Implementar `AccountController`, `LoginVM` e as views de login/acesso negado. A navbar deve mostrar Agendamentos/Laboratórios, Usuários apenas para Admin, nome do usuário e Sair via POST.

- [ ] **Step 4: Verificar banco, seed e login**

```bash
docker compose up -d
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5433;Database=labagenda;Username=labagenda;Password=labagenda" --project LaboratHora.Web
dotnet user-secrets set "SeedAdmin:Senha" "Admin@123" --project LaboratHora.Web
dotnet build LaboratHora.Web
dotnet run --project LaboratHora.Web --urls http://localhost:5080
```

Verificar com HTTP que `/Account/Login` responde 200, que login com as credenciais do seed cria o cookie e que `/Agendamentos` (ou a home autenticada) abre. Encerrar o processo depois.

- [ ] **Step 5: Commit**

```bash
git add .
git commit -m "feat: fundacao do LaboratHora com banco, seed e login"
```

---

### Task 2: CRUD de laboratórios e usuários

**Files:**
- Create: `LaboratHora.Web/Controllers/{LaboratoriosController,UsuariosController}.cs`, `LaboratHora.Web/ViewModels/UsuarioFormVM.cs`, `LaboratHora.Web/Views/Laboratorios/{Index,Details,Create,Edit,Delete}.cshtml`, `LaboratHora.Web/Views/Usuarios/{Index,Create,Edit,Delete}.cshtml`.
- Modify: `LaboratHora.Web/Views/Shared/_Layout.cshtml` se necessário.

**Interfaces:**
- `LaboratoriosController` com `[Authorize]`: `Index`/`Details` para todos; `Create`/`Edit`/`Delete` com `[Authorize(Roles = "Admin")]`. Duplicidade de `Numero` vira erro de `ModelState`. Exclusão com agendamentos bloqueada.
- `UsuariosController` com `[Authorize(Roles = "Admin")]`: CRUD. `UsuarioFormVM` (`Id?`, `Nome`, `Email`, `Matricula`, `Papel`, `Senha?`). No Create a senha é obrigatória; no Edit vazia mantém a atual. E-mail salvo em minúsculas. Duplicidades viram erro de `ModelState`. Admin não exclui a si mesmo; exclusão com agendamentos bloqueada.
- Mensagens de sucesso/erro em `TempData["Sucesso"]`, `TempData["Erro"]` e `TempData["Aviso"]`.

- [ ] **Step 1: Implementar o CRUD de laboratórios**

Criar controller e views com Bootstrap, validação client-side e `table-responsive`. Usar a entidade `Laboratorio` no formulário. Antes de excluir, verificar `Agendamentos` e mostrar `"Não é possível excluir: existem agendamentos vinculados."`.

- [ ] **Step 2: Implementar o CRUD de usuários**

Criar `UsuarioFormVM`, controller e views. Hashear a senha com `PasswordHasher<Usuario>`; nunca exibir `SenhaHash`. Verificar duplicidade de e-mail/matrícula antes de salvar. No Edit, senha vazia preserva o hash atual. Bloquear autoexclusão e exclusão com agendamentos.

- [ ] **Step 3: Verificar build e rotas**

```bash
dotnet build LaboratHora.Web
dotnet run --project LaboratHora.Web --urls http://localhost:5080
```

Com o cookie de admin, abrir `/Laboratorios` e `/Usuarios`, criar/editar um registro e confirmar as mensagens. Com um professor, confirmar que `/Usuarios` redireciona para Acesso Negado. Encerrar o processo.

- [ ] **Step 4: Commit**

```bash
git add .
git commit -m "feat: CRUD de laboratorios e usuarios"
```

---

### Task 3: Agendamentos e e-mail

**Files:**
- Create: `LaboratHora.Web/Services/{IEmailService,ResendEmailService,AgendamentoService}.cs`, `LaboratHora.Web/ViewModels/{AgendamentoFormVM,CancelamentoVM}.cs`, `LaboratHora.Web/Controllers/AgendamentosController.cs`, `LaboratHora.Web/Views/Agendamentos/{Index,Create,Cancelar}.cshtml`.
- Modify: `LaboratHora.Web/Program.cs`, `LaboratHora.Web/appsettings.json`, `LaboratHora.Web/Views/Shared/_Layout.cshtml`.

**Interfaces:**
- `IEmailService.EnviarAsync(string para, string assunto, string html)`.
- `ResendEmailService` registrado com `AddHttpClient<IEmailService, ResendEmailService>()`; `POST https://api.resend.com/emails`, Bearer `Resend:ApiKey`, corpo `{ from, to, subject, html }`; erro lança exceção com o corpo. Chave vazia lança `InvalidOperationException` (o `AgendamentoService` captura e loga).
- `AgendamentoService(AppDbContext, IEmailService, ILogger<AgendamentoService>)` com:
  - `Task<Resultado> CriarAsync(Agendamento novo)`
  - `Task<Resultado> CancelarAsync(int agendamentoId, int usuarioId, string usuarioNome, bool isAdmin, string justificativa)`
  - `public record Resultado(bool Sucesso, string? Erro = null, bool NaoAutorizado = false, bool EmailFalhou = false)`
- Regras exatas do SPEC §4: fim > início; início não passado; conflito apenas com `Confirmado` e sobreposição estrita; mensagem `"Laboratório já reservado nesse horário (HH:mm–HH:mm por Fulano)."`; salvar antes de enviar; falha de e-mail gera `EmailFalhou = true` e log; cancelamento exige justificativa ≥ 5, só dono/admin, não cancela duas vezes, não apaga o registro.
- `AgendamentosController` com `[Authorize]`: `Index` com filtros `data` e `laboratorioId` (padrão de hoje em diante), `Create` GET/POST sempre no nome do usuário logado, `Cancelar/{id}` GET/POST com checagem de dono/admin e `Forbid()` quando indevido.
- E-mails de confirmação/cancelamento com laboratório, data, horário, motivo e, no cancelamento, justificativa e quem cancelou.

- [ ] **Step 1: Implementar o serviço de e-mail**

Criar `IEmailService` e `ResendEmailService` com `HttpClient` tipado, tratamento de status de erro e log quando a chave estiver vazia. Registrar no `Program.cs`.

- [ ] **Step 2: Implementar o AgendamentoService**

Implementar as regras de criação e cancelamento com consultas EF Core, sem exceptions para fluxo normal. Montar os HTMLs dos e-mails. Garantir que falha de e-mail não desfaça o save.

- [ ] **Step 3: Implementar controller, view models e views**

Criar `AgendamentoFormVM`, `CancelamentoVM`, `AgendamentosController` e as views. Index com filtros, badges verde/vermelho, botão Cancelar apenas para dono/admin; Create com selects e inputs `date`/`time`; Cancelar com resumo e justificativa. Usar TempData para sucesso/erro/aviso.

- [ ] **Step 4: Verificar criação, conflito, cancelamento e e-mail**

```bash
dotnet build LaboratHora.Web
docker compose up -d
dotnet run --project LaboratHora.Web --urls http://localhost:5080
```

Verificar: criar agendamento; recusar sobreposição; permitir horários encostados; cancelar com justificativa; recusar justificativa curta; professor não cancela de outro (403); sem chave Resend o registro é salvo e o aviso aparece. Encerrar o processo.

- [ ] **Step 5: Commit**

```bash
git add .
git commit -m "feat: agendamentos com conflito, cancelamento e email"
```

---

### Task 4: UX, README e aceite final

**Files:**
- Modify: `LaboratHora.Web/Views/Shared/_Layout.cshtml`, views de formulários, `LaboratHora.Web/Controllers/HomeController.cs`, `LaboratHora.Web/Views/Home/Index.cshtml`, `LaboratHora.Web/Views/Shared/_Layout.cshtml.css` se necessário, `LaboratHora.Web/Views/Home/Privacy.cshtml` (remover).
- Create: `README.md`.

**Interfaces:**
- Home redireciona para `/Agendamentos` quando autenticado; landing simples quando anônimo.
- Navbar colapsável, alertas TempData no layout, tabelas em `table-responsive`, `_ValidationScriptsPartial` nos formulários.
- README com pré-requisitos, `docker compose up -d`, comandos de user-secrets (porta 5433), como rodar, credenciais do admin seed, observação sobre o Resend e mapa requisito → arquivo.

- [ ] **Step 1: Ajustes de UX e limpeza**

Remover a página Privacy e links mortos. Garantir navbar responsiva, alertas Bootstrap para `Sucesso`/`Erro`/`Aviso`, validação client-side e tabelas responsivas. Ajustar a Home.

- [ ] **Step 2: Escrever o README**

Documentar os comandos exatos, incluindo a porta 5433, `dotnet tool restore`, `dotnet user-secrets`, `dotnet run --project LaboratHora.Web` e a limitação do Resend. Incluir a tabela requisito → arquivo.

- [ ] **Step 3: Executar o aceite do SPEC §10**

Subir o Postgres, aplicar migrations, rodar o app e conferir cada item do §10 que não depende de uma chave real do Resend. Registrar no relatório o que foi verificado e o que ficou pendente por falta de credencial.

- [ ] **Step 4: Commit**

```bash
git add .
git commit -m "docs: README e ajustes finais de UX"
```
