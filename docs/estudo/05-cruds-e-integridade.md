# 05 — CRUDs, validação e integridade

Este documento cobre os dois CRUDs administrativos do LaboratHora: **Usuários** e **Laboratórios**. O foco não é listar rotas, e sim explicar por que cada decisão existe: ViewModel em vez de entidade, `[Bind]` contra overposting, checagem de duplicidade em duas camadas e exclusão protegida por FK `Restrict`.

## O que você deve saber ao final

- Quais rotas e ações cada CRUD expõe e quem pode acessá-las.
- Por que usuários usam `UsuarioFormVM` e laboratórios usam a própria entidade com `[Bind]`.
- Como o sistema evita duplicidade de e-mail, matrícula e número de laboratório **sem** devolver HTTP 500.
- O que é a corrida *check-then-insert* e por que o índice único é a garantia final.
- Por que excluir usuário/laboratório com agendamentos é bloqueado, e como o código trata tanto a checagem prévia quanto a violação de FK (SQLSTATE `23503`).
- Quais regras protegem o último Admin e o próprio Admin logado.

---

## 1. Rotas e autorização

| Rota | Ação | Autorização | Arquivo |
|---|---|---|---|
| `GET /Usuarios` | `Index` | `[Authorize(Roles = "Admin")]` na classe | `LaboratHora.Web/Controllers/UsuariosController.cs:13` e `:33-42` |
| `GET/POST /Usuarios/Create` | `Create` | Admin (herdado da classe) | `UsuariosController.cs:44-103` |
| `GET/POST /Usuarios/Edit/{id}` | `Edit` | Admin | `UsuariosController.cs:105-202` |
| `GET /Usuarios/Delete/{id}` | `Delete` (confirmação) | Admin | `UsuariosController.cs:204-219` |
| `POST /Usuarios/DeleteConfirmed/{id}` | `DeleteConfirmed` | Admin | `UsuariosController.cs:221-268` |
| `GET /Laboratorios` | `Index` | `[Authorize]` (qualquer logado) | `LaboratHora.Web/Controllers/LaboratoriosController.cs:9` e `:25-33` |
| `GET /Laboratorios/Details/{id}` | `Details` | qualquer logado | `LaboratoriosController.cs:35-47` |
| `GET/POST /Laboratorios/Create` | `Create` | `[Authorize(Roles = "Admin")]` na ação | `LaboratoriosController.cs:49-91` |
| `GET/POST /Laboratorios/Edit/{id}` | `Edit` | Admin | `LaboratoriosController.cs:93-153` |
| `GET /Laboratorios/Delete/{id}` | `Delete` | Admin | `LaboratoriosController.cs:155-168` |
| `POST /Laboratorios/DeleteConfirmed/{id}` | `DeleteConfirmed` | Admin | `LaboratoriosController.cs:170-202` |

**Por quê:** o SPEC exige que o Professor **veja** laboratórios (para saber a disponibilidade, mesmo sem poder gerenciá-los), mas não os gerencie. Por isso a classe é `[Authorize]` e apenas as ações de escrita recebem `[Authorize(Roles = "Admin")]`. Já `UsuariosController` inteiro é Admin, porque não existe caso de uso de Professor listar usuários.

**Alternativa descartada:** esconder os links na view e deixar as ações abertas. Isso seria apenas UX; um POST forjado continuaria funcionando. A regra do projeto é autorizar no controller — esconder botão é conveniência (`LaboratHora.Web/Views/Laboratorios/Index.cshtml:8-11` e `:39-43`).

**Trade-off:** repetir `[Authorize(Roles = "Admin")]` em cada ação de laboratório é verboso, mas deixa explícito no código quais ações mudam privilégio. A alternativa (classe Admin + `[AllowAnonymous]`/política para leitura) exigiria uma política customizada e mais conceitos para defender.

---

## 2. `UsuarioFormVM`: por que um ViewModel

