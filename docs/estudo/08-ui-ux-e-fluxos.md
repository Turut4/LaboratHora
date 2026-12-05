# 08 — UI, Razor, navegação e experiência

O LabAgenda não tem front-end separado: as telas são Razor (`.cshtml`) renderizadas no servidor, com Bootstrap 5 local. Este documento explica o layout, os alertas, a validação em duas camadas, a matriz de acesso e o caminho que cada papel percorre.

## O que você deve saber ao final

- Como o `_Layout.cshtml` monta navbar, links por papel, nome do usuário e logout.
- Como Razor transforma `asp-for`, `asp-action` e `asp-validation-*` em HTML.
- Por que a validação acontece no cliente **e** no servidor.
- Como `TempData` sobrevive ao redirect e por que o alerta aparece uma vez.
- A matriz de acesso (anônimo, Professor, Admin) e por que esconder botão não é autorização.
- O que foi feito de responsividade/acessibilidade e o que não foi testado.

---

## 1. O layout

`LabAgenda.Web/Views/Shared/_Layout.cshtml` é a única página "comum". Ele define `lang="pt-BR"`, viewport e os assets (`:1-11`), a navbar (`:13-61`), a área de alertas (`:62-83`), o `RenderBody` (`:84-86`) e os scripts (`:94-97`).

| Área | Comportamento | Linha |
|---|---|---|
| Navbar | `navbar-expand-sm` + botão `navbar-toggler` com `aria-label` | `:14-21` |
| Links autenticados | Agendamentos e Laboratórios | `:23-30` |
| Link de Admin | Usuários, só se `User.IsInRole("Admin")` | `:31-36` |
| Usuário logado | `@User.Identity.Name` + botão Sair (form POST) | `:40-49` |
| Anônimo | link Entrar | `:51-56` |
| Alertas | `Sucesso` verde, `Erro` vermelho, `Aviso` amarelo | `:63-83` |
| Scripts | jQuery, bundle do Bootstrap, `site.js`, seção `Scripts` | `:94-97` |

**Por que o logout é POST?** Porque encerrar sessão muda estado. Um GET poderia ser disparado por prefetch, imagem ou link de terceiro. O formulário usa `asp-controller`/`asp-action` com `method="post"` (`:46-48`); o FormTagHelper adiciona o token antiforgery automaticamente, e a ação exige `[ValidateAntiForgeryToken]` (`AccountController.cs:91-97`).

**Por que os links são condicionais?** Para não oferecer uma porta que leva a acesso negado. Mas a proteção real está nos controllers (`[Authorize(Roles = "Admin")]`); o `@if` é apenas UX. O SPEC §5 diz isso explicitamente.

---

## 2. Bootstrap 5 e responsividade

O projeto usa o Bootstrap que veio no template, servido localmente em `wwwroot/lib` (`_Layout.cshtml:8`), sem CDN. Vantagem: a demo funciona sem internet. **Trade-off:** atualizar Bootstrap exige atualizar os arquivos locais.

| Recurso | Onde | Efeito |
|---|---|---|
| `table-responsive` | `Views/Agendamentos/Index.cshtml:46`; `Views/Usuarios/Index.cshtml:18`; `Views/Laboratorios/Index.cshtml:20` | tabela rola horizontalmente em telas estreitas |
| Grid `col-12 col-sm-*` | `Views/Agendamentos/Index.cshtml:18-33`; `Create.cshtml:29-46` | filtros e horários empilham no celular |
| `d-flex flex-wrap` | cabeçalhos de listagem (`Index.cshtml:12`) | título e botão não se sobrepõem |
| `navbar-expand-sm` | `_Layout.cshtml:14` | menu colapsa abaixo de `sm` |
| `text-nowrap` | colunas de data/hora (`Index.cshtml:64-68`) | evita quebra feia em datas |

**Limitação atual:** não houve teste visual em dispositivo real nem em navegadores além do usado no desenvolvimento. O que se pode afirmar é que as classes responsivas do Bootstrap estão aplicadas; a verificação é manual, redimensionando a janela.

**Como seria em produção:** teste em viewports reais (DevTools e um celular), contraste AA, navegação por teclado e leitor de tela.

---

## 3. Razor: o que vira HTML

Razor é o motor de templates do ASP.NET Core: ele executa C# no servidor e emite HTML. Um `asp-for` não é JavaScript; é um Tag Helper que gera `id`, `name` e `value` corretos.

