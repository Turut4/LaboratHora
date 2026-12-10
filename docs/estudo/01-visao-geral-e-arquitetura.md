# 01 — Visão geral e arquitetura

## O que você deve saber ao final

- Qual problema o LaboratHora resolve e quem são os atores do sistema.
- Quais regras de negócio existem e onde cada uma mora no código.
- Como uma requisição atravessa `Program.cs`, middleware, controller, service, EF Core, PostgreSQL e Razor.
- Por que o projeto é um monólito MVC de um único projeto, e o que foi deliberadamente deixado de fora.
- Como defender essa simplicidade com argumentos técnicos (coesão, YAGNI, menor superfície), sem soar como “código de prova”.

## 1. Problema de negócio

Laboratórios acadêmicos são um recurso escasso: várias pessoas querem o mesmo espaço, no mesmo horário, e a reserva costuma ser combinada por e-mail, planilha ou quadro na parede. O LaboratHora centraliza isso em uma aplicação web com três garantias centrais:

1. **Não permitir duas reservas confirmadas sobrepostas no mesmo laboratório.**
2. **Registrar quem reservou, para quê e quando**, sem apagar histórico ao cancelar.
3. **Avisar por e-mail** a confirmação e o cancelamento.

O sistema é deliberadamente pequeno: cadastro de usuários e laboratórios, criação/listagem/cancelamento de agendamentos e autenticação. Não há cadastro público — o Admin cria as contas.

### Atores

| Ator | Como entra | O que pode fazer |
|---|---|---|
| **Admin** | Login com e-mail/senha criados pelo seed | Tudo do Professor + CRUD de usuários e laboratórios + cancelar qualquer agendamento + agendar em nome de outro usuário |
| **Professor** | Login com conta criada pelo Admin | Ver laboratórios e agendamentos, criar agendamento em nome próprio, cancelar os próprios |
| **Anônimo** | Sem cookie | Apenas login e página inicial |

### Casos de uso e rotas

| Caso de uso | Rota | Evidência |
|---|---|---|
| Entrar | `GET/POST /Account/Login` | `LaboratHora.Web/Controllers/AccountController.cs:25-89` |
| Sair | `POST /Account/Logout` | `LaboratHora.Web/Controllers/AccountController.cs:91-97` |
| Ver acesso negado | `GET /Account/AcessoNegado` | `LaboratHora.Web/Controllers/AccountController.cs:99-103` |
| Listar/criar/editar/excluir usuários (Admin) | `/Usuarios/*` | `LaboratHora.Web/Controllers/UsuariosController.cs:13-295` |
| Listar/ver laboratórios; CRUD só Admin | `/Laboratorios/*` | `LaboratHora.Web/Controllers/LaboratoriosController.cs:9-203` |
| Listar agendamentos com filtros | `/Agendamentos?data=&laboratorioId=` | `LaboratHora.Web/Controllers/AgendamentosController.cs:30-63` |
| Criar agendamento | `GET/POST /Agendamentos/Create` | `LaboratHora.Web/Controllers/AgendamentosController.cs:65-117` |
| Cancelar agendamento | `GET/POST /Agendamentos/Cancelar/{id}` | `LaboratHora.Web/Controllers/AgendamentosController.cs:119-203` |
| Home redireciona logado para agendamentos | `/` | `LaboratHora.Web/Controllers/HomeController.cs:9-17` |

### Regras principais e onde ficam

| # | Regra | Onde |
|---|---|---|
| R1 | `HoraFim` deve ser maior que `HoraInicio` | `LaboratHora.Web/Services/AgendamentoService.cs:32-35` |
| R2 | O início não pode estar no passado | `LaboratHora.Web/Services/AgendamentoService.cs:37-40` |
| R3 | Sem sobreposição com outro agendamento **Confirmado** no mesmo laboratório/data | `LaboratHora.Web/Services/AgendamentoService.cs:42-63` |
| R4 | Só o dono ou um Admin cancela; justificativa entre 5 e 300 caracteres; não cancela duas vezes | `LaboratHora.Web/Services/AgendamentoService.cs:89-119` |
| R5 | Falha de e-mail não desfaz a operação; vira log + aviso | `LaboratHora.Web/Services/AgendamentoService.cs:131-144` |
| R6 | Excluir usuário/laboratório com agendamentos é bloqueado | `LaboratHora.Web/Controllers/UsuariosController.cs:247-264`; `LaboratHora.Web/Controllers/LaboratoriosController.cs:181-198` |