A entidade `Usuario` tem `SenhaHash` (`LaboratHora.Web/Models/Usuario.cs:22-23`). Se o formulário usasse a entidade, o binder tentaria preencher `SenhaHash` a partir do POST — um atacante poderia enviar `SenhaHash=...` e gravar um hash escolhido, ou o formulário precisaria de campos que não devem existir. O ViewModel resolve isso por construção: ele simplesmente **não tem** `SenhaHash`.

```csharp
// LaboratHora.Web/ViewModels/UsuarioFormVM.cs:6-34 (resumido)
public class UsuarioFormVM
{
    public int? Id { get; set; }                       // null no Create
    [Required, StringLength(100)] public string Nome { get; set; } = "";
    [Required, StringLength(150), EmailAddress] public string Email { get; set; } = "";
    [Required, StringLength(30)] public string Matricula { get; set; } = "";
    [EnumDataType(typeof(Papel))] public Papel Papel { get; set; } = Papel.Professor;
    [DataType(DataType.Password), StringLength(100)] public string? Senha { get; set; }
}
```

| Campo | Papel no formulário | Observação |
|---|---|---|
| `Id?` | identifica o registro no Edit | `null` no Create; comparado com `id` da rota |
| `Nome` | obrigatório até 100 | `Trim()` antes de salvar |
| `Email` | obrigatório, formato válido, único | normalizado para minúsculas |
| `Matricula` | obrigatório até 30, único | `Trim()` |
| `Papel` | `enum` Admin/Professor | validado por `EnumDataType` |
| `Senha?` | obrigatória no Create, opcional no Edit | vazio no Edit = mantém hash atual |

**Senha opcional no Edit:** o formulário mostra “Deixe em branco para manter a senha atual” (`LaboratHora.Web/Views/Usuarios/Edit.cshtml:38-43`), e o controller só regrava o hash quando há valor (`UsuariosController.cs:185-188`). Sem essa regra, editar o nome apagaria a senha do usuário.

**Hash:** `new PasswordHasher<Usuario>().HashPassword(usuario, senha)` (`UsuariosController.cs:26` e `:86`). É o PBKDF2 do ASP.NET Core, sem trazer o Identity completo — decisão registrada no `SPEC.md` §1. O hash nunca é exibido: não existe campo para ele em nenhuma view.

**Normalização:** `Normalizar` faz `Trim()` em tudo e `ToLowerInvariant()` no e-mail (`UsuariosController.cs:289-294`), chamada antes das validações no Create (`:53`) e no Edit (`:138`). O login também baixa o e-mail antes de consultar (`LaboratHora.Web/Controllers/AccountController.cs:48-49`), então `Admin@X` e `admin@x` são a mesma conta. **Trade-off:** normalizar no controller, e não num `ValueConverter` do EF, mantém o comportamento visível e simples; o custo é depender de todo caminho de escrita chamar `Normalizar`.

---

## 3. Binding e overposting

| CRUD | Modelo do POST | Proteção |
|---|---|---|
| Laboratórios | entidade `Laboratorio` | `[Bind("Numero,Capacidade,Equipamentos")]` no Create e `[Bind("Id,Numero,Capacidade,Equipamentos")]` no Edit |
| Usuários | `UsuarioFormVM` | o ViewModel não possui `SenhaHash` |

Trecho do Create de laboratório:

```csharp
// LaboratHora.Web/Controllers/LaboratoriosController.cs:55-76 (resumido)
[HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin")]
public async Task<IActionResult> Create(
    [Bind("Numero,Capacidade,Equipamentos")] Laboratorio model)
{
    model.Numero = (model.Numero ?? string.Empty).Trim();
    ...
    if (await _context.Laboratorios.AnyAsync(l => l.Numero == model.Numero))
        ModelState.AddModelError(nameof(model.Numero), MensagemNumeroDuplicado);

    if (!ModelState.IsValid) return View(model);
    _context.Laboratorios.Add(model);
    ...
}
```

