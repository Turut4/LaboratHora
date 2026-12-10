# Estudo do LaboratHora — índice e guia

Para a banca, abra a [apresentação ao professor](11-apresentacao-ao-professor.md), com a fala, a sequência da demonstração e os pontos do código para mostrar.

## O que você deve saber ao final

- O que esta documentação cobre e para quem ela foi escrita.
- Uma visão mental do sistema em uma página.
- Qual documento ler para cada dúvida (arquitetura, dados, login, CRUD, agendamentos, e-mail, UI, apresentação, mapa de arquivos).
- Duas trilhas de estudo: uma de 1 hora, para revisar antes de apresentar, e uma de 1 dia, para dominar o projeto.
- O vocabulário mínimo para acompanhar a apresentação sem travar em siglas.

## Objetivo e público

Esta pasta reúne documentação de estudo do **LaboratHora**, um sistema ASP.NET Core MVC de agendamento de laboratórios acadêmicos. O objetivo não é substituir o código, e sim explicar **por que** cada peça existe, **como** ela funciona, **qual alternativa foi descartada** e **qual trade-off** foi aceito.

O público é o autor do projeto, que precisa:

1. entender o próprio código antes da entrega;
2. defender escolhas técnicas diante do professor;
3. demonstrar o sistema com segurança, incluindo as limitações conhecidas.

Cada documento é independente, mas a numeração sugere uma ordem. Todos os fatos foram conferidos no código do repositório; quando algo é limitação, está marcado como **Limitação atual**, com a seção **Como seria em produção**.

## Como estudar

### Caminho “1 hora” (revisão antes de apresentar)

| Tempo | Leitura | Foco |
|---|---|---|
| 15 min | [01 — Visão geral e arquitetura](01-visao-geral-e-arquitetura.md) | Fluxo da requisição e por que um monólito MVC |
| 15 min | [04 — Autenticação e autorização](04-autenticacao-e-autorizacao.md) | Login, claims e matriz de permissões |
| 15 min | [06 — Agendamentos, conflito e cancelamento](06-agendamentos-conflito-e-cancelamento.md) | Regra central do sistema |
| 15 min | [09 — Guia de apresentação](09-guia-de-apresentacao.md) | Roteiro de demonstração e perguntas prováveis |

### Caminho “1 dia” (domínio completo)

1. **Manhã:** 01 (arquitetura) → 02 (ferramentas) → 03 (dados e EF Core).
2. **Almoço:** 04 (autenticação) → 05 (CRUDs e integridade).
3. **Tarde:** 06 (agendamentos) → 07 (e-mail) → 08 (UI/UX).
4. **Fechamento:** 10 (mapa de arquivos) → 09 (apresentação), abrindo o código lado a lado.

Se o tempo for curto, leia 01 e 06 primeiro: eles explicam o núcleo do negócio. 02, 03, 05, 07 e 08 são aprofundamento.

## Mapa mental em uma página

```mermaid
flowchart TD
    U["Usuário no navegador"] --> L["Login por cookie<br/>AccountController"]
    L --> R["Autorização<br/>Authorize + Roles + dono"]
    R --> AG["Agendamentos<br/>AgendamentoService"]
    R --> CR["CRUDs<br/>Usuários e Laboratórios"]
    AG --> DB[("PostgreSQL<br/>EF Core + Npgsql")]
    CR --> DB
    AG --> EM["E-mail<br/>Resend via HttpClient"]
    DB --> V["Razor + Bootstrap<br/>telas e mensagens"]
    V --> U
```

Em uma frase: **o navegador autentica por cookie, o controller autoriza, o service aplica a regra de conflito/cancelamento, o EF Core persiste no PostgreSQL e o Razor devolve a tela; o e-mail é um efeito externo que não desfaz a operação.**

## Índice comentado

