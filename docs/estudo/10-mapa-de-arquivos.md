# 10 — Mapa de arquivos e dependências

Este é o mapa para navegar no projeto sem se perder. Ele responde três perguntas: **onde está cada coisa**, **quem chama quem** e **o que abrir quando o professor pedir X**.

## O que você deve saber ao final

- A responsabilidade de cada pasta e arquivo de `LaboratHora.Web/`.
- As 1–3 linhas-chave de cada arquivo relevante.
- O fluxo de dependência Controller → Service → DbContext → Postgres e Service → `IEmailService` → Resend.
- Uma ordem de leitura para estudar o projeto do zero.
- A correspondência requisito → arquivo → documento de estudo.
- Para onde ir quando alguém pedir para abrir uma funcionalidade específica.

---

## 1. Árvore comentada de `LaboratHora.Web/`

```text
LaboratHora.Web/
├── Controllers/                 # entrada HTTP; autorização e orquestração
│   ├── AccountController.cs     # login, logout, acesso negado (104 linhas)
│   ├── AgendamentosController.cs# lista/filtra, cria, cancela (225 linhas)
│   ├── HomeController.cs        # landing ou redirect; página de erro (24)
│   ├── LaboratoriosController.cs# CRUD de laboratórios (203)
│   └── UsuariosController.cs    # CRUD de usuários, só Admin (295)
├── Data/                        # acesso a dados e inicialização
│   ├── AppDbContext.cs          # DbSets, índices únicos, FKs Restrict
│   ├── DbUpdateExceptionExtensions.cs # traduz SQLSTATE 23505/23503
│   └── SeedData.cs              # migrations + Admin inicial
├── Models/                      # entidades e enums do domínio
│   ├── Agendamento.cs
│   ├── ErrorViewModel.cs        # RequestId para a página de erro
│   ├── Laboratorio.cs
│   ├── Papel.cs                 # Admin = 1, Professor = 2
│   ├── StatusAgendamento.cs     # Confirmado = 1, Cancelado = 2
│   └── Usuario.cs
├── Services/                    # regra de negócio e integração externa
│   ├── AgendamentoService.cs    # conflito, cancelamento, templates
│   ├── IEmailService.cs         # contrato de envio
│   └── ResendEmailService.cs    # POST para a API do Resend
├── ViewModels/                  # formulários (não são entidades)
│   ├── AgendamentoFormVM.cs
│   ├── CancelamentoVM.cs
│   ├── LoginVM.cs
│   └── UsuarioFormVM.cs
├── Views/                       # Razor
│   ├── _ViewImports.cshtml      # @using e Tag Helpers
│   ├── _ViewStart.cshtml        # layout padrão
│   ├── Account/                 # Login, AcessoNegado
│   ├── Agendamentos/            # Index, Create, Cancelar
│   ├── Home/                    # Index (Privacy removida)
│   ├── Laboratorios/            # Index, Details, Create, Edit, Delete
│   ├── Shared/                  # _Layout, Error, _ValidationScriptsPartial
│   └── Usuarios/                # Index, Create, Edit, Delete
├── Migrations/
│   ├── 20261204231458_Inicial.cs        # schema real
│   ├── 20261204231458_Inicial.Designer.cs
│   └── AppDbContextModelSnapshot.cs
├── wwwroot/
│   ├── css/site.css             # estilos locais
│   ├── js/site.js
│   └── lib/                     # Bootstrap, jQuery, validação (não detalhado)
├── Properties/launchSettings.json # perfis e portas locais
├── Program.cs                   # DI, cookie, pipeline, seed (47)
├── appsettings.json             # config sem segredos (21)
└── LaboratHora.Web.csproj         # net10.0 e pacotes (19)
```

Fora de `LaboratHora.Web/`: `docker-compose.yml` (Postgres 17 na porta 5433), `README.md`, `SPEC.md`, `.config/dotnet-tools.json` (manifesto do `dotnet-ef` usado por `dotnet tool restore`).

---