Sem `[Bind]`, o `Id` enviado no POST seria aceito no Create (permitindo escolher a PK) e qualquer propriedade de navegação poderia ser populada. Com `[Bind]`, só os três campos do formulário entram no modelo. No Create o `Id` fica de fora de propósito; no Edit ele entra apenas para a comparação `id != model.Id` (`:111-114`), que devolve `BadRequest` quando a rota e o corpo divergem.

**Por que o Edit compara `id` da rota com `model.Id`?** Porque o `id` da rota é a fonte de verdade do registro a alterar. Sem a comparação, um POST para `/Laboratorios/Edit/3` com `Id=7` no corpo poderia editar outro registro se o código usasse `model.Id`. O código usa `FindAsync(id)` (`:116`) e só copia os campos permitidos (`:137-139`), nunca substitui a entidade inteira.

**Alternativa descartada:** `[BindNever]` ou DTOs para laboratório. Para uma entidade de três campos, `[Bind]` é a menor cerimônia; um VM extra só duplicaria código sem ganho de segurança.

---

## 4. Duplicidade: checagem, corrida e o índice único

O fluxo tem duas camadas deliberadas:

1. **Checagem amigável** com `AnyAsync` antes de salvar, adicionando erro em `ModelState` (`UsuariosController.cs:64-72`, `:145-153`; `LaboratoriosController.cs:66-69`, `:127-130`).
2. **Garantia final** no banco: índice único em `Email`, `Matricula` (`LaboratHora.Web/Data/AppDbContext.cs:26-28`) e `Numero` (`:37-38`), criados na migration `LaboratHora.Web/Migrations/20261204231458_Inicial.cs:90-106`. O `catch` traduz a violação para `ModelState`.

```csharp
// LaboratHora.Web/Data/DbUpdateExceptionExtensions.cs:9-23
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

public static bool EhViolacaoDeChaveEstrangeira(this DbUpdateException ex) =>
    ex.InnerException is PostgresException { SqlState: "23503" };
```

`23505` é o SQLSTATE de *unique violation*; `23503` é *foreign key violation*. O Npgsql expõe o nome da constraint, e o controller usa isso para escolher o campo:

| Constraint vazada | Campo marcado | Mensagem |
|---|---|---|
| contém `Email` | `Email` | “Já existe um usuário com este e-mail.” |
| contém `Matricula` | `Matricula` | “Já existe um usuário com esta matrícula.” |
| outra | `string.Empty` (resumo) | “Já existe um usuário com este e-mail ou matrícula.” |

O mapeamento está em `UsuariosController.cs:273-287`; o de laboratório fixa `Numero` (`LaboratoriosController.cs:82-86`, `:145-149`).

**A corrida *check-then-insert*:** entre `AnyAsync` e `SaveChangesAsync`, outra requisição pode inserir o mesmo e-mail. Como não há transação serializável nem lock, a checagem pode passar nas duas. O índice único faz o segundo INSERT falhar — e o `catch` converte a exceção em erro de formulário. **Resultado:** nunca 500, sempre a mesma mensagem de validação, mesmo sob concorrência real.

**Trade-off:** o `catch` depende do nome da constraint gerado pelo EF (`IX_Usuarios_Email`). Um rename de índice quebraria o mapeamento para o caso genérico — por isso existe o `else` com mensagem neutra. A alternativa, capturar por posição/coluna, é mais frágil ainda.

**Limitação atual:** a checagem `AnyAsync` não considera *case-insensitive* no banco; a unicidade de e-mail depende de todo mundo gravar minúsculo (o que `Normalizar` garante neste app). Um `citext` ou índice em `lower(email)` seria mais robusto.

**Como seria em produção:** manteria o índice único e trocaria a mensagem por um `ProblemDetails`/validação centralizada; para e-mail, usaria coluna `citext` ou índice funcional para tornar a regra independente do código de aplicação.