| # | Documento | Uma frase |
|---|---|---|
| 01 | [Visão geral e arquitetura](01-visao-geral-e-arquitetura.md) | Problema, atores, regras, pastas, ciclo da requisição e por que o projeto é um monólito MVC. |
| 02 | [Ferramentas e decisões](02-ferramentas-e-decisoes.md) | O papel de cada ferramenta e versão, com alternativa descartada e trade-off. |
| 03 | [Modelo de dados e EF Core](03-modelo-de-dados-e-ef-core.md) | Entidades, ER, `AppDbContext`, migration, seed e como o EF funciona na requisição. |
| 04 | [Autenticação e autorização](04-autenticacao-e-autorizacao.md) | Login, hash, claims, cookie, matriz de permissões e o que `Forbid()` devolve. |
| 05 | [CRUDs e integridade](05-cruds-e-integridade.md) | Como usuários e laboratórios são criados/editados/excluídos sem duplicar nem quebrar FKs. |
| 06 | [Agendamentos, conflito e cancelamento](06-agendamentos-conflito-e-cancelamento.md) | A regra de sobreposição, os horários encostados, a checagem de dono e o histórico preservado. |
| 07 | [E-mail, Resend e falhas](07-email-resend-e-falhas.md) | `IEmailService`, `HttpClient` tipado, templates e o que acontece quando o envio falha. |
| 08 | [UI, UX e fluxos](08-ui-ux-e-fluxos.md) | Navbar, Bootstrap, TempData, validação, responsividade e o caminho de cada tela. |
| 09 | [Guia de apresentação](09-guia-de-apresentacao.md) | Roteiro de demonstração, ordem de fala e respostas para perguntas prováveis. |
| 10 | [Mapa de arquivos](10-mapa-de-arquivos.md) | Onde está cada requisito, arquivo por arquivo, para navegar rápido no código. |
| 11 | [Apresentação ao professor](11-apresentacao-ao-professor.md) | Fala em primeira pessoa, demonstração, leitura do código e defesa das decisões. |

## Glossário curto

| Termo | O que é neste projeto |
|---|---|
| **MVC** | Padrão Model-View-Controller: URL → controller → action → view. |
| **Razor** | Sintaxe `.cshtml` que gera HTML no servidor com C#. |
| **Cookie auth** | Autenticação em que o servidor emite um cookie assinado com as claims. |
| **Claim** | Par nome/valor dentro da identidade (`NameIdentifier`, `Name`, `Email`, `Role`). |
| **EF Core** | ORM que mapeia classes para tabelas e traduz LINQ para SQL. |
| **DbContext** | Sessão com o banco: DbSets, tracking e `SaveChanges`. É também a Unit of Work. |
| **Migration** | Arquivo C# que aplica/desfaz uma mudança de schema, versionado no Git. |
| **Seed** | Criação automática do admin inicial no startup, de forma idempotente. |
| **DI** | Injeção de dependência: o framework entrega `AppDbContext`, services e configuração pelo construtor. |
| **TempData** | Armazenamento de curta duração que sobrevive a um redirect; usado para alertas. |
| **Antiforgery** | Token que prova que um POST veio do formulário do próprio site (proteção CSRF). |
| **ViewModel** | Classe que modela o formulário/tela, separada da entidade persistida. |
| **DTO** | Objeto de transporte de dados; aqui o papel é feito pelos ViewModels e pelo record `Resultado`. |
| **FK** | Foreign key: coluna que referencia a PK de outra tabela (`UsuarioId`, `LaboratorioId`). |
| **Índice único** | Restrição do banco que impede valores repetidos (`Email`, `Matricula`, `Numero`). |
| **Status** | `StatusAgendamento.Confirmado` ou `Cancelado`; cancelar não apaga o registro. |

## Onde está cada requisito da prova

