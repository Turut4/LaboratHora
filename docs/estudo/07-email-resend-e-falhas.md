# 07 — E-mail com Resend e tratamento de falhas

O LaboratHora envia dois e-mails: confirmação ao criar um agendamento e aviso de cancelamento. O envio é feito por HTTP puro contra a API do Resend, sem SDK, e **nunca** pode desfazer uma reserva já salva. Este documento explica o contrato, a configuração, os templates e o que acontece quando não há chave.

## O que você deve saber ao final

- Qual é o contrato de `IEmailService` e por que ele existe.
- Como o `HttpClient` tipado é registrado e por que isso importa.
- Onde ficam `Resend:ApiKey` e `Resend:From` e por que a chave não vai para o Git.
- Qual payload exato é enviado para `https://api.resend.com/emails`.
- O que acontece sem chave, com chave inválida e com erro HTTP.
- Por que o fluxo é "salvar antes de enviar" e como o aviso chega ao usuário.
- A limitação de domínio verificado do Resend e como demonstrar mesmo assim.
- Por que não há fila/background job e qual é o trade-off.

---

## 1. Contrato e implementação

```csharp
// LaboratHora.Web/Services/IEmailService.cs
public interface IEmailService
{
    Task EnviarAsync(string para, string assunto, string html);
}
```

A interface tem um método só. Isso permite que `AgendamentoService` dependa de uma abstração e não saiba que o provedor é o Resend — trocar de provedor ou criar um fake para teste não exige tocar na regra de negócio.

Implementação: `LaboratHora.Web/Services/ResendEmailService.cs:6-55`.

| Elemento | Valor | Linha |
|---|---|---|
| Endpoint | `https://api.resend.com/emails` | `:8` |
| Dependências | `HttpClient`, `IConfiguration`, `ILogger<ResendEmailService>` | `:10-22` |
| Chave | `Resend:ApiKey` | `:26` |
| Remetente | `Resend:From`, fallback `LaboratHora <onboarding@resend.dev>` | `:36` |
| Autenticação | header `Authorization: Bearer {apiKey}` | `:39` |
| Corpo | `from`, `to` (array), `subject`, `html` | `:40-46` |
| Erro HTTP | `HttpRequestException` com status e corpo | `:48-54` |

**Por que `HttpClient` tipado?** `builder.Services.AddHttpClient<IEmailService, ResendEmailService>()` (`LaboratHora.Web/Program.cs:13`) registra o serviço com um `HttpClient` gerenciado pelo `IHttpClientFactory`. Isso evita o problema clássico de criar `new HttpClient()` por chamada (esgotamento de sockets) e centraliza timeout/handler. A alternativa — instanciar `HttpClient` dentro do service — funcionaria na demo, mas é o tipo de erro que um professor cobra.

**Por que o service é `Scoped`?** `AgendamentoService` é registrado como `Scoped` (`Program.cs:14`) e depende de `IEmailService`; o `AddHttpClient` registra o cliente tipado como transiente, compatível com o escopo por requisição. `IConfiguration` e `ILogger` são singleton, então não há ciclo.

---

## 2. Configuração e segredos

`LaboratHora.Web/appsettings.json:5-8`:

```json
"Resend": {
  "ApiKey": "",
  "From": "LaboratHora <onboarding@resend.dev>"
}
```

O arquivo vai para o Git **sem segredo**: `ApiKey` vazia. Em desenvolvimento a chave entra por user-secrets, como no `README.md:57-64`:

```bash
dotnet user-secrets set "Resend:ApiKey" "re_sua_chave_aqui" --project LaboratHora.Web
```

| Ambiente | Onde a chave deveria ficar | Por quê |
|---|---|---|
| Desenvolvimento | user-secrets (`UserSecretsId` em `LaboratHora.Web.csproj:7`) | fora do repositório, por máquina |
| Produção | variável de ambiente | o provedor injeta sem versionar |
| Repositório | nunca | vazamento de credencial |

