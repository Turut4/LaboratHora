# 04 — Autenticação e autorização

## O que você deve saber ao final

- Como o login funciona de ponta a ponta: normalização, verificação de hash, claims e cookie.
- Por que a mensagem de erro é genérica e por que o logout é POST.
- Como `[Authorize]`, `[Authorize(Roles="Admin")]` e `Forbid()` se traduzem em respostas HTTP.
- Qual é a matriz de permissões e onde cada barreira está implementada.
- Por que cookie auth + claims em vez de JWT ou ASP.NET Identity completo.
- Quais limitações de segurança existem e como seriam resolvidas em produção.

## 1. Visão geral do modelo

O sistema tem dois papéis — **Admin** e **Professor** — definidos no enum `Papel` (`LaboratHora.Web/Models/Papel.cs:3-7`). Não existe cadastro público: o Admin cria as contas (`LaboratHora.Web/Controllers/UsuariosController.cs:13`), e o primeiro Admin nasce do seed.

A autenticação usa **cookie**: no login, o servidor valida e-mail/senha, monta um `ClaimsPrincipal` e emite um cookie assinado. Em cada requisição seguinte, o middleware lê o cookie e reconstrói o usuário, sem consultar o banco. A autorização é feita por atributos nos controllers e por checagens de dono nas ações.

```mermaid
flowchart LR
    A["Anônimo"] -->|"login válido"| B["Cookie com claims"]
    B --> C["Professor"]
    B --> D["Admin"]
    C -->|"acesso a /Usuarios"| E["Acesso negado"]
    D -->|"CRUD de usuários e labs"| F["Permitido"]
    C -->|"cancelar o próprio"| F
    C -->|"cancelar de outro"| E
```

## 2. Fluxo de login

### GET `/Account/Login`

`AccountController.Login` (GET) faz duas coisas (`Controllers/AccountController.cs:25-35`):

1. Se o usuário já está autenticado (`User.Identity?.IsAuthenticated == true`), redireciona para a Home (`:28-31`).
2. Caso contrário, guarda `returnUrl` em `ViewData` e devolve um `LoginVM` vazio (`:33-34`).

A view renderiza e-mail e senha com tag helpers e validação client-side (`Views/Account/Login.cshtml:12-28`). O formulário é POST e inclui o token antiforgery automaticamente por ser gerado pelo tag helper (`:12`).

### POST `/Account/Login`

```csharp
var email = model.Email.Trim().ToLowerInvariant();
var usuario = await _context.Usuarios.FirstOrDefaultAsync(u => u.Email == email);

if (usuario is null)
{
    ModelState.AddModelError(string.Empty, MensagemLoginInvalido);
    return View(model);
}

var resultado = _passwordHasher.VerifyHashedPassword(usuario, usuario.SenhaHash, model.Senha);
if (resultado == PasswordVerificationResult.Failed)
{
    ModelState.AddModelError(string.Empty, MensagemLoginInvalido);
    return View(model);
}
```

(`Controllers/AccountController.cs:48-62`)

Passo a passo:

1. **Validação de formato.** Se `ModelState` é inválido (e-mail vazio/malformado, senha vazia), volta à view (`:43-46`). `LoginVM` exige `[Required]` e `[EmailAddress]` (`ViewModels/LoginVM.cs:7-15`).
2. **Normalização.** `Trim().ToLowerInvariant()` (`:48`) alinha a busca com o índice único e com o cadastro, que também grava em minúsculas (`UsuariosController.cs:292`; `SeedData.cs:36`).
3. **Busca por e-mail.** `FirstOrDefaultAsync` (`:49`). Se não achou, aplica a mesma mensagem genérica (`:51-55`).
4. **Verificação do hash.** `PasswordHasher<Usuario>.VerifyHashedPassword` (`:57`). O hasher reaplica o PBKDF2 com o salt armazenado e compara. Se falhar, a **mesma** mensagem (`:58-62`).
5. **Rehash oportunista.** Se o resultado for `SuccessRehashNeeded`, o hash é regravado com os parâmetros atuais (`:64-68`). Isso permite evoluir o formato sem migração em massa.
6. **Claims e cookie.** Monta as claims e chama `SignInAsync` (`:70-81`).
7. **Retorno seguro.** Se `returnUrl` é local (`Url.IsLocalUrl`), redireciona para ele; senão, para a Home (`:83-88`). A checagem impede *open redirect*.