## 2. Linhas-chave por arquivo

| Arquivo | Linhas-chave | O que provam |
|---|---|---|
| `Program.cs` | `:10-14` DI de DbContext, e-mail e service; `:16-23` cookie; `:45` seed | composição da aplicação |
| `Data/AppDbContext.cs` | `:26-28` índices únicos; `:52-60` FK `Restrict` | integridade no banco |
| `Data/SeedData.cs` | `:18` `MigrateAsync`; `:20-31` Admin/erro de senha | banco pronto no startup |
| `Data/DbUpdateExceptionExtensions.cs` | `:9-19` 23505; `:22-23` 23503 | tradução de erro do Postgres |
| `Models/Agendamento.cs` | `:20-26` `DateOnly`/`TimeOnly`; `:32-36` status/justificativa | domínio do agendamento |
| `Models/Usuario.cs` | `:13-23` e-mail/matrícula/hash; `:25-26` papel | dados do usuário |
| `ViewModels/UsuarioFormVM.cs` | `:8` `Id?`; `:31-34` senha opcional | formulário sem `SenhaHash` |
| `ViewModels/AgendamentoFormVM.cs` | `:7-29` campos e validação | formulário de reserva |
| `ViewModels/CancelamentoVM.cs` | `:9-19` id, resumo, justificativa 5–300 | formulário de cancelamento |
| `Controllers/AccountController.cs` | `:48-62` login genérico; `:70-81` claims | autenticação |
| `Controllers/UsuariosController.cs` | `:64-99` duplicidade/23505; `:237-245` releitura de papel | CRUD seguro |
| `Controllers/LaboratoriosController.cs` | `:58-59` `[Bind]`; `:181-197` vínculo/23503 | CRUD com overposting protegido |
| `Controllers/AgendamentosController.cs` | `:30-42` filtros; `:90-94` dono pelo claim; `:160-163` `Forbid` | fluxo de reserva |
| `Services/AgendamentoService.cs` | `:42-63` conflito; `:65-79` salvar antes; `:111-128` cancelar | regra de negócio |
| `Services/ResendEmailService.cs` | `:26-34` chave; `:38-54` request/erro | integração de e-mail |
| `Views/Shared/_Layout.cshtml` | `:23-57` navbar; `:63-83` alertas | UX comum |
| `Views/Agendamentos/Index.cshtml` | `:62-84` permissão, badge, botão | lista de reservas |
| `Views/Usuarios/Edit.cshtml` | `:38-43` senha em branco mantém | edição de usuário |
| `Migrations/20261204231458_Inicial.cs` | `:90-106` índices únicos; `:66-77` FKs | schema aplicado |
| `appsettings.json` | `:5-8` Resend; `:9-13` SeedAdmin | config sem segredo |
| `LaboratHora.Web.csproj` | `:4` `net10.0`; `:11-16` pacotes | stack |
| `docker-compose.yml` | `:3-10` Postgres/porta 5433 | infra local |

---

## 3. Mapa de dependências

```mermaid
flowchart TD
    B["Navegador"] --> C["Controller (MVC)"]
    C --> V["View Razor"]
    C --> S["AgendamentoService"]
    C --> D["AppDbContext"]
    S --> D
    S --> E["IEmailService"]
    E --> R["ResendEmailService"]
    R --> API["api.resend.com"]
    D --> PG["PostgreSQL"]
    P["Program.cs (DI)"] -.-> C
    P -.-> S
    P -.-> E
    SD["SeedData"] --> D
```

| Caminho | Exemplo concreto |
|---|---|
| Controller → View | `AgendamentosController.Index` devolve `View(agendamentos)` consumida por `Views/Agendamentos/Index.cshtml` |
| Controller → Service | `Create` POST chama `_agendamentoService.CriarAsync` (`AgendamentosController.cs:101`) |
| Controller → DbContext | `UsuariosController` usa `AnyAsync`/`FindAsync` direto, sem service (CRUD sem regra) |
| Service → DbContext | `AgendamentoService` consulta e salva (`:42-68`, `:101-123`) |
| Service → IEmailService | `EnviarEmailAsync` (`:131-144`) |
| ResendEmailService → API | `POST https://api.resend.com/emails` (`:8`, `:38-48`) |
| SeedData → DbContext | `MigrateAsync` + insert do Admin (`:18-43`) |