A sobreposição usa a comparação estrita `novo.HoraInicio < existente.HoraFim && novo.HoraFim > existente.HoraInicio`. Por isso `10:00–11:00` e `11:00–12:00` convivem: no instante 11:00 uma reserva termina e a outra começa, sem intervalo comum. Já `10:30–11:30` conflita com a primeira.

## 2. Estrutura de pastas e responsabilidades

```
LaboratHora.Web/
├── Controllers/      ← HTTP: rotas, autorização, validação de entrada, TempData
├── Models/           ← entidades e enums do domínio
├── ViewModels/       ← formas de entrada/saída das telas (não são entidades)
├── Data/             ← AppDbContext, seed e helper de erros do PostgreSQL
├── Services/         ← regra de negócio (AgendamentoService) e e-mail (Resend)
├── Views/            ← Razor + Bootstrap
├── Migrations/       ← histórico versionado do schema
├── wwwroot/          ← CSS/JS/imagens estáticas (Bootstrap, jQuery)
├── Program.cs        ← composition root: DI, auth, pipeline, seed
└── appsettings.json  ← configuração sem segredos
```

| Pasta | Responsabilidade | O que **não** faz |
|---|---|---|
| `Controllers/` | Traduz HTTP para chamadas de aplicação; decide status/redirect; esconde botões | Não contém a regra de conflito; não monta SQL |
| `Models/` | Representa o domínio e as restrições de dados | Não conhece HTTP nem Razor |
| `ViewModels/` | Modela o formulário (campos que o usuário pode enviar) | Não é persistido |
| `Data/` | Mapeia objetos para tabelas; aplica migrations; cria admin | Não decide regra de agendamento |
| `Services/` | Concentra a regra que envolve mais de uma etapa (checar conflito, salvar, e-mail) | Não devolve `IActionResult` |
| `Views/` | Apresenta dados e formulários; validação client-side | Não é a barreira de segurança |
| `Migrations/` | Registra cada alteração de schema em C# | Não é editada à mão |

## 3. Arquitetura em uma página

```mermaid
flowchart LR
    B["Navegador<br/>(HTML + Bootstrap)"] -->|"HTTP"| M["ASP.NET Core MVC<br/>middleware + roteamento"]
    M --> C["Controllers"]
    C --> V["ViewModels<br/>(entrada)"]
    C --> S["Services<br/>AgendamentoService"]
    C --> D["AppDbContext"]
    S --> D
    D --> E["EF Core + Npgsql"]
    E --> P[("PostgreSQL 17<br/>container")]
    S -->|"HTTPS"| R["Resend API"]
    C --> RZ["Razor .cshtml"]
    RZ -->|"HTML"| B
```

Duas saídas externas: o PostgreSQL (dados) e a API do Resend (e-mail). O e-mail é o único efeito colateral fora do banco; por isso ele é tratado como “melhor esforço” e nunca como parte da transação.

## 4. Ciclo de uma requisição

Exemplo: `POST /Agendamentos/Create` de um Professor.

```mermaid
sequenceDiagram
    participant N as "Navegador"
    participant M as "Middleware MVC"
    participant C as "AgendamentosController"
    participant S as "AgendamentoService"
    participant DB as "EF Core / PostgreSQL"
    participant R as "Resend"
    N->>M: "POST /Agendamentos/Create + cookie + token antiforgery"
    M->>M: "roteia, autentica e autoriza"
    M->>C: "model binding + validação"
    C->>S: "CriarAsync(agendamento)"
    S->>DB: "consulta conflito (SELECT)"
    DB-->>S: "nenhum conflito"
    S->>DB: "INSERT + SaveChanges"
    S->>R: "POST /emails"
    R-->>S: "200 ou erro"
    S-->>C: "Resultado(Sucesso, EmailFalhou)"
    C-->>N: "302 /Agendamentos + TempData"
```

Passo a passo, com a ordem dos fatos:

1. **Kestrel** recebe a conexão. O `Program.cs` monta o pipeline na ordem em que os middlewares são registrados.
2. **`UseRouting()`** (`LaboratHora.Web/Program.cs:33`) escolhe o endpoint pela rota padrão `{controller=Home}/{action=Index}/{id?}` (`Program.cs:40-43`).
3. **`UseAuthentication()`** (`Program.cs:35`) lê o cookie, valida a assinatura e monta o `ClaimsPrincipal` em `HttpContext.User`.
4. **`UseAuthorization()`** (`Program.cs:36`) avalia `[Authorize]`/`[Authorize(Roles="Admin")]` do controller/alvo. A ordem importa: autorização precisa do usuário já autenticado e do endpoint já selecionado.
5. **Model binding** converte o formulário em `AgendamentoFormVM`; **validação** aplica as data annotations. Formulários POST também passam pelo filtro antiforgery.
6. **Controller** (`AgendamentosController.Create`, linhas 74-117) valida o laboratório, monta a entidade com `UsuarioId` do cookie e chama o service.
7. **Service** (`AgendamentoService.CriarAsync`, linhas 30-80) aplica R1–R3, salva e tenta o e-mail.
8. **EF Core** traduz LINQ para SQL, executa no PostgreSQL e materializa objetos. O `AppDbContext` é **scoped**: um por requisição, descartado no fim.
9. **Razor** renderiza a view com o resultado; o `302` leva o navegador de volta ao `Index`, e o `TempData` exibe o alerta na próxima requisição (`Views/Shared/_Layout.cshtml:63-83`).