### Por que a mensagem é genérica

A constante é uma só (`:15`) e é usada tanto para e-mail inexistente quanto para senha errada (`:53`, `:60`). Se as mensagens diferissem, um atacante descobriria quais e-mails existem (*user enumeration*). O custo é uma UX um pouco menos específica; o ganho é não vazar a base de usuários.

### Claims gravadas

```csharp
var claims = new List<Claim>
{
    new(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
    new(ClaimTypes.Name, usuario.Nome),
    new(ClaimTypes.Email, usuario.Email),
    new(ClaimTypes.Role, usuario.Papel.ToString())
};

var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
await HttpContext.SignInAsync(
    CookieAuthenticationDefaults.AuthenticationScheme,
    new ClaimsPrincipal(identity));
```

(`Controllers/AccountController.cs:70-81`)

| Claim | Uso no sistema |
|---|---|
| `NameIdentifier` | ID do usuário; base da checagem de dono (`AgendamentosController.cs:205-206,208-209`) |
| `Name` | Nome exibido na navbar (`_Layout.cshtml:43`) e usado no e-mail de cancelamento (`AgendamentosController.cs:180`) |
| `Email` | Identificação/registro |
| `Role` | `"Admin"` ou `"Professor"`; alimenta `[Authorize(Roles="Admin")]` e `User.IsInRole("Admin")` |

`Papel.ToString()` produz exatamente `"Admin"` e `"Professor"`, que são as strings usadas nas verificações (`UsuariosController.cs:13`, `_Layout.cshtml:31`, `AgendamentosController.cs:181,209`).

## 3. Configuração do cookie em `Program.cs`

```csharp
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AcessoNegado";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
```

(`LaboratHora.Web/Program.cs:16-23`)

| Opção | Efeito |
|---|---|
| `LoginPath` | Destino do redirecionamento quando falta autenticação |
| `AccessDeniedPath` | Destino quando há autenticação, mas falta permissão |
| `ExpireTimeSpan = 8h` | Validade do ticket |
| `SlidingExpiration = true` | Cada requisição dentro da janela renova o prazo |

Detalhe que costuma passar despercebido: `SignInAsync` foi chamado **sem** `AuthenticationProperties`, então `IsPersistent` é `false`. O cookie é de sessão — some ao fechar o navegador —, embora o ticket tenha validade de 8 horas no servidor. Para “lembrar de mim”, seria preciso passar `IsPersistent = true` e uma expiração explícita.

A ordem do pipeline é o que faz tudo funcionar (`Program.cs:33-36`): `UseRouting` seleciona o endpoint; `UseAuthentication` popula `HttpContext.User`; `UseAuthorization` avalia os atributos daquele endpoint. Inverter autenticação e autorização faria a checagem rodar sem usuário.

## 4. `AccountController`: as três ações

| Ação | Verbo | Comportamento | Evidência |
|---|---|---|---|
| `Login` | GET | Redireciona autenticado; senão mostra formulário | `AccountController.cs:25-35` |
| `Login` | POST | Valida, verifica hash, emite cookie | `AccountController.cs:37-89` |
| `Logout` | POST | `SignOutAsync` e volta ao login | `AccountController.cs:91-97` |
| `AcessoNegado` | GET | Página amigável de acesso negado (o handler redireciona 302 para cá) | `AccountController.cs:99-103`; `Views/Account/AcessoNegado.cshtml:5-8` |

### Por que logout é POST

Um `GET /Account/Logout` poderia ser disparado por qualquer `<img src="...">` em outro site, deslogando o usuário (CSRF de logout). Como POST exige token antiforgery (`:92`), só o formulário legítimo consegue. A navbar usa exatamente esse formulário (`Views/Shared/_Layout.cshtml:46-48`).

