# 06 — Agendamentos: conflito, cancelamento e persistência

O agendamento é a única regra de negócio "de verdade" do LaboratHora. Quase tudo o que o professor vai perguntar está aqui: como o conflito é calculado, por que a regra vive no service, o que acontece se o e-mail falhar e por que cancelar não apaga o registro.

## O que você deve saber ao final

- O que cada campo de `Agendamento`, `StatusAgendamento`, `AgendamentoFormVM` e `CancelamentoVM` representa.
- Por que `AgendamentoService` concentra as regras e o controller só orquestra HTTP.
- Como a sobreposição estrita funciona, com exemplos de horários encostados, sobrepostos, contidos e contendo.
- Por que o registro é salvo **antes** do e-mail e o que muda quando o envio falha.
- Como o cancelamento autoriza dono/Admin, exige justificativa e envia e-mail.
- Quais são as corridas e dependências de fuso que o projeto ainda não resolve.

---

## 1. Modelo e ViewModels

| Tipo | Campos relevantes | Arquivo |
|---|---|---|
| `Agendamento` | `UsuarioId`, `LaboratorioId`, `Data` (`DateOnly`), `HoraInicio`/`HoraFim` (`TimeOnly`), `Motivo`, `Status`, `JustificativaCancelamento?`, `CriadoEm` | `LaboratHora.Web/Models/Agendamento.cs:7-38` |
| `StatusAgendamento` | `Confirmado = 1`, `Cancelado = 2` | `LaboratHora.Web/Models/StatusAgendamento.cs:3-7` |
| `AgendamentoFormVM` | `LaboratorioId?`, `Data?`, `HoraInicio?`, `HoraFim?`, `Motivo` | `LaboratHora.Web/ViewModels/AgendamentoFormVM.cs:7-29` |
| `CancelamentoVM` | `AgendamentoId`, `Agendamento?` (só exibição), `Justificativa` | `LaboratHora.Web/ViewModels/CancelamentoVM.cs:9-19` |
| `Resultado` | `Sucesso`, `Erro?`, `NaoAutorizado`, `EmailFalhou` | `LaboratHora.Web/Services/AgendamentoService.cs:8-12` |

**Por que `DateOnly`/`TimeOnly`?** O domínio é "dia + faixa de horário", sem fuso. `DateOnly` mapeia para `date` e `TimeOnly` para `time without time zone` (`Migrations/20261204231458_Inicial.cs:55-57`), o que evita o clássico bug de horário deslocado por UTC. **Trade-off:** a comparação com "agora" ainda precisa converter para `DateTime` e depende do fuso do servidor — ver limitações.

**Por que `AgendamentoFormVM` não tem `UsuarioId`?** Porque o dono nunca vem do formulário: vem do claim (`AgendamentosController.cs:90-94`). Um campo escondido seria overposting esperando acontecer.

**Por que `CancelamentoVM.Agendamento` tem `[ValidateNever]`?** (`CancelamentoVM.cs:12-13`) — é um objeto preenchido pelo controller só para exibir o resumo; não deve participar da validação do POST.

---

## 2. `AgendamentoService`: a regra fora do controller

O service recebe `AppDbContext`, `IEmailService` e `ILogger<AgendamentoService>` (`AgendamentoService.cs:16-28`) e expõe `CriarAsync`/`CancelarAsync`. O controller injeta o service e o `AppDbContext` (`AgendamentosController.cs:21-28`).

**Por quê:** a regra "não pode haver sobreposição; salve antes de enviar e-mail" não é HTTP. Se ela ficasse no controller, não poderia ser reutilizada (ex.: um job futuro, uma importação) e ficaria misturada com `TempData`, `Forbid` e `ModelState`. O SPEC §4 pede explicitamente que as regras fiquem no service.

**Alternativa descartada:** um `LaboratorioService`, um `Repository` ou `UnitOfWork`. O `DbContext` já é o unit of work e o repositório; criar camadas que só repassam chamadas foi proibido no `SPEC.md` §0 porque o aluno precisa explicar cada arquivo.

**Trade-off:** o service recebe uma entidade `Agendamento` já montada e devolve `Resultado` em vez de lançar exceção. Isso mantém o fluxo normal barato e previsível, mas significa que o controller precisa traduzir `Resultado.Erro` para `ModelState` manualmente (`AgendamentosController.cs:103-110`, `:189-196`).

---

## 3. Criação: validações em ordem