**Alternativa descartada:** colocar a chave no `appsettings.Development.json`. Funciona, mas é fácil commitar por engano; user-secrets é o mecanismo pensado para isso.

**Trade-off:** `Resend:From` fica no `appsettings.json` porque não é segredo e o valor padrão (`onboarding@resend.dev`) é o único remetente permitido sem domínio verificado.

---

## 3. O payload e o tratamento de erro

```csharp
// LaboratHora.Web/Services/ResendEmailService.cs:26-54 (resumido)
var apiKey = _configuration["Resend:ApiKey"];
if (string.IsNullOrWhiteSpace(apiKey))
{
    _logger.LogWarning("Resend:ApiKey não está configurada; ...");
    throw new InvalidOperationException("Resend:ApiKey não está configurada. ...");
}

var from = _configuration["Resend:From"] ?? "LaboratHora <onboarding@resend.dev>";
using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
request.Content = JsonContent.Create(new { from, to = new[] { para }, subject = assunto, html });

using var response = await _httpClient.SendAsync(request);
if (!response.IsSuccessStatusCode)
{
    var corpo = await response.Content.ReadAsStringAsync();
    throw new HttpRequestException($"Falha ao enviar e-mail pelo Resend (HTTP {(int)response.StatusCode}): {corpo}");
}
```

O `JsonContent.Create` com tipo anônimo serializa em camelCase (`from`, `to`, `subject`, `html`), exatamente o formato que a API espera. `to` é um array de um destinatário. Não há `reply_to`, anexos ou tags — o escopo é mínimo.

**Chave vazia:** o service **lança** `InvalidOperationException` antes de qualquer chamada HTTP (`:27-34`). Isso é intencional: o `AgendamentoService` já trata exceções de envio, então a ausência de chave cai no mesmo caminho de "e-mail falhou" e gera o aviso. O app sobe normalmente porque a chave só é lida no momento do envio.

**Erro HTTP:** o corpo da resposta do Resend é incluído na exceção (`:51-53`). Sem isso, um 422 (por exemplo, domínio não verificado) viraria só "erro 422" no log, sem a mensagem útil da API.

**Trade-off:** lançar exceção para chave ausente em vez de retornar `false` mantém a assinatura `Task` simples e um único caminho de falha. O custo é que "sem chave" e "API fora do ar" ficam indistinguíveis para o chamador — o log distingue (`LogWarning` vs `LogError`).

---

## 4. Templates no `AgendamentoService`

Os HTMLs são montados por `MontarHtmlConfirmacao` (`AgendamentoService.cs:146-165`) e `MontarHtmlCancelamento` (`:167-190`).

| E-mail | Campos incluídos | Linha |
|---|---|---|
| Confirmação | nome, laboratório, data, horário, motivo | `:152-164` |
| Cancelamento | os mesmos + justificativa + quem cancelou | `:175-189` |

```csharp
// LaboratHora.Web/Services/AgendamentoService.cs:146-160 (resumido)
var usuario = WebUtility.HtmlEncode(agendamento.Usuario!.Nome);
var laboratorio = WebUtility.HtmlEncode(agendamento.Laboratorio!.Numero);
var motivo = WebUtility.HtmlEncode(agendamento.Motivo);
return $"""
    <div style="font-family: Arial, sans-serif; ...">
      <h2 style="color: #198754;">Agendamento confirmado</h2>
      <p>Olá, {usuario}!</p>
      <ul>
        <li><strong>Laboratório:</strong> {laboratorio}</li>
        <li><strong>Data:</strong> {agendamento.Data:dd/MM/yyyy}</li>
        <li><strong>Horário:</strong> {agendamento.HoraInicio:HH:mm}–{agendamento.HoraFim:HH:mm}</li>
        <li><strong>Motivo:</strong> {motivo}</li>
      </ul>
    </div>
    """;
```

**Por que `HtmlEncode`?** `Motivo` é texto livre do usuário; sem codificação, um `<script>` no motivo seria injetado no HTML do e-mail. O mesmo vale para nome e número do laboratório. A data usa `dd/MM/yyyy` e o horário usa en dash, coerente com a tela.