**Por que só `AgendamentoService`?** Porque é a única regra que não cabe em CRUD. Usuários e laboratórios têm validação e integridade, mas não orquestram duas fontes (banco + e-mail) nem cálculo de sobreposição. Criar `UsuarioService`/`LaboratorioService` seria repasse de `DbContext`, proibido no `SPEC.md` §0.

---

## 4. Ordem de leitura recomendada

| Etapa | Leia | Entenda |
|---|---|---|
| 1 | `README.md` + `SPEC.md` | o que o sistema faz e o que foi exigido |
| 2 | `Program.cs` + `appsettings.json` + `csproj` | como a app é montada e configurada |
| 3 | `Models/` + `Data/AppDbContext.cs` | o domínio e o schema |
| 4 | `Migrations/...Inicial.cs` | como o modelo virou tabelas |
| 5 | `Data/SeedData.cs` + `AccountController.cs` | como o primeiro Admin nasce e como o login funciona |
| 6 | `Views/Shared/_Layout.cshtml` + `Views/Account/` | a casca visual e o acesso |
| 7 | `LaboratoriosController.cs` + `UsuariosController.cs` | CRUD, validação e integridade |
| 8 | `Services/AgendamentoService.cs` | a regra central |
| 9 | `AgendamentosController.cs` + views de agendamento | como a regra vira tela |
| 10 | `ResendEmailService.cs` | o efeito externo e suas falhas |

Se o tempo for curto: 2 → 3 → 8 → 9. É o caminho que explica o sistema em 20 minutos.

---

## 5. Requisito → arquivo → documento

| Requisito (SPEC) | Arquivo principal | Documento |
|---|---|---|
| .NET 10 + MVC + Bootstrap | `LaboratHora.Web.csproj`, `Views/Shared/_Layout.cshtml` | [01](01-visao-geral-e-arquitetura.md), [08](08-ui-ux-e-fluxos.md) |
| Modelo e migrations | `Models/`, `Data/AppDbContext.cs`, `Migrations/` | [03](03-modelo-de-dados-e-ef-core.md) |
| Login/logout/acesso negado | `Controllers/AccountController.cs`, `Views/Account/` | [04](04-autenticacao-e-autorizacao.md) |
| Claims e cookie | `Program.cs:16-23`, `AccountController.cs:70-81` | [04](04-autenticacao-e-autorizacao.md) |
| CRUD de usuários | `UsuariosController.cs`, `Views/Usuarios/` | [05](05-cruds-e-integridade.md) |
| CRUD de laboratórios | `LaboratoriosController.cs`, `Views/Laboratorios/` | [05](05-cruds-e-integridade.md) |
| Duplicidade sem 500 | `AppDbContext.cs:26-38`, `DbUpdateExceptionExtensions.cs` | [05](05-cruds-e-integridade.md) |
| Exclusão bloqueada | `AppDbContext.cs:52-60`, controllers | [05](05-cruds-e-integridade.md) |
| Conflito de horário | `AgendamentoService.cs:42-63` | [06](06-agendamentos-conflito-e-cancelamento.md) |
| Cancelamento e acesso negado | `AgendamentoService.cs:82-128`, `AgendamentosController.cs:119-203` | [06](06-agendamentos-conflito-e-cancelamento.md) |
| Filtros e badges | `AgendamentosController.cs:30-63`, `Views/Agendamentos/Index.cshtml` | [06](06-agendamentos-conflito-e-cancelamento.md), [08](08-ui-ux-e-fluxos.md) |
| E-mail Resend | `ResendEmailService.cs`, `AgendamentoService.cs:131-190` | [07](07-email-resend-e-falhas.md) |
| Falha de e-mail não desfaz | `AgendamentoService.cs:131-144`, `TempData["Aviso"]` | [07](07-email-resend-e-falhas.md) |
| Seed do Admin | `Data/SeedData.cs` | [03](03-modelo-de-dados-e-ef-core.md), [04](04-autenticacao-e-autorizacao.md) |
| Navbar, alertas, responsividade | `_Layout.cshtml`, views com `table-responsive` | [08](08-ui-ux-e-fluxos.md) |