```csharp
// LaboratHora.Web/Services/AgendamentoService.cs:32-63 (resumido)
if (novo.HoraFim <= novo.HoraInicio)
    return new Resultado(false, "O horário de fim deve ser depois do horário de início.");

if (novo.Data.ToDateTime(novo.HoraInicio) < DateTime.Now)
    return new Resultado(false, "O início do agendamento não pode estar no passado.");

var conflito = await _context.Agendamentos.AsNoTracking()
    .Where(a => a.LaboratorioId == novo.LaboratorioId
                && a.Data == novo.Data
                && a.Status == StatusAgendamento.Confirmado
                && novo.HoraInicio < a.HoraFim
                && novo.HoraFim > a.HoraInicio)
    ...
```

| # | Regra | Mensagem | Linha |
|---|---|---|---|
| 1 | `HoraFim > HoraInicio` | “O horário de fim deve ser depois do horário de início.” | `:32-35` |
| 2 | início não pode estar no passado | “O início do agendamento não pode estar no passado.” | `:37-40` |
| 3 | laboratório existe | “Laboratório inválido.” (no controller) | `AgendamentosController.cs:78-82` |
| 4 | sem sobreposição com `Confirmado` | “Laboratório já reservado nesse horário (HH:mm–HH:mm por Fulano).” | `:42-63` |

### A sobreposição estrita

A condição é `novo.HoraInicio < existente.HoraFim && novo.HoraFim > existente.HoraInicio`. Os dois `<`/`>` (e não `<=`/`>=`) são o que permite horários **encostados**. Considerando um agendamento existente `10:00–11:00`:

| Novo intervalo | Cálculo | Resultado |
|---|---|---|
| `11:00–12:00` (encostado depois) | `11:00 < 11:00` é falso | **permitido** |
| `09:00–10:00` (encostado antes) | `10:00 > 10:00` é falso | **permitido** |
| `10:30–11:30` (sobreposto) | `10:30 < 11:00` e `11:30 > 10:00` | **conflito** |
| `10:15–10:45` (contido) | `10:15 < 11:00` e `10:45 > 10:00` | **conflito** |
| `09:00–12:00` (contendo) | `09:00 < 11:00` e `12:00 > 10:00` | **conflito** |

```mermaid
flowchart LR
    A["Existente 10:00-11:00"] --- B["Novo 11:00-12:00: permitido"]
    A --- C["Novo 10:30-11:30: conflito"]
    A --- D["Novo 09:00-12:00: conflito"]
```

**Só `Confirmado` bloqueia:** o filtro `a.Status == StatusAgendamento.Confirmado` (`:46`) garante que um agendamento cancelado libera o horário. Esse é um requisito de revisão explícito no plano.

**A mensagem:** usa interpolação com formatos `HH:mm` e o caractere `\u2013` (en dash), produzindo algo como `Laboratório já reservado nesse horário (10:00–11:00 por Fulano).` (`:61-62`). O nome vem de `a.Usuario!.Nome` no `Select` (`:53`), então a consulta já traz o dado sem `Include`.

**Por que não há validação de `Data` futura no service e sim do início?** Porque um agendamento no mesmo dia com hora já passada também deve ser recusado; comparar `Data.ToDateTime(HoraInicio)` cobre os dois casos.

---

## 4. Salvar antes de enviar

```csharp
// LaboratHora.Web/Services/AgendamentoService.cs:65-79 (resumido)
novo.Status = StatusAgendamento.Confirmado;
novo.CriadoEm = DateTime.UtcNow;
_context.Agendamentos.Add(novo);
await _context.SaveChangesAsync();

var salvo = await _context.Agendamentos.AsNoTracking()
    .Include(a => a.Usuario).Include(a => a.Laboratorio)
    .FirstAsync(a => a.Id == novo.Id);

return await EnviarEmailAsync(salvo.Usuario!.Email,
    "Agendamento confirmado — LaboratHora", MontarHtmlConfirmacao(salvo));
```

A ordem é deliberada: **persistir primeiro, notificar depois**. O service recarrega o agendamento com `Usuario` e `Laboratorio` para montar o HTML com dados completos. `EnviarEmailAsync` captura qualquer exceção, loga e devolve `Resultado(true, EmailFalhou: true)` (`:131-144`). O agendamento **nunca é desfeito** — não há `Delete` nem rollback no caminho de falha.

**Por quê:** e-mail é um efeito externo e não confiável. Se a ordem fosse "enviar e depois salvar", uma falha no Resend perderia a reserva; se fosse transação com o envio, o banco ficaria preso a latência de rede. O SPEC §4.3 fixa essa regra.

**Trade-off:** o usuário espera a chamada HTTP do Resend antes de receber o redirect. Sem chave, a exceção é imediata; com chave e rede lenta, a requisição fica mais lenta. A alternativa (fila/background job) foi descartada no §0 por complexidade.