**Por que o template fica no service e não num `.cshtml`?** Porque o envio não passa pelo Razor: é um `string` enviado por HTTP. Renderizar uma view exigiria `IRazorViewEngine` e mais infraestrutura para dois e-mails simples. **Alternativa descartada:** arquivos `.html` com placeholders — mais um mecanismo de template para manter.

---

## 5. Salvar antes de enviar: o contrato de falha

```mermaid
sequenceDiagram
    participant C as "AgendamentosController"
    participant S as "AgendamentoService"
    participant DB as "PostgreSQL"
    participant R as "Resend"

    C->>S: "CriarAsync(novo)"
    S->>DB: "INSERT (SaveChanges)"
    DB-->>S: "Id gerado"
    S->>DB: "SELECT com Usuario/Laboratorio"
    S->>R: "POST /emails"
    alt "sucesso"
        R-->>S: "2xx"
        S-->>C: "Resultado(true)"
    else "falha"
        R-->>S: "erro / exceção"
        S->>S: "LogError + Resultado(true, EmailFalhou: true)"
        S-->>C: "Resultado com EmailFalhou"
    end
    C-->>C: "TempData Aviso/Sucesso + redirect"
```

`EnviarEmailAsync` (`AgendamentoService.cs:131-144`) captura `Exception`, loga com `LogError` e devolve `new Resultado(true, EmailFalhou: true)`. O `Sucesso` continua `true` porque a operação de negócio (reservar/cancelar) foi concluída.

No controller, `EmailFalhou` escolhe a mensagem e a chave do `TempData` (`AgendamentosController.cs:112-116` e `:198-202`):

| Cenário | `TempData` | Mensagem |
|---|---|---|
| Criou, e-mail ok | `Sucesso` | “Agendamento criado com sucesso.” |
| Criou, e-mail falhou | `Aviso` | “Agendamento salvo, mas o e-mail não pôde ser enviado.” |
| Cancelou, e-mail ok | `Sucesso` | “Agendamento cancelado com sucesso.” |
| Cancelou, e-mail falhou | `Aviso` | “Agendamento cancelado, mas o e-mail não pôde ser enviado.” |

As mensagens estão em `AgendamentosController.cs:15-19`. O layout renderiza `Aviso` como `alert-warning` (`Views/Shared/_Layout.cshtml:77-83`), então o usuário vê o amarelo mesmo com a operação bem-sucedida.

**O que nunca acontece:** rollback do agendamento, exclusão do registro ou erro 500 por causa do e-mail. A única consequência é o aviso e a linha de log.

---

## 6. Sem chave: o comportamento real

| Etapa | Sem `Resend:ApiKey` |
|---|---|
| App sobe | sim — a chave só é lida no envio (`ResendEmailService.cs:26`) |
| Seed/migrations | normais |
| Criar agendamento | salva no banco normalmente |
| Envio | `LogWarning` + `InvalidOperationException` (`:29-33`) |
| Service | captura, `LogError`, `EmailFalhou = true` (`AgendamentoService.cs:138-143`) |
| Usuário | redirect + alerta amarelo de aviso |
| Banco | registro permanece |

Isso atende ao critério de aceite do `SPEC.md` §10: “Sem chave do Resend, o sistema continua funcionando e mostra o aviso.”

**Limitação atual — Resend real não testado sem chave.** O fluxo de envio real (chave válida, domínio, entrega) não foi verificado neste ambiente. O que está verificado é o caminho de falha e a persistência.

**Limitação atual — domínio não verificado.** Sem um domínio verificado no Resend, o remetente precisa ser `onboarding@resend.dev` e o destinatário só pode ser **o e-mail da própria conta Resend** (README §4). Tentar enviar para outro endereço tende a retornar erro da API, que vira aviso ao usuário.

