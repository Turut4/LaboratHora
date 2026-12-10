# 09 — Guia de apresentação (10–15 minutos)

Roteiro para demonstrar o LaboratHora ao professor, com ordem de fala, checklist de demo, arquivos para abrir na tela e respostas curtas para as perguntas prováveis. A regra é: **mostrar comportamento, explicar decisão, admitir limite**. Não decore código; decore o porquê.

## O que você deve saber ao final

- Uma sequência de 10–15 minutos que cobre problema, demo, arquitetura, decisões e limites.
- Um checklist de demo que não depende de internet nem de chave do Resend.
- Quais 6–8 arquivos abrir, em que ordem e o que apontar em cada um.
- Respostas curtas e honestas para 24 perguntas prováveis.
- Frases prontas para defender trade-offs sem parecer desculpa.
- Um plano B se o banco, a rede ou a chave falharem.

---

## 1. Roteiro de 12 minutos

| Tempo | Bloco | O que dizer/fazer |
|---|---|---|
| 0:00–1:00 | Problema | “Laboratórios eram reservados por planilha/e-mail; o objetivo é evitar choque de horário com uma regra única e histórico.” |
| 1:00–2:00 | Atores | Admin gerencia usuários e laboratórios; Professor reserva e cancela os próprios. Sem cadastro público. |
| 2:00–4:30 | Demo | Login admin → cria professor e laboratório → login professor → cria agendamento → tenta conflito → horário encostado → cancela. |
| 4:30–6:00 | Arquitetura | Um projeto MVC; Controller → Service → DbContext → Postgres; e-mail via `IEmailService`. Diagrama na tela. |
| 6:00–8:30 | Decisões | Cookie auth, `PasswordHasher`, regra de conflito no service, salvar antes do e-mail, FK `Restrict`. |
| 8:30–10:30 | Código | Abrir `AgendamentoService.CriarAsync` (condição de sobreposição) e `CancelarAsync` (autorização). |
| 10:30–12:00 | Desafios e limites | Corrida sem constraint, fuso, cookie sem revogação, Resend sem domínio verificado. |
| 12:00–13:00 | Conclusão | “Atende ao SPEC com o menor número de conceitos; o que ficou de fora está documentado e tem caminho de produção.” |

**Dica de fala:** comece pela demo, não pela arquitetura. O professor vê o sistema funcionando e depois entende como. Se o tempo apertar, corte o bloco de código — nunca a demo nem os limites.

---

## 2. Checklist de demo

Marque antes de começar; a demo deve caber em 2–3 minutos.

| # | Passo | Resultado esperado |
|---|---|---|
| 1 | `docker compose up -d` e `docker compose ps` | container `labagenda-postgres` saudável |
| 2 | `dotnet run --project LaboratHora.Web` | app em `http://localhost:5028` |
| 3 | Login com o admin do seed | cai em `/Agendamentos` |
| 4 | Criar dois professores em **Usuários** | e-mail/matrícula únicos; senha vira hash |
| 5 | Criar um laboratório | aparece na lista; professor não vê botão de editar |
| 6 | Sair, entrar como professor 1, criar agendamento | badge verde “Confirmado” |
| 7 | Repetir mesmo lab/data/horário sobreposto | mensagem “Laboratório já reservado nesse horário (HH:mm–HH:mm por …).” |
| 8 | Criar `11:00–12:00` encostado em `10:00–11:00` | permitido |
| 9 | Login professor 2 e acessar `/Agendamentos/Cancelar/{id}` do professor 1 | Acesso negado (302 → `/Account/AcessoNegado`) |
| 10 | Voltar ao professor 1 e cancelar com justificativa | badge vermelho, registro permanece |
| 11 | Observar o alerta amarelo de e-mail (sem chave) | “Agendamento salvo, mas o e-mail não pôde ser enviado.” |

**Ordem de segurança:** se algo falhar, pule para o próximo item e explique o comportamento esperado. Não reinicie o banco no meio da demo.

**Credenciais do seed:** e-mail `admin@labagenda.local`, senha vinda de `SeedAdmin:Senha` (exemplo local `Admin@123`, conforme `README.md:93-102`). Confirme os valores antes de entrar na sala.

---

## 3. O que abrir no código (6–8 arquivos, nesta ordem)