---

## 6. “Se o professor pedir para abrir X, vá em Y”

| Pedido | Abra | Diga em uma frase |
|---|---|---|
| “Onde começa a aplicação?” | `Program.cs` | “DI, cookie, pipeline e seed, nessa ordem.” |
| “Onde está o banco?” | `Data/AppDbContext.cs` | “Índices únicos e FKs Restrict; o schema real está na migration.” |
| “Como o login funciona?” | `Controllers/AccountController.cs:37-89` | “Busca por e-mail minúsculo, verifica o hash e grava quatro claims.” |
| “Como impede usuário duplicado?” | `UsuariosController.cs:64-99` + `DbUpdateExceptionExtensions.cs` | “Checagem amigável e índice único como garantia final.” |
| “Como impede excluir com histórico?” | `LaboratoriosController.cs:181-197` | “`AnyAsync` + FK Restrict, com `23503` tratado.” |
| “Onde está a regra de conflito?” | `Services/AgendamentoService.cs:42-63` | “Sobreposição estrita, só Confirmado.” |
| “Como cancela?” | `AgendamentoService.cs:82-128` | “Justificativa ≥5, dono/Admin, marca Cancelado, não apaga.” |
| “Como o e-mail é enviado?” | `Services/ResendEmailService.cs` | “POST HTTP com Bearer; chave vazia lança e vira aviso.” |
| “O que acontece se o e-mail falhar?” | `AgendamentoService.cs:131-144` | “Loga, marca `EmailFalhou` e mantém o registro.” |
| “Como o menu sabe o papel?” | `Views/Shared/_Layout.cshtml:23-37` | “`User.IsInRole("Admin")`; a proteção real está no controller.” |
| “Como o formulário valida?” | `_ValidationScriptsPartial.cshtml` + um VM | “Data Annotations no servidor e jQuery no cliente.” |
| “Onde está a migration?” | `Migrations/20261204231458_Inicial.cs` | “Cria as três tabelas, índices e FKs.” |
| “Como rodar?” | `README.md` §1–3 | “Compose, user-secrets e `dotnet run`.” |

---

## Resumo em 5 pontos

1. `Controllers` orquestram HTTP; `Services` guardam a regra; `Data` fala com o Postgres; `Models`/`ViewModels` separam domínio de formulário.
2. Só `AgendamentoService` existe porque só o agendamento tem regra que cruza banco e e-mail.
3. O fluxo é Controller → Service → DbContext → Postgres e Service → `IEmailService` → Resend; `Program.cs` amarra tudo por DI.
4. A leitura ideal é `Program` → modelos/DbContext → migration → seed/login → CRUDs → service → e-mail.
5. A tabela requisito → arquivo → documento permite responder qualquer “onde está?” em segundos.

## Arquivos para abrir

- `LaboratHora.Web/Program.cs` — composição.
- `LaboratHora.Web/Data/AppDbContext.cs` — schema.
- `LaboratHora.Web/Services/AgendamentoService.cs` — regra.
- `LaboratHora.Web/Controllers/AgendamentosController.cs` — fluxo.
- `README.md` — comandos e mapa requisito → arquivo.
- [Índice do estudo](README.md), [`05`](05-cruds-e-integridade.md), [`06`](06-agendamentos-conflito-e-cancelamento.md), [`07`](07-email-resend-e-falhas.md), [`08`](08-ui-ux-e-fluxos.md), [`09`](09-guia-de-apresentacao.md).