| Requisito | Documento | Arquivo principal |
|---|---|---|
| Login, logout e acesso negado | [04](04-autenticacao-e-autorizacao.md) | `LaboratHora.Web/Controllers/AccountController.cs` |
| Cookie, claims e expiração | [04](04-autenticacao-e-autorizacao.md) | `LaboratHora.Web/Program.cs:16-23`; `AccountController.cs:70-81` |
| Hash de senha | [04](04-autenticacao-e-autorizacao.md) | `AccountController.cs:57`; `UsuariosController.cs:86`; `SeedData.cs:40` |
| CRUD de usuários (Admin) | [05](05-cruds-e-integridade.md) | `LaboratHora.Web/Controllers/UsuariosController.cs` |
| CRUD de laboratórios | [05](05-cruds-e-integridade.md) | `LaboratHora.Web/Controllers/LaboratoriosController.cs` |
| Duplicidade vira erro de validação | [05](05-cruds-e-integridade.md) | `UsuariosController.cs:64-99`; `LaboratoriosController.cs:66-87` |
| Exclusão bloqueada por vínculo | [05](05-cruds-e-integridade.md) | `UsuariosController.cs:247-264`; `LaboratoriosController.cs:181-198` |
| Criação de agendamento | [06](06-agendamentos-conflito-e-cancelamento.md) | `AgendamentosController.cs:65-117`; `AgendamentoService.cs:30-80` |
| Conflito de horário | [06](06-agendamentos-conflito-e-cancelamento.md) | `AgendamentoService.cs:42-63` |
| Horários encostados permitidos | [06](06-agendamentos-conflito-e-cancelamento.md) | comparação estrita em `AgendamentoService.cs:47-48` |
| Cancelamento com justificativa | [06](06-agendamentos-conflito-e-cancelamento.md) | `AgendamentoService.cs:82-129`; `AgendamentosController.cs:119-203` |
| Professor não cancela de outro | [04](04-autenticacao-e-autorizacao.md) / [06](06-agendamentos-conflito-e-cancelamento.md) | `AgendamentosController.cs:208-209`; `AgendamentoService.cs:111-114` |
| E-mail de confirmação/cancelamento | [07](07-email-resend-e-falhas.md) | `Services/ResendEmailService.cs`; `AgendamentoService.cs:146-190` |
| Falha de e-mail não desfaz | [07](07-email-resend-e-falhas.md) | `AgendamentoService.cs:131-144`; `AgendamentosController.cs:112-114` |
| Seed do admin | [03](03-modelo-de-dados-e-ef-core.md) / [04](04-autenticacao-e-autorizacao.md) | `LaboratHora.Web/Data/SeedData.cs` |
| Banco, migration e FKs Restrict | [03](03-modelo-de-dados-e-ef-core.md) | `Data/AppDbContext.cs`; `Migrations/20261204231458_Inicial.cs` |
| Layout, alertas e responsividade | [08](08-ui-ux-e-fluxos.md) | `Views/Shared/_Layout.cshtml`; views com `table-responsive` |

## Convenções desta documentação

- Citações seguem o formato `LaboratHora.Web/Services/AgendamentoService.cs:42-68`; as linhas foram conferidas no código.
- **Limitação atual** descreve o que o projeto não faz hoje; **Como seria em produção** indica o caminho, sem transformar o texto em lista de defeitos.
- Os identificadores de código permanecem em português e com a grafia original.
- Diagramas usam Mermaid e podem ser lidos no GitHub, no VS Code ou em qualquer renderizador compatível.

## Resumo em 5 pontos

1. A documentação explica o “por quê” e o trade-off de cada escolha, não só o “o que faz”.
2. A ordem recomendada é 01 → 04 → 06 para revisão rápida, ou 01 → 10 para domínio completo.
3. O mapa mental cabe em uma frase: cookie autentica, controller autoriza, service decide, EF persiste, Razor apresenta, Resend avisa.
4. O glossário cobre o vocabulário mínimo (MVC, claim, DbContext, migration, seed, DI, TempData, antiforgery).
5. A tabela de requisitos liga cada item da prova ao documento e ao arquivo correspondente.

## Arquivos para abrir

- `docs/estudo/01-visao-geral-e-arquitetura.md`
- `docs/estudo/09-guia-de-apresentacao.md`
- `docs/estudo/10-mapa-de-arquivos.md`
- `README.md` (visão externa do projeto)
- `SPEC.md` (requisitos originais)