| Ordem | Arquivo | O que apontar | Doc |
|---|---|---|---|
| 1 | `LaboratHora.Web/Program.cs` | DI, cookie, pipeline, seed no startup | [01](01-visao-geral-e-arquitetura.md) |
| 2 | `LaboratHora.Web/Data/AppDbContext.cs` | índices únicos, enums como int, FK `Restrict` | [03](03-modelo-de-dados-e-ef-core.md) |
| 3 | `LaboratHora.Web/Controllers/AccountController.cs` | claims, hash, mensagem genérica de login | [04](04-autenticacao-e-autorizacao.md) |
| 4 | `LaboratHora.Web/Controllers/UsuariosController.cs` | `UsuarioFormVM`, duplicidade, `23505`, regras de Admin | [05](05-cruds-e-integridade.md) |
| 5 | `LaboratHora.Web/Services/AgendamentoService.cs` | sobreposição estrita, salvar antes do e-mail, cancelamento | [06](06-agendamentos-conflito-e-cancelamento.md) |
| 6 | `LaboratHora.Web/Controllers/AgendamentosController.cs` | `[Authorize]`, `UsuarioId` do claim, `Forbid`, filtros | [06](06-agendamentos-conflito-e-cancelamento.md) |
| 7 | `LaboratHora.Web/Services/ResendEmailService.cs` | `HttpClient`, Bearer, chave vazia, erro HTTP | [07](07-email-resend-e-falhas.md) |
| 8 | `LaboratHora.Web/Views/Shared/_Layout.cshtml` | navbar condicional e alertas | [08](08-ui-ux-e-fluxos.md) |

**Se pedirem “o coração do sistema”:** abra `AgendamentoService.cs` e leia a condição `novo.HoraInicio < a.HoraFim && novo.HoraFim > a.HoraInicio` (`:47-48`). Explique que os operadores estritos permitem horários encostados e que só `Confirmado` bloqueia (`:46`).

---

## 4. Perguntas prováveis (24)

| # | Pergunta | Resposta curta |
|---|---|---|
| 1 | Por que .NET 10? | É a LTS atual pedida no SPEC; o template MVC já traz Razor/Bootstrap e o shared framework inclui `PasswordHasher`. |
| 2 | Por que MVC e não API + SPA? | O escopo é CRUD com formulários; Razor renderiza no servidor, sem build de front nem duplicação de modelos. Menos peças para explicar. |
| 3 | Por que não Repository/Unit of Work? | O `DbContext` já implementa ambos; uma camada que só repassa chamadas adicionaria arquivos sem regra. |
| 4 | Por que não Clean Architecture? | Um projeto só, com regra em um service, é suficiente para o tamanho; múltiplos projetos aumentariam cerimônia sem ganho. |
| 5 | Por que não ASP.NET Identity completo? | Precisávamos de login e papéis, não de tabelas `AspNet*`, confirmação de e-mail e UI. Usamos cookie + `PasswordHasher` (PBKDF2). |
| 6 | Como o conflito funciona? | Consulta agendamentos `Confirmado` do mesmo lab/data e testa sobreposição estrita; encostar é permitido. |
| 7 | Por que salvar antes do e-mail? | E-mail é efeito externo; se falhar, a reserva não pode ser perdida. Salvamos, tentamos, e falha vira aviso. |
| 8 | Como autoriza o cancelamento? | Controller checa dono ou Admin e devolve `Forbid()`; o service repete a checagem e marca `NaoAutorizado`. |
| 9 | Como evita duplicidade? | `AnyAsync` para mensagem amigável + índice único no banco; violação `23505` vira erro de `ModelState`, nunca 500. |
| 10 | O que é migration? | Código versionado que descreve o schema; `Database.MigrateAsync()` aplica pendências no startup (`SeedData`). |
| 11 | O que é seed? | Criação do Admin inicial a partir de `SeedAdmin:*` se não existir Admin; não duplica ao reiniciar. |
| 12 | Por que `DateOnly`/`TimeOnly`? | O domínio é dia + faixa local, sem fuso; mapeiam para `date`/`time` e evitam deslocamento UTC. |
| 13 | O que acontece se o e-mail falhar? | `EmailFalhou = true`, `LogError`, `TempData["Aviso"]`; o banco permanece. |
| 14 | E se duas pessoas agendarem juntas? | Hoje há corrida: ambos podem passar na checagem. A garantia seria uma exclusion constraint no Postgres. |
| 15 | Como o cookie funciona? | Login grava claims (`NameIdentifier`, `Name`, `Email`, `Role`) num cookie assinado; cada request é autenticado e autorizado. |
| 16 | Por que não JWT? | É uma app web server-side com Razor; o cookie é mais simples, o navegador o envia sozinho e o logout remove o cookie. Não há revogação server-side imediata. |
| 17 | Como o Admin é criado? | `SeedData.InicializarAsync` aplica migrations e insere um Admin se não houver nenhum; senha vem de user-secret/ambiente. |
| 18 | Como rodar? | `docker compose up -d`, user-secrets, `dotnet run --project LaboratHora.Web`, acessar `http://localhost:5028`. |
| 19 | O que faria diferente em produção? | Constraint de exclusão/transação, revogação de cookie, fuso configurável, outbox de e-mail e logs/monitoramento. |
| 20 | Por que FK `Restrict`? | Excluir usuário/lab com histórico apagaria auditoria; `Restrict` bloqueia e a app mostra a mensagem de vínculo. |
| 21 | Por que `[Bind]` em laboratório e VM em usuário? | `Usuario` tem `SenhaHash` e precisa de senha opcional; laboratório tem 3 campos, `[Bind]` basta. |
| 22 | Como o e-mail é enviado? | `HttpClient` tipado faz POST em `https://api.resend.com/emails` com Bearer e JSON `{from,to,subject,html}`. |
| 23 | Sem chave o app quebra? | Não; a chave é lida só no envio, lança exceção tratada, e o usuário vê o aviso. |
| 24 | O que não foi testado? | Envio real do Resend (sem chave/domínio) e layout em dispositivo real. O restante foi verificado no fluxo de aceite. |

