# 02 — Ferramentas, versões e decisões

## O que você deve saber ao final

- O papel de cada ferramenta do stack e onde ela aparece no repositório.
- Por que as versões estão fixadas e por que .NET 10 em vez de .NET 8.
- Por que a infraestrutura usa Docker Compose, porta 5433, volume e healthcheck.
- Quais decisões de segurança e de e-mail foram tomadas e o que cada uma custa.
- Como o projeto é verificado, e por que não há uma suíte de testes elaborada.

## 1. Panorama do stack

| Ferramenta | Versão | Onde aparece |
|---|---|---|
| .NET | 10 (`net10.0`, LTS) | `LaboratHora.Web/LaboratHora.Web.csproj:4` |
| ASP.NET Core MVC | shared framework do .NET 10 | `LaboratHora.Web/Program.cs:8` |
| Razor | shared framework | `LaboratHora.Web/Views/**/*.cshtml` |
| Bootstrap | 5 (arquivos do template) | `LaboratHora.Web/Views/Shared/_Layout.cshtml:8` |
| EF Core | 10.0.15 | `LaboratHora.Web/LaboratHora.Web.csproj:11-15` |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | `LaboratHora.Web/LaboratHora.Web.csproj:16` |
| PostgreSQL | 17 | `docker-compose.yml:3` |
| Docker Compose | Compose Specification | `docker-compose.yml:1-20` |
| Cookie Authentication | shared framework | `LaboratHora.Web/Program.cs:16-23` |
| `PasswordHasher<Usuario>` | shared framework (PBKDF2) | `LaboratHora.Web/Controllers/AccountController.cs:18` |
| Resend | API HTTP v1 | `LaboratHora.Web/Services/ResendEmailService.cs:8` |
| dotnet-ef | 10.0.15 (ferramenta local) | `.config/dotnet-tools.json:5-11` |
| user-secrets | shared framework | `LaboratHora.Web/LaboratHora.Web.csproj:7` |
| Git | — | `.gitignore`; histórico do repositório |

A regra que guiou a lista: **usar o que já vem no framework ou no template, e só adicionar dependência quando ela substitui código que você teria de escrever**. O resultado são três pacotes NuGet e nenhum SDK de terceiro.

## 2. .NET 10 LTS

**O que é.** Plataforma de execução e SDK para C#/.NET, com lançamento a cada ano. Versões pares são LTS (suporte longo); ímpares são STS (suporte curto).

**Por que foi escolhida.** O `SPEC.md` §1 pede .NET 10 LTS e permite .NET 8 apenas se o ambiente não tiver o 10. O projeto foi criado com `-f net10.0` e o alvo está fixado em `LaboratHora.Web.csproj:4`.

**Por que não .NET 8.** O .NET 8 é LTS, mas seu suporte termina em novembro de 2026. Um projeto entregue em dezembro de 2026 nasceria a semanas de ficar sem correções de segurança. O .NET 10 é o LTS vigente e é o que o ambiente do projeto tem instalado.

**Trade-off.** Exige SDK 10 na máquina do professor/avaliador; não roda em ambientes que só têm .NET 8. Como o projeto é local e a entrega inclui os comandos, o risco é baixo.

## 3. ASP.NET Core MVC

**O que é.** Framework web com o padrão Model-View-Controller: a URL mapeia para uma classe `Controller`, uma action executa, e uma `View` Razor produz o HTML.

**Por que foi escolhida.** É o padrão do template `dotnet new mvc`, entrega roteamento, binding, validação, autorização e renderização no mesmo pacote. Para um CRUD com formulários e navegação por páginas, o ganho de uma SPA não se paga.

**Onde aparece.** `builder.Services.AddControllersWithViews()` em `Program.cs:8`; mapeamento de rota em `Program.cs:40-43`; controllers em `LaboratHora.Web/Controllers/`.

**Alternativas descartadas.**
- **Razor Pages**: mais simples por página, mas o enunciado pede MVC e a matriz de autorização fica mais natural em controllers.
- **Minimal API**: ótima para endpoints pequenos, porém exigiria escrever HTML/JS à mão.
- **Blazor**: traz componentização e estado no cliente, mas aumenta o vocabulário e o custo de explicação.

