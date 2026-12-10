# SPEC — LaboratHora: Agendamento de Laboratórios

> Documento de requisitos para o agente que vai implementar o sistema.
> Origem: Prova II de Programação Web II (Sistemas de Informação — UEG). Entrega e apresentação ao professor em **10/12/2026**.
> Arquitetura de referência: `arquitetura-agendamento-labs.excalidraw`.

## 0. Regra de ouro: sem over-engineering

Faça a solução **mais simples que atende todos os requisitos**. O aluno precisa conseguir explicar cada arquivo ao professor.

**NÃO faça:**
- Repository pattern / Unit of Work próprios (o `DbContext` já é isso).
- Clean Architecture, múltiplos projetos (Domain/Application/Infra), CQRS, MediatR, AutoMapper.
- ASP.NET Identity completo (tabelas `AspNet*`, UI do Identity).
- SPA (React/Angular/Vue), Web API separada, JWT.
- Services que só repassam chamadas ao `DbContext` (ex.: `LaboratorioService`).
- Notificações internas, filas, background jobs, SignalR.
- Testes automatizados elaborados (não são exigidos; não gaste tempo aqui).

**FAÇA:**
- Um único projeto ASP.NET Core MVC.
- Injeção de dependência nativa do ASP.NET Core.
- Código limpo, nomes em português (domínio), comentários só onde a regra não é óbvia.

## 1. Stack

| Item | Escolha |
|---|---|
| Framework | ASP.NET Core MVC, C#, **.NET 10 (LTS)**. Use .NET 8 só se o ambiente não tiver o 10 |
| Views | Razor (`.cshtml`) + **Bootstrap 5** (o que já vem no template `dotnet new mvc`) |
| ORM | EF Core + `Npgsql.EntityFrameworkCore.PostgreSQL` |
| Banco | PostgreSQL (fornecer `docker-compose.yml` só com o Postgres para rodar localmente) |
| Autenticação | Cookie Authentication (`AddAuthentication().AddCookie()`) com claims |
| Hash de senha | `Microsoft.AspNetCore.Identity.PasswordHasher<Usuario>` (PBKDF2), **sem** o Identity completo |
| E-mail | API HTTP do **Resend** via `HttpClient` tipado (sem SDK obrigatório) |

Pacotes NuGet esperados: `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Design`, `Npgsql.EntityFrameworkCore.PostgreSQL`. A classe `PasswordHasher<T>` já vem no shared framework do ASP.NET Core; se não resolver, adicione `Microsoft.Extensions.Identity.Core`.

## 2. Estrutura de pastas

```
LaboratHora.Web/
  Controllers/
    AccountController.cs        // login, logout, acesso negado
    UsuariosController.cs       // [Authorize(Roles="Admin")] CRUD
    LaboratoriosController.cs   // [Authorize]; Create/Edit/Delete só Admin
    AgendamentosController.cs   // [Authorize]
    HomeController.cs
  Models/
    Usuario.cs
    Laboratorio.cs
    Agendamento.cs
    Papel.cs                    // enum
    StatusAgendamento.cs        // enum
  ViewModels/                   // formulários: LoginVM, UsuarioFormVM, AgendamentoFormVM, CancelamentoVM
  Data/
    AppDbContext.cs
    SeedData.cs                 // cria o admin inicial
  Services/
    IEmailService.cs
    ResendEmailService.cs
    AgendamentoService.cs       // única regra de negócio real
  Views/ ...
  Migrations/
  Program.cs
  appsettings.json
docker-compose.yml
README.md
```

## 3. Modelo de dados

Use Code First com migrations. Nomes de tabela no plural (`Usuarios`, `Laboratorios`, `Agendamentos`).

### Usuario
| Campo | Tipo | Regras |
|---|---|---|
| Id | int | PK |
| Nome | string(100) | obrigatório |
| Email | string(150) | obrigatório, **único**, formato de e-mail; guardar em minúsculas |
| Matricula | string(30) | obrigatório, **único** |
| SenhaHash | string | obrigatório; nunca exibir |
| Papel | enum `Papel { Admin = 1, Professor = 2 }` | obrigatório; salvar como int |

### Laboratorio
| Campo | Tipo | Regras |
|---|---|---|
| Id | int | PK |
| Numero | string(20) | obrigatório, **único** (ex.: "Lab 03") |
| Capacidade | int | obrigatório, > 0 |
| Equipamentos | string(500) | opcional, texto livre (ex.: "30 PCs, projetor, ar-condicionado") |