Não é um problema “grave” deslogar alguém, mas o padrão correto é: **toda ação que muda estado é POST** — e logout muda o estado de autenticação.

## 5. Seed do administrador

O primeiro Admin é criado no startup (`Data/SeedData.cs:18-45`):

- aplica migrations (`:18`);
- se já existe qualquer Admin, não faz nada (`:20-23`);
- lê `SeedAdmin:Nome`, `SeedAdmin:Email` e `SeedAdmin:Senha` (`:25,35-36`);
- falha com mensagem clara se a senha não estiver configurada (`:26-31`);
- grava o hash com `PasswordHasher<Usuario>` (`:40`).

Credenciais locais documentadas no `README.md:95-102`:

| Campo | Valor |
|---|---|
| E-mail | `admin@labagenda.local` |
| Senha | `Admin@123` (vem do user-secret `SeedAdmin:Senha`, não do repositório) |

`appsettings.json:9-13` traz apenas nome/e-mail padrão e senha vazia. O segredo real fica em user-secrets ou variável de ambiente.

## 6. Matriz de autorização

| Rota / ação | Anônimo | Professor | Admin | Barreira no código |
|---|---|---|---|---|
| `/Account/Login` (GET/POST) | ✅ | ✅ | ✅ | pública por necessidade |
| `/Account/AcessoNegado` | ✅ | ✅ | ✅ | pública |
| `/` (Home) | landing | redireciona a Agendamentos | idem | `HomeController.cs:9-17` |
| `/Agendamentos` (Index) | ❌ → login | ✅ todos | ✅ todos | `[Authorize]` em `AgendamentosController.cs:12` |
| `/Agendamentos/Create` | ❌ | ✅ em nome próprio | ✅ em nome próprio ou de outro usuário | `[Authorize]` + `UsuarioId` do cookie (Professor) ou do formulário (Admin) |
| `/Agendamentos/Cancelar/{id}` | ❌ | só o próprio | qualquer um | `PodeCancelar` (`:208-209`) + `Forbid()` (`:129,162,186`) |
| `/Laboratorios` (Index/Details) | ❌ | ✅ | ✅ | `[Authorize]` em `LaboratoriosController.cs:9` |
| `/Laboratorios/Create/Edit/Delete` | ❌ | ❌ | ✅ | `[Authorize(Roles="Admin")]` (`:49,57,93,107,155,172`) |
| `/Usuarios/*` | ❌ | ❌ | ✅ | `[Authorize(Roles="Admin")]` em `UsuariosController.cs:13` |
| Excluir a si mesmo | — | — | ❌ | `UsuariosController.cs:212-216,231-235` |
| Rebaixar o último Admin | — | — | ❌ | `UsuariosController.cs:162-173` |

Regra de ouro: **esconder botão na view é UX, não segurança**. O botão “Cancelar” só aparece para dono/Admin (`Views/Agendamentos/Index.cshtml:62,80-84`), mas a barreira real está no controller — um POST forjado passa por `PodeCancelar` e recebe `Forbid()`.

## 7. Como `[Authorize]` e `Forbid()` viram HTTP

### Atributos

- `[Authorize]` na classe exige usuário autenticado. Sem cookie válido, o cookie handler responde **302** para `/Account/Login?ReturnUrl=...`.
- `[Authorize(Roles = "Admin")]` exige a claim `Role=Admin`. Autenticado sem o papel → **302** para `/Account/AcessoNegado`.
- `User.IsInRole("Admin")` é usado dentro de actions e views para decisões finas (`UsuariosController.cs:181`, `_Layout.cshtml:31`, `AgendamentosController.cs:209`).

### O que `Forbid()` realmente devolve

`Controller.Forbid()` produz um `ForbidResult`, que aciona o handler de autenticação. Com cookie auth e `AccessDeniedPath` configurado, o navegador recebe **302 para `/Account/AcessoNegado`**, não um corpo 403. O acesso é negado do mesmo jeito; só o código HTTP não é literalmente 403.