**Como responder limite:** “Hoje é assim por causa de X; em produção eu faria Y.” Sem “mas funciona na minha máquina” e sem prometer o que não está no código.

---

## 5. Limitações para dizer em voz alta

| Limitação | Frase pronta |
|---|---|
| Cookie de Admin sem revogação | “O papel fica no cookie por até 8h; se um Admin for rebaixado, o cookie antigo continua válido. O `DeleteConfirmed` relê o papel no banco, mas Create/Edit ainda confiam no claim.” |
| Corrida de conflito | “A checagem é aplicacional; duas requisições simultâneas podem reservar o mesmo horário. A solução definitiva é uma constraint de exclusão no Postgres.” |
| Fuso | “`DateTime.Now/Today` usam o fuso do servidor; o certo é injetar um relógio e fixar o fuso institucional.” |
| Resend real | “O envio real depende de chave e de domínio verificado; sem isso, o Resend só entrega para o e-mail da própria conta.” |
| Sem fila | “O envio é síncrono, sem retry; um outbox resolveria, mas foi deliberadamente deixado fora do escopo.” |

---

## 6. Frases prontas para trade-offs

- “Escolhi o menor número de conceitos que atende ao SPEC; cada camada a mais seria uma coisa a mais para explicar e manter.”
- “A regra fica no service, não no controller, porque não é HTTP: é domínio.”
- “O banco é a última linha de defesa: índice único para duplicidade e FK `Restrict` para histórico.”
- “Salvar antes de notificar é intencional: notificação não é transação.”
- “Esconder o botão é UX; a autorização está no controller e no service.”
- “O que não está implementado está documentado com o caminho de produção — não é surpresa.”

---

## 7. Plano B

| Falha | Plano B |
|---|---|
| Sem internet | Tudo é local (Bootstrap, jQuery em `wwwroot/lib`); a demo não depende de CDN. |
| Sem chave Resend | Mostre o alerta amarelo e o log de `Resend:ApiKey` ausente; explique que o registro permanece. É o comportamento especificado. |
| Postgres não sobe | `docker compose ps`/`logs`; se a porta 5433 estiver ocupada, ajuste a porta publicada e a connection string (README §1). |
| App não compila | Tenha um build anterior e o `README.md` à mão; mostre os arquivos no editor e o fluxo pelos documentos. |
| Demo de conflito falha por horário passado | Use uma data futura (amanhã) e horários fixos `10:00–11:00` / `10:30–11:30`. |
| Esqueceu a senha do seed | Recrie o Admin conforme `SeedAdmin:*` ou use outro usuário Admin já criado; nunca edite o banco ao vivo. |

**Checklist de 5 minutos antes:** banco de pé, app rodando, duas abas (admin e professor), uma data futura anotada, terminal visível para o log, este guia aberto.

---

## Resumo em 5 pontos

1. Doze minutos: problema → demo → arquitetura → decisões → código → limites → conclusão.
2. A demo cabe em 2–3 minutos e cobre CRUD, conflito, horário encostado, acesso negado e cancelamento.
3. Abra no máximo 8 arquivos, começando por `Program.cs` e terminando no `AgendamentoService`.
4. Responda limite com “hoje é X; em produção seria Y”, citando constraint, fuso, cookie e Resend.
5. Tenha plano B para internet, chave, banco e build — a demo não pode depender de uma única peça.

## Arquivos para abrir

- `README.md` — comandos, credenciais e aceite.
- `SPEC.md` — requisitos e critérios usados na fala.
- `LaboratHora.Web/Services/AgendamentoService.cs` — regra central.
- `LaboratHora.Web/Controllers/AgendamentosController.cs` — autorização e fluxo.
- `docs/estudo/06-agendamentos-conflito-e-cancelamento.md` e `07-email-resend-e-falhas.md` — detalhes para perguntas.
- [Índice do estudo](README.md) e [`10-mapa-de-arquivos.md`](10-mapa-de-arquivos.md) — navegação rápida.