```cshtml
@* LabAgenda.Web/Views/Agendamentos/Create.cshtml:30-45 (resumido) *@
<div class="col-12 col-md-4 mb-3">
    <label asp-for="Data" class="form-label"></label>
    <input asp-for="Data" type="date" class="form-control" />
    <span asp-validation-for="Data" class="text-danger"></span>
</div>
...
<input asp-for="HoraInicio" type="time" class="form-control" />
```

O Tag Helper liga o input à propriedade `Data` do `AgendamentoFormVM`, gera o `name="Data"` que o binder espera e aplica os atributos de validação (`data-val`, `data-val-required`). É por isso que `DateOnly?` e `TimeOnly?` fazem binding com `<input type="date">` e `<input type="time">` sem conversão manual.

`@model` no topo define o tipo (`Create.cshtml:1`), `@using` globais vêm de `Views/_ViewImports.cshtml:1-4`, e `asp-action`/`asp-route-id` geram URLs a partir das rotas — não há URL escrita à mão nas views, o que evita link quebrado ao renomear ação.

---

## 4. Validação em duas camadas

| Camada | Como | Onde |
|---|---|---|
| Cliente | jQuery Validation + unobtrusive | `Views/Shared/_ValidationScriptsPartial.cshtml:1-2`, incluído na seção `Scripts` de cada formulário |
| Servidor | Data Annotations + `ModelState` | ViewModels (`UsuarioFormVM`, `AgendamentoFormVM`, `CancelamentoVM`) e controllers |

O partial carrega `jquery.validate` e `jquery.validate.unobtrusive`. Sem ele, os atributos `data-val-*` não fazem nada e o usuário só descobre o erro depois do POST. Com ele, o formulário bloqueia antes de enviar.

**Por que manter a validação do servidor mesmo assim?** Porque JavaScript pode ser desligado e requisições podem ser forjadas. O cliente é conveniência; o servidor é a regra. Exemplos: senha obrigatória no Create é checada no controller (`UsuariosController.cs:55-62`), e a justificativa mínima é checada no service (`AgendamentoService.cs:89-94`).

**`asp-validation-summary="ModelOnly"`:** mostra apenas erros globais (não ligados a um campo), como a mensagem de conflito de horário ou “E-mail ou senha inválidos.” (`Views/Agendamentos/Create.cshtml:12`, `Views/Account/Login.cshtml:13`). Erros de campo aparecem no `asp-validation-for` ao lado do input. Essa separação evita duplicar a mesma mensagem.

**Exceção deliberada:** no Create de usuário, o input de senha recebe `data-val-required` manualmente (`Views/Usuarios/Create.cshtml:39-40`), porque o ViewModel permite senha nula (para o Edit). Sem esse ajuste, o cliente não saberia que a senha é obrigatória só naquela tela.

---

## 5. `TempData` e os alertas

`TempData` é um armazenamento de curta duração (por padrão, cookie) que sobrevive **exatamente um redirect**. O controller grava `TempData["Sucesso"]`, `TempData["Erro"]` ou `TempData["Aviso"]` e devolve `RedirectToAction`; a próxima requisição lê e o layout renderiza. Ao ler, o valor é consumido — por isso o alerta não reaparece ao atualizar a página.

```csharp
// LabAgenda.Web/Controllers/AgendamentosController.cs:112-116
TempData[resultado.EmailFalhou ? "Aviso" : "Sucesso"] = resultado.EmailFalhou
    ? MensagemEmailFalhou
    : "Agendamento criado com sucesso.";

return RedirectToAction(nameof(Index));
```

| Chave | Classe Bootstrap | Uso |
|---|---|---|
| `Sucesso` | `alert-success` | create/edit/delete concluídos |
| `Erro` | `alert-danger` | vínculo de exclusão, já cancelado, autoexclusão |
| `Aviso` | `alert-warning` | operação concluída, mas e-mail falhou |

**Por que não `ViewBag`?** Porque o redirect perde o `ViewBag`. `TempData` é o mecanismo feito para a mensagem atravessar o redirect (padrão POST-Redirect-GET).

---

## 6. Matriz de rotas e acesso