### Agendamento
| Campo | Tipo | Regras |
|---|---|---|
| Id | int | PK |
| UsuarioId | int | FK → Usuario, obrigatório |
| LaboratorioId | int | FK → Laboratorio, obrigatório |
| Data | `DateOnly` | obrigatório |
| HoraInicio | `TimeOnly` | obrigatório |
| HoraFim | `TimeOnly` | obrigatório, > HoraInicio |
| Motivo | string(300) | obrigatório (aula/evento) |
| Status | enum `StatusAgendamento { Confirmado = 1, Cancelado = 2 }` | padrão Confirmado |
| JustificativaCancelamento | string(300)? | obrigatória quando Status = Cancelado |
| CriadoEm | DateTime (UTC) | preenchido automaticamente |

Relacionamentos: Usuario 1:N Agendamento e Laboratorio 1:N Agendamento, ambos com `DeleteBehavior.Restrict`.

## 4. Regras de negócio (ficam em `AgendamentoService`)

1. **Criar agendamento**
   - `HoraFim > HoraInicio`, senão erro de validação.
   - Data/hora de início não pode estar no passado.
   - **Sem conflito**: não pode existir outro agendamento **Confirmado** no mesmo laboratório, na mesma data, com horário sobreposto:
     `novo.HoraInicio < existente.HoraFim && novo.HoraFim > existente.HoraInicio`.
   - Se houver conflito, voltar ao formulário com a mensagem: "Laboratório já reservado nesse horário (HH:mm–HH:mm por Fulano)."
   - Salvar com `Status = Confirmado` e enviar o **e-mail de confirmação** para o usuário dono do agendamento.
2. **Cancelar agendamento**
   - Justificativa é obrigatória (mínimo 5 caracteres).
   - Só pode cancelar: o **dono** do agendamento ou um **Admin**. Qualquer outro caso retorna `Forbid()`.
   - Não é possível cancelar um agendamento já cancelado.
   - Definir `Status = Cancelado`, salvar a justificativa e enviar o **e-mail de cancelamento** ao dono (incluir a justificativa e quem cancelou).
   - Cancelamento **não apaga** o registro.
3. **Falha no envio de e-mail não desfaz a operação.** Salve primeiro, depois tente enviar; se falhar, registre com `ILogger` e mostre um aviso (TempData): "Agendamento salvo, mas o e-mail não pôde ser enviado."

O `AgendamentoService` recebe `AppDbContext` e `IEmailService` por injeção. Devolva o resultado de forma simples, por exemplo um record `Resultado(bool Sucesso, string? Erro)`, sem exceptions para fluxo normal.

## 5. Autenticação e autorização

- `Program.cs`: `AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => { o.LoginPath = "/Account/Login"; o.AccessDeniedPath = "/Account/AcessoNegado"; o.ExpireTimeSpan = TimeSpan.FromHours(8); o.SlidingExpiration = true; })`, mais `app.UseAuthentication(); app.UseAuthorization();` na ordem correta.
- **Login** por e-mail e senha. Use `PasswordHasher<Usuario>.VerifyHashedPassword`. Com senha errada ou e-mail inexistente, mostre a **mesma** mensagem genérica: "E-mail ou senha inválidos."
- Claims gravadas no cookie: `NameIdentifier` (Id), `Name` (Nome), `Email`, `Role` (Papel como string).
- Logout: `HttpContext.SignOutAsync()` via **POST** com antiforgery.
- Não existe cadastro público. Só o Admin cadastra usuários.
- **Seed**: na inicialização, aplicar migrations (`Database.Migrate()`) e, se não existir nenhum Admin, criar um com dados lidos de configuração (`SeedAdmin:Nome`, `SeedAdmin:Email`, `SeedAdmin:Senha`). Documentar no README.

### Matriz de permissões

| Ação | Admin | Professor |
|---|---|---|
| CRUD de usuários e papéis | ✅ | ❌ |
| Ver laboratórios | ✅ | ✅ |
| Criar/editar/excluir laboratórios | ✅ | ❌ |
| Criar agendamento | ✅ (pode escolher o usuário dono) | ✅ (sempre em nome próprio) |
| Ver agendamentos | todos | todos (para ver a disponibilidade); o botão Cancelar só aparece nos próprios |
| Cancelar agendamento | qualquer um | só os próprios |

Proteja **no controller**, com `[Authorize]` / `[Authorize(Roles = "Admin")]` e a checagem de dono. Esconder botões na view é só UX.

## 6. Telas / rotas

Layout com navbar Bootstrap: Agendamentos, Laboratórios, Usuários (só Admin), nome do usuário e botão Sair. Deve ser responsivo (testar em largura de celular).