**Como demonstrar:** cadastre um usuário cujo e-mail seja o da conta Resend, crie um agendamento com esse usuário e use uma chave válida. Para uma demo completa, o roteiro está em [`09-guia-de-apresentacao.md`](09-guia-de-apresentacao.md). Sem internet/chave, mostre o aviso e o log — é o comportamento esperado, não uma falha escondida.

**Como seria em produção:** verificar um domínio (`labagenda.exemplo.br`), configurar SPF/DKIM, usar `From` desse domínio, separar ambientes e monitorar bounces. A chave viria de um secret manager.

---

## 7. Por que não fila/background job

| Abordagem | Latência para o usuário | Complexidade | Garantia |
|---|---|---|---|
| Envio síncrono (atual) | soma o tempo do Resend ao POST | baixa | falha é visível na hora |
| Fila + worker | redirect imediato | alta (broker, worker, retry, DLQ) | retry automático |
| Outbox no banco | redirect imediato | média | entrega pelo menos uma vez |

O `SPEC.md` §0 proíbe filas e background jobs, e o volume do sistema é de uma instituição. Enviar de forma síncrona mantém o código explicável e o comportamento determinístico: se falhou, o usuário sabe. **Trade-off:** um Resend lento deixa o POST lento; sem retry, uma falha transitória perde o e-mail.

**Como seria em produção:** outbox table + worker com retry exponencial, ou um serviço transacional do provedor. O registro do agendamento e o "pedido de e-mail" seriam gravados na mesma transação.

---

## 8. Como testar

**Sem chave (padrão):**

1. Confirme que `Resend:ApiKey` está vazia (appsettings) ou ausente nos user-secrets.
2. Rode a app e crie um agendamento.
3. Espere o redirect com alerta amarelo “Agendamento salvo, mas o e-mail não pôde ser enviado.”
4. No console/log, procure o `LogWarning` de chave ausente e o `LogError` do service.

**Com chave:**

1. `dotnet user-secrets set "Resend:ApiKey" "re_..." --project LaboratHora.Web` (`README.md:57-64`).
2. Use um usuário cujo e-mail seja o da conta Resend (limitação de domínio).
3. Crie/cancele um agendamento e confira a caixa de entrada.
4. Para simular erro, use uma chave inválida e confira que o status HTTP e o corpo aparecem na exceção/log (`ResendEmailService.cs:49-53`), sem quebrar o agendamento.

## Resumo em 5 pontos

1. `IEmailService` tem um método; `ResendEmailService` usa `HttpClient` tipado registrado em `Program.cs:13`.
2. A chave vem de user-secrets/variável de ambiente; `appsettings.json` fica sem segredo e com `From` padrão.
3. O payload é `POST https://api.resend.com/emails` com Bearer e `{ from, to, subject, html }`; erro HTTP inclui o corpo na exceção e chave vazia lança `InvalidOperationException`.
4. O agendamento é salvo antes do envio; falha vira `EmailFalhou`, log e `TempData["Aviso"]`, sem desfazer nada.
5. Sem chave o app funciona; com Resend sem domínio verificado, só o e-mail da própria conta recebe — e o envio real não foi testado neste ambiente.

## Arquivos para abrir

- `LaboratHora.Web/Services/IEmailService.cs` — contrato.
- `LaboratHora.Web/Services/ResendEmailService.cs` — chamada HTTP, chave e erros.
- `LaboratHora.Web/Services/AgendamentoService.cs:131-190` — captura de falha e templates.
- `LaboratHora.Web/Program.cs:13-14` — DI do cliente e do service.
- `LaboratHora.Web/appsettings.json:5-8` — configuração sem segredo.
- `LaboratHora.Web/Views/Shared/_Layout.cshtml:63-83` — alertas de sucesso/erro/aviso.
- Documentos relacionados: [`06-agendamentos-conflito-e-cancelamento.md`](06-agendamentos-conflito-e-cancelamento.md), [`09-guia-de-apresentacao.md`](09-guia-de-apresentacao.md), [`10-mapa-de-arquivos.md`](10-mapa-de-arquivos.md), [índice](README.md).