**Trade-off.** Cada interação relevante recarrega a página; não há atualização parcial sem JavaScript adicional. Para o volume e o escopo atuais, isso é aceitável.

## 4. Razor

**O que é.** Sintaxe `.cshtml` que mistura HTML com C# para gerar HTML no servidor.

**Por que foi escolhida.** Vem no template, tem tag helpers (`asp-for`, `asp-action`, `asp-validation-for`), integra validação client-side com `_ValidationScriptsPartial` e escapa HTML por padrão.

**Onde aparece.** `Views/Account/Login.cshtml:12-28` (formulário), `Views/Agendamentos/Index.cshtml:60-87` (tabela e badges), `Views/Shared/_Layout.cshtml:23-57` (navbar condicional).

**Alternativa descartada.** Templates client-side (React/Vue) ou geração manual de string. Ambos dariam mais trabalho e duplicariam a lógica de exibição.

**Trade-off.** Menos interatividade e mais idas ao servidor; em compensação, o HTML já sai pronto, acessível e indexável.

## 5. Bootstrap 5

**O que é.** Framework CSS com grid responsivo, navbar colapsável, cards, tabelas e alertas.

**Por que foi escolhido.** Já vem no template MVC; resolve responsividade e componentes sem build de front-end nem dependência de Node.

**Onde aparece.** `_Layout.cshtml:8` carrega `bootstrap.min.css`; a navbar usa `navbar-expand-sm` e `navbar-toggler` (`_Layout.cshtml:14-20`); as listas usam `table-responsive` (`Views/Agendamentos/Index.cshtml:46`); mensagens usam `alert` (`_Layout.cshtml:63-83`).

**Alternativa descartada.** Tailwind CSS exigiria pipeline de build e mais configuração; CSS próprio custaria tempo e provavelmente ficaria menos consistente.

**Trade-off.** A aparência é “Bootstrap padrão” e o CSS carregado é maior que o necessário. Em troca, a responsividade e os componentes vêm testados.

## 6. EF Core 10.0.15

**O que é.** ORM (Object-Relational Mapper): mapeia classes C# para tabelas e traduz LINQ para SQL. Inclui migrations para versionar o schema.

**Por que foi escolhido.** O `SPEC.md` §1 pede EF Core Code First. Ele elimina SQL repetitivo, dá consultas tipadas e gera a migration inicial a partir do modelo.

**Onde aparece.** `AddDbContext<AppDbContext>` em `Program.cs:10-11`; mapeamento em `Data/AppDbContext.cs:16-62`; consultas LINQ em `Services/AgendamentoService.cs:42-55`; migration em `Migrations/20261204231458_Inicial.cs`.

**Alternativa descartada.** Dapper ou ADO.NET puro dariam controle total do SQL, mas exigiriam escrever à mão todas as consultas e o schema, além de não gerarem migrations.

**Trade-off.** O SQL gerado nem sempre é o ideal e exige entender tradução de LINQ. Em contrapartida, o custo de mudança de schema e o risco de SQL inválido caem.

## 7. Npgsql 10.0.4

**O que é.** Provider do EF Core para PostgreSQL. Traduz tipos .NET (`DateOnly`, `TimeOnly`, enums) para tipos do PostgreSQL.

**Por que foi escolhido.** É o provider oficial para o banco exigido. A versão 10.0.4 acompanha a linha 10 do EF Core.

**Onde aparece.** `UseNpgsql(...)` em `Program.cs:11`; tipos gerados na migration: `date` e `time without time zone` (`Migrations/20261204231458_Inicial.cs:55-57`).

**Alternativa descartada.** SQL Server ou SQLite. SQLite simplificaria a execução, mas não é o banco pedido e tem diferenças de concorrência/tipos.

**Trade-off.** É preciso alinhar versões de EF Core e provider; misturar majors costuma quebrar em runtime.

## 8. PostgreSQL 17 e Docker Compose

**O que é.** PostgreSQL é o SGBD relacional; Docker Compose descreve o container do banco.

**Por que foram escolhidos.** O enunciado exige PostgreSQL e pede um `docker-compose.yml` só com o banco, para que qualquer pessoa suba o ambiente com um comando. O Compose fixa imagem, credenciais, porta, volume e healthcheck — ou seja, o ambiente é reproduzível.