| Rota | Tela |
|---|---|
| `GET/POST /Account/Login` | Formulário de login |
| `POST /Account/Logout` | Sair |
| `GET /Account/AcessoNegado` | Mensagem 403 amigável |
| `/Usuarios` (Index, Create, Edit, Delete) | Lista e formulários. No Create a senha é obrigatória; no Edit é opcional (vazia mantém a atual). Admin não pode excluir a si mesmo |
| `/Laboratorios` (Index, Details, Create, Edit, Delete) | Lista com número, capacidade e equipamentos |
| `/Agendamentos` (Index) | Lista com filtros simples por **data** e **laboratório** (querystring). Padrão: de hoje em diante. Badge de status (verde Confirmado, vermelho Cancelado) |
| `/Agendamentos/Create` | Select de laboratório, data, hora início, hora fim e motivo |
| `/Agendamentos/Cancelar/{id}` (GET/POST) | Mostra o resumo e pede a justificativa |
| `/` (Home) | Redireciona para `/Agendamentos` se estiver logado |

Excluir usuário ou laboratório que tem agendamentos: **bloquear** e mostrar a mensagem "Não é possível excluir: existem agendamentos vinculados." (o FK é Restrict; verificar antes de remover).

Toda ação POST deve usar `[ValidateAntiForgeryToken]`. Mensagens de sucesso e erro via `TempData` com alert Bootstrap no layout.

## 7. E-mail (Resend)

```csharp
public interface IEmailService
{
    Task EnviarAsync(string para, string assunto, string html);
}
```

`ResendEmailService`:
- Registrar com `builder.Services.AddHttpClient<IEmailService, ResendEmailService>()`.
- `POST https://api.resend.com/emails`, header `Authorization: Bearer {Resend:ApiKey}`, corpo JSON `{ "from": Resend:From, "to": [para], "subject": assunto, "html": html }`.
- Em status de erro, lançar exceção com o corpo da resposta (o `AgendamentoService` captura e loga, conforme a regra 4.3).
- Templates HTML simples, montados no próprio service ou num método auxiliar, com laboratório, data, horário, motivo e, no cancelamento, justificativa e quem cancelou.

Observação para o README: sem domínio verificado, o Resend só permite `from: onboarding@resend.dev` enviando para o e-mail da própria conta Resend. Para a demonstração, cadastrar esse e-mail num usuário de teste.

## 8. Configuração

`appsettings.json` (vai para o Git, **sem segredos**):
```json
{
  "ConnectionStrings": { "Default": "" },
  "Resend": { "ApiKey": "", "From": "LaboratHora <onboarding@resend.dev>" },
  "SeedAdmin": { "Nome": "Administrador", "Email": "admin@labagenda.local", "Senha": "" }
}
```
Segredos em desenvolvimento via **user-secrets** (`ConnectionStrings:Default`, `Resend:ApiKey`, `SeedAdmin:Senha`). Em produção, via variáveis de ambiente. Se `Resend:ApiKey` estiver vazio, o app deve subir normalmente e apenas logar que o e-mail não foi enviado.

## 9. Ordem de implementação sugerida

1. `dotnet new mvc`, pacotes, `docker-compose.yml`, connection string.
2. Models, enums, `AppDbContext` (índices únicos, Restrict, tamanhos), migration `Inicial`.
3. Seed do admin e `Database.Migrate()` no startup.
4. Cookie auth e `AccountController` (login/logout/acesso negado). Layout com navbar condicional.
5. CRUD de Laboratórios.
6. CRUD de Usuários (com hash).
7. `IEmailService` / `ResendEmailService`.
8. `AgendamentoService` e `AgendamentosController` (criar, listar com filtros, cancelar).
9. Ajustes de UX: validação client-side (`_ValidationScriptsPartial`), mensagens TempData, responsividade.
10. README.

## 10. Critérios de aceite

- [ ] `docker compose up -d`, configurar os user-secrets e rodar `dotnet run`: o banco é criado e o admin seed consegue logar.
- [ ] As senhas no banco são hashes (nunca texto puro).
- [ ] Professor que acessa `/Usuarios` vai para Acesso Negado; usuário deslogado vai para o Login.
- [ ] Admin cria, edita e exclui usuários e laboratórios. E-mail ou matrícula duplicados mostram erro de validação, e não exceção.
- [ ] Agendamento com horário sobreposto no mesmo lab é recusado com mensagem clara; horários encostados (10:00–11:00 e 11:00–12:00) são permitidos.
- [ ] Criar agendamento envia e-mail de confirmação; cancelar exige justificativa e envia e-mail de cancelamento.
- [ ] Professor não consegue cancelar agendamento de outro professor, nem forjando o POST.
- [ ] Sem chave do Resend, o sistema continua funcionando e mostra o aviso.
- [ ] Layout utilizável em celular (navbar colapsa, tabelas com `table-responsive`).
- [ ] O projeto compila sem warnings relevantes e não tem código morto do template (remover a página Privacy se não for usada).

## 11. Entregável: README.md

Pré-requisitos, como subir o Postgres, comandos de user-secrets, como rodar, credenciais do admin seed, observação sobre o Resend, e um resumo de **onde cada requisito da prova está implementado** (requisito → arquivo). Esse resumo ajuda o aluno a apresentar ao professor.