| Rota | Anônimo | Professor | Admin |
|---|---|---|---|
| `/` | landing com “Entrar” | redirect para `/Agendamentos` | redirect para `/Agendamentos` |
| `/Account/Login` | formulário | redirect para Home | redirect para Home |
| `/Account/AcessoNegado` | página de acesso negado (200; o handler redireciona para cá) | idem | idem |
| `/Agendamentos` | redirect para Login | lista tudo | lista tudo |
| `/Agendamentos/Create` | redirect para Login | cria em nome próprio | cria em nome próprio |
| `/Agendamentos/Cancelar/{id}` | redirect para Login | só os próprios (senão acesso negado) | qualquer um |
| `/Laboratorios` e `/Details` | redirect para Login | vê | vê |
| `/Laboratorios/Create|Edit|Delete` | redirect para Login | acesso negado | permite |
| `/Usuarios` e ações | redirect para Login | acesso negado | permite |

Fonte: `[Authorize]`/`[Authorize(Roles = "Admin")]` nos controllers e `PodeCancelar` (`AgendamentosController.cs:208-209`). A landing é `HomeController.Index` (`:9-17`).

```mermaid
flowchart TD
    A["Anônimo em /"] --> B["Landing + Entrar"]
    B --> C["Login"]
    C --> D{"Papel"}
    D -- "Professor" --> E["Agendamentos: lista e cria"]
    E --> F["Cancelar só os próprios"]
    D -- "Admin" --> G["Agendamentos + Laboratórios"]
    G --> H["Usuários: CRUD"]
    G --> I["Laboratórios: CRUD"]
    G --> J["Cancelar qualquer agendamento"]
```

---

## 7. Home, erro e limpeza do template

- **Home anônima:** landing com título, explicação de que não há cadastro público e botão Entrar (`Views/Home/Index.cshtml:5-12`).
- **Home autenticada:** `HomeController.Index` redireciona para `Agendamentos` (`HomeController.cs:11-14`). Assim o usuário logado nunca vê a landing.
- **Erro em pt-BR:** `Views/Shared/Error.cshtml:6-16` mostra “Ocorreu um erro ao processar a solicitação.” e o ID da requisição quando disponível. Em produção o pipeline usa `UseExceptionHandler("/Home/Error")` (`Program.cs:27-31`).
- **Privacy removida:** não existe `Views/Home/Privacy.cshtml` no projeto, atendendo ao critério de “sem código morto do template” (`SPEC.md` §10). O footer foi mantido simples (`_Layout.cshtml:89-93`).

**Acessibilidade básica presente:** `lang="pt-BR"`, `viewport`, `aria-label` no toggler e nos botões de fechar alerta, `role="alert"` nos alertas, `<th scope="col">` nas tabelas, labels associados via `asp-for`.

**Limitação atual:** não há auditoria formal de acessibilidade (contraste, foco, leitor de tela) nem teste em dispositivo real. **Como seria em produção:** rodar axe/Lighthouse, testar teclado e contraste, e validar com usuários.

---

## Resumo em 5 pontos

1. `_Layout.cshtml` centraliza navbar responsiva, links por papel, nome do usuário, logout POST e os três alertas.
2. Razor/Tag Helpers geram HTML e URLs a partir do modelo e das rotas; `DateOnly`/`TimeOnly` viram `date`/`time` sem código extra.
3. A validação é cliente (jQuery unobtrusive) **e** servidor (Data Annotations + `ModelState`); esconder botão é só UX.
4. `TempData` atravessa o redirect POST-Redirect-GET e é consumido na leitura, exibindo o alerta uma única vez.
5. A matriz de acesso é garantida nos controllers; responsividade usa Bootstrap local, mas não houve teste em dispositivo real.

## Arquivos para abrir

- `LabAgenda.Web/Views/Shared/_Layout.cshtml` — navbar, alertas, scripts.
- `LabAgenda.Web/Views/Shared/_ValidationScriptsPartial.cshtml` — validação client-side.
- `LabAgenda.Web/Views/Agendamentos/Index.cshtml` — tabela, filtros, badges, botão condicional.
- `LabAgenda.Web/Views/Home/Index.cshtml` e `Views/Shared/Error.cshtml` — landing e erro.
- `LabAgenda.Web/Views/_ViewImports.cshtml` — `@using` e Tag Helpers.
- `LabAgenda.Web/wwwroot/css/site.css` — ajustes locais de estilo.
- Documentos relacionados: [`01-visao-geral-e-arquitetura.md`](01-visao-geral-e-arquitetura.md), [`04-autenticacao-e-autorizacao.md`](04-autenticacao-e-autorizacao.md), [`05-cruds-e-integridade.md`](05-cruds-e-integridade.md), [`06-agendamentos-conflito-e-cancelamento.md`](06-agendamentos-conflito-e-cancelamento.md), [`09-guia-de-apresentacao.md`](09-guia-de-apresentacao.md), [índice](README.md).