**Onde aparece.** `docker-compose.yml:1-20`.

```yaml
services:
  postgres:
    image: postgres:17
    container_name: labagenda-postgres
    ports:
      - "5433:5432"
    volumes:
      - labagenda-pgdata:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U labagenda -d labagenda"]
```

- **Porta 5433 no host** (`docker-compose.yml:10`): a 5432 costuma estar ocupada por um PostgreSQL local; publicar em 5433 evita conflito. Dentro do container continua 5432.
- **Container nomeado** `labagenda-postgres` (`:4`): facilita `docker logs`/`docker exec`.
- **Volume nomeado** `labagenda-pgdata` (`:11-12`, `:19-20`): os dados sobrevivem a `docker compose stop` e `down`; só somem com `down -v`.
- **Healthcheck** (`:13-17`): `pg_isready` informa quando o banco aceita conexões, útil para automação e diagnóstico.

**Alternativa descartada.** Instalar PostgreSQL na máquina: mais passos, versões divergentes e risco de conflito de porta.

**Trade-off.** Exige Docker. Em troca, o banco sobe igual em qualquer máquina com um comando.

## 9. Cookie Authentication

**O que é.** Esquema em que o servidor emite um cookie assinado contendo as claims do usuário; o navegador o envia a cada requisição.

**Por que foi escolhido.** É o mecanismo nativo para aplicação MVC renderizada no servidor, sem cliente SPA. Configuração curta e claims suficientes para dois papéis (`Program.cs:16-23`).

**Onde aparece.** Login e emissão em `AccountController.cs:70-81`; logout em `:91-97`. Detalhes no [documento 04](04-autenticacao-e-autorizacao.md).

**Alternativa descartada.** JWT exigiria cliente que anexe `Authorization`, proteção contra XSS no armazenamento e não traz benefício para páginas server-side. ASP.NET Identity completo traria tabelas e UI que o enunciado dispensa.

**Trade-off.** O estado de autenticação vive no cookie: mudanças de papel só valem no próximo login, e não há revogação central sem mecanismo extra (security stamp).

## 10. PasswordHasher<Usuario>

**O que é.** Classe do ASP.NET Core que gera e verifica hash de senha com PBKDF2, salt aleatório e formato versionado.

**Por que foi escolhida.** Vem no shared framework, é a recomendação do `SPEC.md` §1 e evita dependência externa. Nunca se guarda senha em texto puro.

**Onde aparece.** Instanciação em `AccountController.cs:18` e `UsuariosController.cs:26`; hash no cadastro em `UsuariosController.cs:86` e no seed em `Data/SeedData.cs:40`; verificação no login em `AccountController.cs:57`.

**Alternativa descartada.** BCrypt/Argon2 são ótimos, mas adicionam pacote e configuração; para o escopo, o hasher nativo atende.

**Trade-off.** O formato é o do Identity; migrar para Argon2 depois exigiria re-hash no login (o código já trata `SuccessRehashNeeded`, em `AccountController.cs:64-68`, para o próprio formato).

## 11. Resend via HttpClient tipado

**O que é.** Serviço de e-mail por API HTTP. O projeto registra `IEmailService` com `AddHttpClient` e envia JSON para `https://api.resend.com/emails`.

**Por que foi escolhido.** O `SPEC.md` §1 pede a API HTTP do Resend, sem SDK obrigatório. O `HttpClient` tipado evita criar um cliente por chamada (socket exhaustion) e centraliza URL/cabeçalhos.

**Onde aparece.** Registro em `Program.cs:13`; envio em `Services/ResendEmailService.cs:24-55`; chamada em `AgendamentoService.cs:131-144`.

**Alternativa descartada.** SMTP exigiria servidor e credenciais; uma fila/background job daria resiliência, mas o enunciado proíbe filas e jobs.

**Trade-off.** O envio acontece dentro da requisição: se a API demora, o usuário espera; se falha, o sistema avisa e segue. Sem domínio verificado, o Resend só aceita `onboarding@resend.dev` e destinatário igual ao e-mail da conta — por isso o envio real não é pré-requisito da demonstração.

## 12. dotnet-ef, user-secrets e Git

### dotnet-ef