```mermaid
sequenceDiagram
    participant N as "Navegador"
    participant A as "Middleware de autorização"
    participant C as "Controller"
    participant H as "Cookie handler"
    N->>A: "POST /Agendamentos/Cancelar/42"
    A->>C: "autenticado, papel Professor"
    C->>C: "PodeCancelar? dono não, Admin não"
    C->>H: "Forbid()"
    H-->>N: "302 Location: /Account/AcessoNegado"
```

Se o cliente for `fetch`/AJAX, o mesmo 302 acontece; o `fetch` tende a seguir o redirect e receber o HTML da página com status 200. Não há detecção de AJAX nem resposta JSON. Para uma API, o contrato correto seria **401** (não autenticado) e **403** (autenticado sem permissão), configurando `OnRedirectToLogin`/`OnRedirectToAccessDenied` para escrever o status em vez de redirecionar. O projeto não tem endpoints AJAX, então o comportamento de navegação é suficiente — mas vale saber a diferença.

### Checagem de dono

```csharp
private bool PodeCancelar(Agendamento agendamento) =>
    User.IsInRole("Admin") || agendamento.UsuarioId == UsuarioAtualId;
```

(`Controllers/AgendamentosController.cs:208-209`)

Ela é aplicada tanto no GET quanto no POST de cancelamento (`:127-130`, `:160-163`). O service repete a checagem (`Services/AgendamentoService.cs:111-114`) e devolve `NaoAutorizado`, que o controller converte em `Forbid()` (`:184-187`). Defesa em profundidade: mesmo que uma chamada futura esqueça a checagem no controller, o service ainda barra.

## 8. Antiforgery

Todo POST tem `[ValidateAntiForgeryToken]`. A lista verificada:

| Ação | Linha |
|---|---|
| `Account/Login` | `AccountController.cs:38` |
| `Account/Logout` | `AccountController.cs:92` |
| `Usuarios/Create` | `UsuariosController.cs:50` |
| `Usuarios/Edit` | `UsuariosController.cs:124` |
| `Usuarios/DeleteConfirmed` | `UsuariosController.cs:222` |
| `Laboratorios/Create` | `LaboratoriosController.cs:56` |
| `Laboratorios/Edit` | `LaboratoriosController.cs:106` |
| `Laboratorios/DeleteConfirmed` | `LaboratoriosController.cs:171` |
| `Agendamentos/Create` | `AgendamentosController.cs:75` |
| `Agendamentos/Cancelar` | `AgendamentosController.cs:146` |

Os formulários usam `<form asp-action="..." method="post">` (por exemplo `Views/Account/Login.cshtml:12`, `Views/Agendamentos/Cancelar.cshtml:39`), e o tag helper injeta o campo `__RequestVerificationToken` automaticamente. O filtro compara esse token com o cookie antiforgery; sem ele, a requisição é rejeitada antes da action.

**Por que importa.** O cookie de autenticação é enviado automaticamente pelo navegador. Sem antiforgery, um site malicioso poderia fazer o navegador do professor postar um cancelamento ou uma exclusão. O token prova que o POST veio de um formulário do próprio LaboratHora.

## 9. Por que cookie e não JWT/Identity

| Opção | Por que não |
|---|---|
| **JWT** | Feito para clientes que não compartilham cookie (SPA, mobile, API entre serviços). Aqui o cliente é o navegador consumindo HTML. JWT exigiria armazenar o token (localStorage é exposto a XSS) e anexá-lo manualmente; não traz ganho. |
| **ASP.NET Identity completo** | Traz tabelas `AspNetUsers`, `AspNetRoles`, `AspNetUserClaims`, UI de login/cadastro, lockout, tokens etc. O enunciado pede apenas dois papéis e login por e-mail/senha; o custo de configuração e explicação seria alto. |
| **Session auth** | Sessão em memória não escala e não carrega claims do mesmo jeito; cookie assinado é mais simples e stateless no servidor. |

O cookie é `HttpOnly` por padrão (JavaScript não lê), o que reduz o roubo via XSS. O risco que sobra é CSRF — endereçado pelo antiforgery — e o transporte — endereçado por HTTPS em produção.

## 10. Limitações atuais