---

## 5. Exclusão: FK `Restrict`, `23503` e regras de Admin

Os relacionamentos são 1:N com `DeleteBehavior.Restrict` (`AppDbContext.cs:52-60`), o que gera `ON DELETE RESTRICT` no Postgres (`Migrations/20261204231458_Inicial.cs:66-77`). Consequência: o banco **recusa** apagar um usuário/laboratório que ainda tenha agendamentos, mesmo que a aplicação erre.

O código trata os dois cenários:

```csharp
// LaboratHora.Web/Controllers/UsuariosController.cs:247-264 (resumido)
if (await _context.Agendamentos.AnyAsync(a => a.UsuarioId == id))
{
    TempData["Erro"] = MensagemVinculo;
    return RedirectToAction(nameof(Index));
}

_context.Usuarios.Remove(usuario);
try { await _context.SaveChangesAsync(); }
catch (DbUpdateException ex) when (ex.EhViolacaoDeChaveEstrangeira())
{
    // Corrida com a criação de um agendamento entre a checagem e o DELETE.
    TempData["Erro"] = MensagemVinculo;
    return RedirectToAction(nameof(Index));
}
```

A mensagem é exatamente `"Não é possível excluir: existem agendamentos vinculados."` (`UsuariosController.cs:16-17`; `LaboratoriosController.cs:12-13`), como pede o SPEC §6. A checagem prévia dá a mensagem amigável; o `catch` cobre a corrida em que um agendamento é criado depois do `AnyAsync` e antes do `DELETE`.

### Regras que protegem o próprio Admin

| Regra | Onde | Por quê |
|---|---|---|
| Admin não exclui a si mesmo (GET) | `UsuariosController.cs:212-216` | evita perder a sessão no meio da operação |
| Admin não exclui a si mesmo (POST) | `UsuariosController.cs:231-235` | fecha o caminho forjado, não só o link escondido |
| Não rebaixar o último Admin | `UsuariosController.cs:162-173` | sem Admin ninguém gerencia usuários/labs |
| Não alterar o próprio papel | `UsuariosController.cs:155-161` | o cookie guarda o papel antigo até expirar |
| Releitura do papel no banco antes do DELETE | `UsuariosController.cs:237-245` | claim de Admin pode estar obsoleto |

O último ponto é o mais sutil: o claim `Role` foi gravado no login e **não é atualizado** quando outro Admin rebaixa o usuário. Se o usuário rebaixado continuar com o cookie antigo, `[Authorize(Roles = "Admin")]` ainda o deixa entrar. No `DeleteConfirmed`, o código relê o papel no banco e devolve `Forbid()` se não for mais Admin (`:242-245`). É uma defesa pontual, não uma revogação global.

**Limitação atual:** Create e Edit de usuários/laboratórios confiam apenas no claim do cookie. Um Admin rebaixado consegue criar/editar até o cookie expirar (8h com sliding). **Como seria em produção:** usar *security stamp* do Identity, revalidar o usuário a cada requisição (`CookieAuthenticationEvents.OnValidatePrincipal`) ou invalidar cookies ao mudar papel; além disso, um refresh do claim após alterações.

**Alternativa descartada:** `Cascade` nas FKs. Apagar um usuário levaria junto o histórico de agendamentos — perda de dados e de auditoria. `Restrict` obriga uma decisão explícita (cancelar/anonimizar antes).

**Observação de UX:** a exclusão em si é um POST separado (`DeleteConfirmed`), com formulário na tela de confirmação (`Views/Usuarios/Delete.cshtml:33-36`, `Views/Laboratorios/Delete.cshtml:30-33`). Isso evita que um GET (prefetch, crawler) apague dados.

---

## 6. Fluxos