### Quem é criado por requisição (DI)

| Serviço | Registro | Vida | Evidência |
|---|---|---|---|
| `AppDbContext` | `AddDbContext` (padrão scoped) | 1 por requisição | `LaboratHora.Web/Program.cs:10-11` |
| `AgendamentoService` | `AddScoped` | 1 por requisição | `LaboratHora.Web/Program.cs:14` |
| `IEmailService` → `ResendEmailService` | `AddHttpClient` (tipado) | cliente HTTP gerenciado pelo factory | `LaboratHora.Web/Program.cs:13` |
| Controllers | ativados pelo MVC | 1 por requisição | injeção por construtor, ex. `AgendamentosController.cs:24-28` |

O seed roda **uma vez no startup**, fora de uma requisição; por isso ele abre um escopo próprio com `services.CreateScope()` (`LaboratHora.Web/Data/SeedData.cs:11-16`).

## 5. Decisões arquiteturais (e o que foi descartado)

| Decisão | Alternativa descartada | Por que esta | O que se perde |
|---|---|---|---|
| Um único projeto MVC | Clean Architecture / Domain+Application+Infra | Menos projetos, menos mapeamento, um `dotnet run`, fácil de explicar | Fronteiras não são impostas pelo compilador |
| `DbContext` direto | Repository + Unit of Work próprios | `DbContext` já é UoW e `DbSet` já é repositório | Menos “ponta” para trocar ORM (que não é requisito) |
| Services só onde há regra | Um service por entidade | Evita camadas que só repassam chamadas | Controllers de CRUD falam direto com EF |
| Actions + Razor | SPA + Web API + JWT | Um deploy, uma linguagem, SEO e formulários nativos | Menos interatividade sem recarregar |
| Cookie auth + claims | ASP.NET Identity completo | Claims bastam para 2 papéis; sem tabelas `AspNet*` | Sem lockout, reset, 2FA prontos |
| `PasswordHasher<T>` | BCrypt/Argon2 externos | Vem no shared framework, PBKDF2, menos dependências | Formato acoplado ao Identity |
| EF Core Code First | SQL manual / Dapper | Migrations versionadas, LINQ tipado, menos SQL repetido | Menos controle fino de SQL e planos |
| Um `AgendamentoService` | CQRS/MediatR | A regra real é uma só; um arquivo legível | Sem barramento de mensagens (não há necessidade) |

### Por que não Clean Architecture

Clean Architecture paga o preço de camadas e mapeamentos para permitir trocar banco/UI sem tocar no domínio. Aqui não há esse requisito: o enunciado fixa PostgreSQL, MVC e um único deploy. Criar `Domain`, `Application`, `Infrastructure` e dezenas de interfaces produziria mais arquivos do que regra — e o critério da prova é justamente “o aluno precisa explicar cada arquivo”.

### Por que não Repository/Unit of Work

O `AppDbContext` já implementa o padrão Unit of Work: rastreia mudanças e confirma tudo em `SaveChangesAsync`. `DbSet<Usuario>` já se comporta como repositório. Um `IUsuarioRepository` com `Listar/Obter/Salvar` apenas embrulharia o `DbSet`, sem segundo consumidor nem segunda implementação. O custo seria real (mais interfaces, mais injeção, consultas menos expressivas) e o ganho, hipotético.

### Por que não CQRS, MediatR ou AutoMapper

- **CQRS/MediatR** faz sentido quando leitura e escrita têm modelos e escalas diferentes. Aqui ambas usam as mesmas três tabelas.
- **AutoMapper** resolve mapeamentos grandes e repetitivos. Os mapeamentos são poucos e explícitos (`UsuarioFormVM` → `Usuario`, `AgendamentoFormVM` → `Agendamento`), e escrevê-los à mão deixa a intenção visível.

### Por que não SPA/API/JWT