| Limitação | Efeito | Como seria em produção |
|---|---|---|
| Sem `UseHttpsRedirection` em `Program.cs` | O perfil HTTP local (`http://localhost:5028`, `launchSettings.json:8`) serve o cookie sem TLS | Redirecionar HTTP→HTTPS e usar `Cookie.SecurePolicy = Always` |
| `SecurePolicy` não configurado | O cookie não exige canal seguro | `Always` + HSTS (hoje HSTS só fora de Development, `Program.cs:30`) |
| Sem security stamp / revalidação por requisição | Usuário rebaixado ou excluído mantém o cookie até expirar; a claim `Admin` fica obsoleta | Security stamp do Identity ou checagem do usuário/versão a cada requisição |
| Claim de Admin obsoleta | Um Admin rebaixado continua vendo `/Usuarios` até o cookie expirar | Invalidação de cookie ao mudar papel + vida curta + renovação |
| Sem lockout/rate limiting | Tentativas de senha em massa não são bloqueadas | Lockout, atraso progressivo, CAPTCHA, monitoramento |
| Sem reset de senha/2FA | Recuperação é manual pelo Admin | Fluxo de e-mail com token e 2FA opcional |
| Senha mínima de 6 caracteres | Política fraca no cadastro (`UsuariosController.cs:55-62`) | Mínimo maior, checagem contra senhas vazadas |

### Mitigações que já existem

O projeto não ignora completamente o problema do claim obsoleto:

- **Admin não altera o próprio papel** (`UsuariosController.cs:155-161`), para não ficar com um cookie contraditório.
- **Último Admin não pode ser rebaixado** (`:162-173`), evitando um sistema sem administrador.
- **Exclusão de usuário revalida o papel no banco** (`:237-245`), porque o claim pode estar desatualizado.
- **Autoexclusão é bloqueada** (`:212-216`, `:231-235`).

São remendos pontuais, não revogação global: as demais ações protegidas por `[Authorize(Roles="Admin")]` continuam confiando no cookie.

## 11. Diagrama do login

```mermaid
sequenceDiagram
    participant N as "Navegador"
    participant A as "AccountController"
    participant DB as "PostgreSQL"
    participant H as "PasswordHasher"
    N->>A: "POST /Account/Login (email, senha, token)"
    A->>A: "ModelState + Trim/ToLowerInvariant"
    A->>DB: "SELECT Usuario WHERE Email = ?"
    DB-->>A: "usuario ou null"
    A->>H: "VerifyHashedPassword(usuario, hash, senha)"
    H-->>A: "Success / Failed / SuccessRehashNeeded"
    A->>A: "monta claims (Id, Nome, Email, Role)"
    A-->>N: "Set-Cookie + 302 /Agendamentos"
```

## Resumo em 5 pontos

1. O login normaliza o e-mail, verifica o hash com `PasswordHasher`, usa mensagem genérica e emite um cookie com quatro claims.
2. O cookie dura 8 horas com renovação deslizante, mas é cookie de sessão porque `IsPersistent` não foi definido.
3. A autorização combina `[Authorize]`, `[Authorize(Roles="Admin")]` e checagem de dono; a view esconde botões, o controller barra de verdade.
4. Com cookie handler, falta de login e `Forbid()` viram 302 (login/acesso negado); 401/403 literais exigiriam configuração específica.
5. Antiforgery protege todos os POSTs; não há revogação imediata, HTTPS obrigatório, lockout ou 2FA — limitações conscientes para o escopo local.

## Arquivos para abrir

- `LaboratHora.Web/Program.cs`
- `LaboratHora.Web/Controllers/AccountController.cs`
- `LaboratHora.Web/ViewModels/LoginVM.cs`
- `LaboratHora.Web/Controllers/AgendamentosController.cs` (checagem de dono)
- `LaboratHora.Web/Controllers/UsuariosController.cs` (papéis e autoexclusão)
- `LaboratHora.Web/Data/SeedData.cs`
- `LaboratHora.Web/Views/Shared/_Layout.cshtml`
- `LaboratHora.Web/Views/Account/Login.cshtml`
- `SPEC.md` §5 e §10