**O que é.** CLI do EF Core para criar/aplicar migrations. Está fixado como ferramenta local (`dotnet tool restore`), versão 10.0.15 (`.config/dotnet-tools.json:5-11`).

**Por que local.** Garante a mesma versão em qualquer máquina e não polui o ambiente global. **Trade-off:** exige `dotnet tool restore` após clonar.

### user-secrets

**O que é.** Armazenamento de segredos de desenvolvimento fora do repositório, ligado ao `UserSecretsId` do projeto (`LaboratHora.Web.csproj:7`).

**Por que foi escolhido.** `appsettings.json` vai para o Git e fica com valores vazios (`appsettings.json:3,6,12`): connection string, chave do Resend e senha do seed vêm de user-secrets. Em produção, variáveis de ambiente.

**Trade-off.** É um recurso de desenvolvimento; não substitui um cofre de segredos em produção.

### Git

**Por que.** Histórico, revisão e entrega. O `.gitignore` exclui `bin/`, `obj/`, `.vs/`, artefatos locais e arquivos `*.local.json` (`.gitignore:1-21`). Segredos nunca entram no commit.

## 13. Segurança: o que existe e o que não existe

| Controle | Implementação | Limitação |
|---|---|---|
| Hash de senha | `PasswordHasher<Usuario>` (PBKDF2) | Sem pepper, sem política além de 6 caracteres |
| Autenticação | Cookie assinado com claims | Sem revogação imediata/security stamp |
| Autorização | `[Authorize]`, `[Authorize(Roles="Admin")]`, checagem de dono | Claim de papel pode ficar obsoleto até expirar |
| CSRF | `[ValidateAntiForgeryToken]` em todo POST | Depende de o formulário usar tag helper |
| Cadastro | Só Admin cria contas | Sem autoatendimento, reset ou confirmação de e-mail |
| Transporte | Perfil HTTPS disponível | `Program.cs` não tem `UseHttpsRedirection`; o perfil HTTP é o padrão do README |

Não há rate limiting, bloqueio por tentativas, 2FA nem auditoria. São escolhas compatíveis com um trabalho acadêmico local, e o documento 04 explica como evoluir.

## 14. Verificação: build + HTTP real

O `SPEC.md` §0 diz explicitamente para **não** criar testes automatizados elaborados, e o §10 define critérios de aceite funcionais. A estratégia registrada é:

1. `dotnet build LaboratHora.Web --nologo` sem warnings relevantes (`README.md:139-143`).
2. Subir Postgres e aplicação e percorrer o fluxo do `README.md:145-161`: login do admin, criação de professores/laboratório, criação de agendamento, conflito, horários encostados, cancelamento indevido, cancelamento válido e aviso de e-mail.
3. Conferir o comportamento no navegador e as respostas HTTP.

**Por que não uma suíte.** O custo de montar fixtures de banco, autenticação e e-mail superaria o benefício para o prazo e o objetivo didático. **O que se perde:** regressões futuras não são detectadas automaticamente; a rede de segurança é o roteiro manual. **Como seria em produção:** testes de integração com `WebApplicationFactory`, Testcontainers para PostgreSQL e um `IEmailService` fake.

## Resumo em 5 pontos

1. O stack é o mínimo viável: .NET 10 LTS, MVC/Razor, Bootstrap, EF Core/Npgsql, PostgreSQL em Docker, cookie auth, `PasswordHasher` e Resend.
2. As versões estão fixadas para o build ser reproduzível; .NET 10 substitui o .NET 8, cujo suporte termina em novembro de 2026.
3. A infraestrutura publica 5433, usa container nomeado, volume persistente e healthcheck para subir com `docker compose up -d`.
4. Segurança cobre hash, cookie, claims, antiforgery e ausência de cadastro público, mas não revogação, rate limit ou 2FA.
5. A verificação é build + fluxo HTTP real, coerente com o §0 do SPEC; a dívida é a ausência de testes automatizados.

## Arquivos para abrir

- `LaboratHora.Web/LaboratHora.Web.csproj`
- `LaboratHora.Web/Program.cs`
- `docker-compose.yml`
- `.config/dotnet-tools.json`
- `LaboratHora.Web/appsettings.json`
- `LaboratHora.Web/Services/ResendEmailService.cs`
- `README.md` §1–§6 e `SPEC.md` §0–§1, §7–§8