---

## 5. Cancelamento

```csharp
// LaboratHora.Web/Services/AgendamentoService.cs:89-128 (resumido)
justificativa = (justificativa ?? string.Empty).Trim();
if (justificativa.Length < 5)
    return new Resultado(false, "A justificativa deve ter pelo menos 5 caracteres.");
if (justificativa.Length > 300)
    return new Resultado(false, "A justificativa deve ter no máximo 300 caracteres.");

var agendamento = await _context.Agendamentos
    .Include(a => a.Usuario).Include(a => a.Laboratorio)
    .FirstOrDefaultAsync(a => a.Id == agendamentoId);
if (agendamento is null) return new Resultado(false, "Agendamento não encontrado.");
if (!isAdmin && agendamento.UsuarioId != usuarioId)
    return new Resultado(false, NaoAutorizado: true);
if (agendamento.Status == StatusAgendamento.Cancelado)
    return new Resultado(false, "Este agendamento já está cancelado.");

agendamento.Status = StatusAgendamento.Cancelado;
agendamento.JustificativaCancelamento = justificativa;
await _context.SaveChangesAsync();
```

| Regra | Detalhe | Linha |
|---|---|---|
| Justificativa mínima | 5 caracteres após `Trim()` | `:89-94` |
| Justificativa máxima | 300 (também no `StringLength` do VM) | `:96-99` |
| Dono ou Admin | `!isAdmin && agendamento.UsuarioId != usuarioId` → `NaoAutorizado` | `:111-114` |
| Já cancelado | recusa com mensagem própria | `:116-119` |
| Não apaga | só muda `Status` e grava a justificativa | `:121-123` |
| E-mail | inclui justificativa e quem cancelou | `:125-128` e `:167-189` |

**Por que não apagar?** Histórico e auditoria: o cancelamento libera o horário (porque só `Confirmado` bloqueia), mas o registro continua visível na listagem com badge vermelho. Apagar também quebraria a expectativa de "o que aconteceu com a reserva do Fulano".

**Quem cancelou:** o service recebe `usuarioNome` do controller (`User.Identity?.Name`, `AgendamentosController.cs:180`) e o template renderiza "Cancelado por: ..." (`AgendamentoService.cs:186`). Se um Admin cancela em nome de outro, o e-mail mostra o Admin.

**HTML e codificação:** todos os valores passam por `WebUtility.HtmlEncode` antes de entrar no template (`:148-150`, `:169-173`). Sem isso, um `Motivo` com `<script>` viraria HTML no e-mail. O template usa raw string interpolada (`$"""..."""`).

---

## 6. `AgendamentosController`

| Membro | Comportamento | Linha |
|---|---|---|
| Classe | `[Authorize]` — qualquer usuário logado | `:12` |
| `Index(DateOnly? data, int? laboratorioId)` | filtros por querystring; sem `data`, mostra de hoje em diante | `:30-63` |
| `Create()` GET | carrega laboratórios e sugere a data de hoje | `:65-72` |
| `Create(AgendamentoFormVM)` POST | valida laboratório, monta entidade com `UsuarioId` do claim | `:74-117` |
| `Cancelar(int id)` GET | carrega, checa permissão, recusa já cancelado | `:119-143` |
| `Cancelar(int id, CancelamentoVM)` POST | compara ids, checa permissão, chama o service | `:145-203` |
| `PodeCancelar` | `User.IsInRole("Admin") || agendamento.UsuarioId == UsuarioAtualId` | `:208-209` |

**Filtro padrão "hoje em diante":** quando `data` não vem, o controller usa `DateOnly.FromDateTime(DateTime.Today)` e filtra `a.Data >= hoje` (`:38-42`). Isso evita abrir a tela num histórico infinito. Quando o usuário filtra uma data específica, mostra só aquele dia (`:34-37`).

**`Create` sempre no nome do usuário logado:** o POST ignora qualquer `UsuarioId` do corpo e usa o claim (`:90-94`, `:205-206`). O Admin também cria para si — não existe "agendar em nome de outro" no escopo.

**`Forbid()` em dois níveis:** o controller chama `PodeCancelar` antes de renderizar e antes de processar (`:127-130`, `:160-163`), e o service repete a checagem (`:111-114`), devolvendo `NaoAutorizado`, que o controller converte em `Forbid()` (`:184-187`). A duplicação é intencional: o controller protege a UI; o service protege a regra se for chamado por outro caminho.

**`TempData`:** sucesso/aviso são escolhidos pelo `EmailFalhou` (`:112-116`, `:198-202`). `Aviso` vira alerta amarelo no layout, `Sucesso` verde.