Uma SPA exigiria um segundo projeto (ou build de front-end), CORS, endpoints JSON, tratamento de token no cliente e uma camada de autorização adicional. O MVC entrega formulários, validação e navegação prontos. Cookie + antiforgery resolve o caso de uma aplicação web tradicional com muito menos superfície.

## 6. A separação que existe de fato

| Responsabilidade | Onde está | Exemplo |
|---|---|---|
| Traduzir HTTP e decidir resposta | Controllers | `AgendamentosController.cs:101-116` converte `Resultado` em `ModelState`/`TempData`/redirect |
| Validar formato de entrada | ViewModels | `AgendamentoFormVM.cs:7-29` |
| Regra de negócio | `AgendamentoService` | conflito, passado, autorização de cancelamento |
| Persistência e mapeamento | `AppDbContext` + EF | índices únicos e FKs em `AppDbContext.cs:20-61` |
| Apresentação | Razor | `Views/Agendamentos/Index.cshtml:60-87` |

Nuance importante: **nem todo CRUD passa por service**. `LaboratoriosController` e `UsuariosController` usam `AppDbContext` diretamente porque não há regra além de “validar duplicidade e salvar”. Criar `LaboratorioService` só para repassar chamadas seria exatamente o “service de mentira” que o `SPEC.md` §0 proíbe. A regra existe onde ela é necessária.

## 7. Como defender a simplicidade

Argumentos que funcionam numa apresentação:

1. **Coesão por caso de uso, não por camada.** Quem quer entender “criar agendamento” lê um controller curto e um service. Não precisa pular por cinco projetos.
2. **YAGNI com evidência.** Cada abstração descartada tem um motivo verificável: não há segundo banco, não há segundo cliente, não há fila. Abstrair agora seria especulação.
3. **Menor superfície.** Menos projetos = menos configuração, menos pontos de falha, menos tempo de build, menos lugares para esquecer uma regra de autorização.
4. **Legibilidade é requisito.** O sistema será apresentado e defendido; um código que o autor explica linha a linha vale mais que um padrão que ele não sabe justificar.
5. **Os limites são conhecidos.** O documento 03 e o 04 registram o que falta (constraint de exclusão, revogação de cookie). Simplicidade não é ignorância: é escolha consciente.

Também vale reconhecer o custo: não há testes automatizados e as regras estão concentradas em um service que pode crescer. A mitigação é manter a regra única e o service testável por injeção — não antecipar uma arquitetura inteira.

## 8. Limitações atuais

| Limitação | Efeito | Como seria em produção |
|---|---|---|
| Checagem de conflito seguida de `INSERT` sem constraint no banco | Duas requisições simultâneas podem passar pela checagem e criar sobreposição | Constraint de exclusão PostgreSQL (`btree_gist` + `tsrange`) ou transação serializável |
| `DateTime.Now`/`DateTime.Today` dependem do fuso do servidor | “Passado” e “hoje” variam com o fuso | `TimeProvider` injetável + fuso fixo da instituição + UTC no banco |
| Sem transação explícita entre checar e salvar | Atomicidade só por `SaveChanges` | Transação com nível de isolamento adequado |
| Sem concorrência otimista | Edições concorrentes “última vence” | Coluna de versão (`xmin`/`rowversion`) |

Detalhes em [03 — Modelo de dados e EF Core](03-modelo-de-dados-e-ef-core.md) e [04 — Autenticação e autorização](04-autenticacao-e-autorizacao.md).

## Resumo em 5 pontos

1. O LaboratHora resolve reserva de laboratório com três garantias: sem sobreposição confirmada, histórico preservado no cancelamento e aviso por e-mail.
2. Há dois papéis, **Admin** e **Professor**, e nenhum cadastro público.
3. A arquitetura é Browser → MVC → Service → EF Core/Npgsql → PostgreSQL, com o Resend como efeito externo.
4. A ordem do pipeline (`UseRouting` → `UseAuthentication` → `UseAuthorization`) é o que faz `[Authorize]` funcionar.
5. Um único projeto MVC foi escolhido por coesão, YAGNI e legibilidade; as alternativas foram descartadas por custo sem requisito correspondente.

## Arquivos para abrir

- `LaboratHora.Web/Program.cs`
- `LaboratHora.Web/Controllers/AgendamentosController.cs`
- `LaboratHora.Web/Services/AgendamentoService.cs`
- `LaboratHora.Web/Data/AppDbContext.cs`
- `LaboratHora.Web/Views/Shared/_Layout.cshtml`
- `SPEC.md` §0, §1, §2, §4 e §5