```mermaid
flowchart TD
    A["GET Create"] --> B["Formulário vazio"]
    B --> C["POST Create"]
    C --> D{"ModelState válido?"}
    D -- "não" --> B
    D -- "sim" --> E["AnyAsync duplicidade"]
    E --> F{"duplicado?"}
    F -- "sim" --> B
    F -- "não" --> G["SaveChanges"]
    G --> H{"23505?"}
    H -- "sim" --> B
    H -- "não" --> I["TempData Sucesso + RedirectToAction Index"]
```

```mermaid
flowchart TD
    A["POST DeleteConfirmed"] --> B{"é o próprio usuário?"}
    B -- "sim" --> C["TempData Erro + Index"]
    B -- "não" --> D{"papel no banco ainda é Admin?"}
    D -- "não" --> E["Forbid() → 302 acesso negado"]
    D -- "sim" --> F{"tem agendamentos?"}
    F -- "sim" --> G["TempData Erro: vínculo + Index"]
    F -- "não" --> H["DELETE"]
    H --> I{"23503?"}
    I -- "sim" --> G
    I -- "não" --> J["TempData Sucesso + Index"]
```

---

## 7. Tabela de decisões

| Problema | Decisão | Alternativa descartada | Trade-off |
|---|---|---|---|
| Não vazar `SenhaHash` | `UsuarioFormVM` | usar `Usuario` + `[BindNever]` | um VM a mais para manter |
| Evitar `Id` forjado | `[Bind]` explícito | DTO por operação | lista de campos precisa ser mantida |
| Duplicidade | `AnyAsync` + índice único + `23505` | só checar no app | duas camadas, mas sem 500 |
| Exclusão com histórico | FK `Restrict` + `23503` | `Cascade` | exige exclusão manual/consistente |
| Último Admin | contagem de Admins no Edit | confiar na UI | consulta extra por edição |
| Claim obsoleto no DELETE | reler papel no banco | confiar no cookie | protege só esse caminho |

---

## Resumo em 5 pontos

1. `UsuariosController` é Admin por classe; `LaboratoriosController` é `[Authorize]` com escrita Admin por ação.
2. `UsuarioFormVM` existe para o formulário não ter acesso a `SenhaHash` e para a senha ser opcional no Edit.
3. `[Bind]` limita os campos aceitos em laboratórios; o `id` da rota é a fonte de verdade e é comparado com `model.Id`.
4. Duplicidade é checada com `AnyAsync` e garantida pelo índice único; violação `23505` vira erro de `ModelState`, nunca 500.
5. Exclusão é bloqueada por `Restrict`/`23503` com a mensagem exata de vínculo, e há regras explícitas para autoexclusão, último Admin e claim obsoleto.

## Arquivos para abrir

- `LaboratHora.Web/Controllers/UsuariosController.cs` — CRUD, normalização, duplicidade, regras de Admin.
- `LaboratHora.Web/Controllers/LaboratoriosController.cs` — `[Bind]`, duplicidade de `Numero`, bloqueio de exclusão.
- `LaboratHora.Web/ViewModels/UsuarioFormVM.cs` — campos e validação do formulário.
- `LaboratHora.Web/Data/DbUpdateExceptionExtensions.cs` — tradução de `23505`/`23503`.
- `LaboratHora.Web/Data/AppDbContext.cs` — índices únicos e `DeleteBehavior.Restrict`.
- `LaboratHora.Web/Views/Usuarios/` e `Views/Laboratorios/` — formulários, confirmação e botões condicionais.
- Documentos relacionados: [`01-visao-geral-e-arquitetura.md`](01-visao-geral-e-arquitetura.md), [`08-ui-ux-e-fluxos.md`](08-ui-ux-e-fluxos.md), [`10-mapa-de-arquivos.md`](10-mapa-de-arquivos.md), [`03-modelo-de-dados-e-ef-core.md`](03-modelo-de-dados-e-ef-core.md), [`04-autenticacao-e-autorizacao.md`](04-autenticacao-e-autorizacao.md), [índice](README.md).