---

## 7. Views

| View | O que mostra | Linha |
|---|---|---|
| `Views/Agendamentos/Index.cshtml` | filtros GET, tabela, badge verde/vermelho, botão Cancelar condicional | `:17-38`, `:62`, `:70-77`, `:80-84` |
| `Views/Agendamentos/Create.cshtml` | select de laboratório, `date`, dois `time`, motivo | `:14-54` |
| `Views/Agendamentos/Cancelar.cshtml` | aviso de que não exclui, resumo em `<dl>`, textarea de justificativa | `:11-13`, `:17-37`, `:39-54` |

O botão Cancelar só aparece se `Status == Confirmado && podeCancelar` (`Index.cshtml:80-84`), mas isso é **UX**: acessar `/Agendamentos/Cancelar/{id}` de outro usuário é barrado no controller com `Forbid()` (o cookie handler redireciona 302 para `/Account/AcessoNegado`). O badge usa `bg-success`/`bg-danger` (`:70-77`), e o horário é formatado com en dash (`:66`).

---

## 8. Limitações honestas

**Limitação atual — corrida *check-then-insert*.** Dois usuários podem consultar ao mesmo tempo, ambos verem "sem conflito" e ambos inserirem. Não há constraint de exclusão no Postgres nem transação `Serializable`. O banco aceita as duas reservas sobrepostas.

**Como seria em produção:** uma *exclusion constraint* do PostgreSQL com `tstzrange`/`daterange` (extensão `btree_gist`) por laboratório, ou uma transação com isolamento serializável e retry; alternativamente, um token de concorrência otimista. A constraint é a única garantia real sob concorrência.

**Limitação atual — fuso.** `DateTime.Now`/`DateTime.Today` (`AgendamentoService.cs:37`, `AgendamentosController.cs:40`, `:70`) usam o fuso do servidor. Um servidor em UTC e usuários em UTC-3 julgam "passado" e "hoje" de forma diferente.

**Como seria em produção:** injetar `TimeProvider`/`IClock`, definir o fuso institucional (`America/Sao_Paulo`) e converter explicitamente; manter `DateOnly`/`TimeOnly` como estão.

**Limitação atual — duplo cancelamento concorrente.** Duas requisições de cancelamento leem `Confirmado`, ambas passam pela checagem e ambas salvam. O resultado visual é o mesmo (cancelado), mas dois e-mails podem sair. **Como seria em produção:** `UPDATE ... WHERE Status = Confirmado` com verificação de linhas afetadas, ou token de concorrência.

**Limitação atual — e-mail fora de transação.** Se o processo cair entre `SaveChanges` e o envio, o agendamento existe e o e-mail não sai, sem retry. **Como seria em produção:** *outbox pattern* com um worker.

## Resumo em 5 pontos

1. A regra vive em `AgendamentoService`, que recebe `DbContext`, `IEmailService` e `ILogger` e devolve `Resultado` sem exceções de fluxo.
2. O conflito usa sobreposição estrita (`<`/`>`), então horários encostados passam; só `Confirmado` bloqueia.
3. A ordem é salvar → recarregar com navegações → tentar e-mail; falha de e-mail vira `EmailFalhou` + log + `TempData["Aviso"]`, sem desfazer nada.
4. Cancelar exige justificativa ≥ 5, autoriza dono/Admin com `Forbid()`, recusa duplo cancelamento e não apaga o registro.
5. As lacunas são concorrência (sem constraint de exclusão), fuso (`DateTime.Now/Today`) e duplo cancelamento concorrente.

## Arquivos para abrir

- `LaboratHora.Web/Services/AgendamentoService.cs` — cria, cancela, monta e-mails.
- `LaboratHora.Web/Controllers/AgendamentosController.cs` — rotas, filtros, autorização e `TempData`.
- `LaboratHora.Web/Models/Agendamento.cs` e `StatusAgendamento.cs` — domínio.
- `LaboratHora.Web/ViewModels/AgendamentoFormVM.cs` e `CancelamentoVM.cs` — formulários.
- `LaboratHora.Web/Views/Agendamentos/{Index,Create,Cancelar}.cshtml` — telas.
- Documentos relacionados: [`05-cruds-e-integridade.md`](05-cruds-e-integridade.md), [`07-email-resend-e-falhas.md`](07-email-resend-e-falhas.md), [`08-ui-ux-e-fluxos.md`](08-ui-ux-e-fluxos.md), [`09-guia-de-apresentacao.md`](09-guia-de-apresentacao.md), [índice](README.md).
