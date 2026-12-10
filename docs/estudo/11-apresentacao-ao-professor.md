# LaboratHora — apresentação ao professor

**Prova II de Programação Web II · Sistemas de Informação · UEG**
Roteiro de fala, demonstração e leitura do código para uma apresentação de aproximadamente 12 minutos.

## 1. Abertura · 1 min

> Professor, eu apresento o LaboratHora, um sistema web para reservar laboratórios acadêmicos. A regra central é impedir que duas reservas confirmadas ocupem o mesmo laboratório, na mesma data, em horários sobrepostos. Quando alguém cancela, o sistema libera o horário e mantém o registro com a justificativa.
>
> O administrador cadastra os usuários e os laboratórios. O professor consulta a agenda de todos para saber o que está disponível, reserva em seu próprio nome e cancela as próprias reservas. O administrador também pode reservar em nome de outro usuário e cancelar qualquer reserva.

## 2. Demonstração · 4 min

Para preparar o ambiente, siga as instruções do [README do projeto](../../README.md). Tenha dois professores e um laboratório de teste cadastrados. Use amanhã como data em todos os exemplos. Os resultados da tabela são o que se espera observar durante a demonstração.

| Etapa | O que mostrar | Resultado esperado |
| --- | --- | --- |
| 1. Administração | Entre como administrador, abra **Usuários** e **Laboratórios** e mostre o laboratório usado na demonstração. | O administrador tem acesso aos cadastros e pode escolher o responsável por uma nova reserva. |
| 2. Reserva | Entre como primeiro professor, abra **Novo agendamento** e reserve das 10h às 11h. Depois, filtre a agenda pela data e pelo laboratório. | A reserva aparece como **Confirmado**, em nome do professor autenticado. |
| 3. Regra de horário | Tente reservar de 10h30 a 11h30 no mesmo laboratório. Em seguida, tente das 11h às 12h. | O primeiro intervalo é recusado com o horário e o solicitante da reserva existente. O segundo é aceito porque começa no instante em que o anterior termina. |
| 4. Permissão | Entre como segundo professor e localize a reserva original. Mostre a diferença entre o que aparece na lista e as ações disponíveis. | O professor vê a reserva. A ação **Cancelar** fica disponível ao dono e ao administrador. |
| 5. Histórico | Volte ao primeiro professor, cancele a reserva das 10h às 11h com a justificativa “A aula foi remarcada” e reserve novamente aquele intervalo. | O registro original aparece como **Cancelado** e o novo como **Confirmado**. Se a chave do Resend estiver ausente, a aplicação informa que a operação foi concluída e o e-mail falhou. |

> A tela da agenda é compartilhada porque todos precisam consultar a ocupação. O botão de cancelamento acompanha a permissão do perfil. A checagem que decide se a operação pode acontecer está no servidor.

## 3. Caminho de uma reserva no código · 4 min

> Professor, vou acompanhar o clique em **Novo agendamento** até a gravação. O navegador envia um formulário. O controller identifica quem está agendando, o serviço decide se o horário pode ser reservado e o banco registra a reserva. A tentativa de enviar e-mail vem depois da gravação.

```mermaid
flowchart LR
    Navegador["Navegador com cookie"] --> Controller["AgendamentosController"]
    Controller --> Service["AgendamentoService"]
    Service --> Context["AppDbContext"]
    Context --> Banco[("PostgreSQL")]
    Service -->|Após gravar| Email["IEmailService → ResendEmailService"]
    Service --> Resultado["Resultado"]
    Resultado --> Controller
    Controller -->|View ou redirecionamento| Navegador
```

1. **Inicialização.** `Program.cs` conecta o MVC, o EF Core, a autenticação por cookie e o cliente HTTP. Antes de iniciar o servidor, `SeedData.InicializarAsync` aplica as migrações e cria um administrador quando ainda não existe nenhum. A senha inicial vem da configuração e é armazenada como hash. [Program.cs](../../LaboratHora.Web/Program.cs) · [SeedData.cs](../../LaboratHora.Web/Data/SeedData.cs)
2. **Identidade.** `AccountController.Login` normaliza o e-mail, verifica a senha com `PasswordHasher<Usuario>` e emite um cookie com as claims de ID, nome, e-mail e papel. A mensagem para e-mail inexistente e senha incorreta é a mesma. O logout é um `POST` com antiforgery. [AccountController.cs](../../LaboratHora.Web/Controllers/AccountController.cs)
3. **Entrada.** O `POST` de `AgendamentosController.Create` recebe `AgendamentoFormVM`, valida o laboratório e define o responsável. Quando é `Professor`, o usuário vem da claim de identificação. Quando é `Admin`, vem da seleção do formulário e o servidor verifica se o cadastro existe. O controller monta um `Agendamento` com os campos validados e chama `CriarAsync`. [AgendamentosController.cs](../../LaboratHora.Web/Controllers/AgendamentosController.cs) · [AgendamentoFormVM.cs](../../LaboratHora.Web/ViewModels/AgendamentoFormVM.cs)
4. **Conflito e gravação.** `CriarAsync` exige fim posterior ao início e impede início no passado. A consulta abaixo procura uma reserva confirmada no mesmo laboratório e dia. Se encontrar uma, devolve um erro que o controller mostra no formulário. Se o horário estiver livre, grava com `StatusAgendamento.Confirmado`. [AgendamentoService.cs](../../LaboratHora.Web/Services/AgendamentoService.cs)

```csharp
.Where(a => a.LaboratorioId == novo.LaboratorioId
            && a.Data == novo.Data
            && a.Status == StatusAgendamento.Confirmado
            && novo.HoraInicio < a.HoraFim
            && novo.HoraFim > a.HoraInicio)
```

> Para provar a regra, suponha uma reserva de 10h a 11h. A tentativa de 10h30 a 11h30 começa antes das 11h e termina depois das 10h. As duas condições são verdadeiras. A tentativa das 11h às 12h começa exatamente às 11h, então a primeira condição é falsa. É por isso que um horário pode encostar no outro.

5. **Cancelamento.** `AgendamentosController.Cancelar` checa se o usuário é dono ou administrador tanto ao abrir o formulário quanto ao enviá-lo. `CancelarAsync` também verifica a permissão, exige de 5 a 300 caracteres após remover espaços nas pontas e rejeita registros já cancelados. Ele grava `StatusAgendamento.Cancelado` e `JustificativaCancelamento`. A consulta de conflito passa a ignorar esse registro. [AgendamentosController.cs](../../LaboratHora.Web/Controllers/AgendamentosController.cs) · [AgendamentoService.cs](../../LaboratHora.Web/Services/AgendamentoService.cs)
6. **Notificação e resposta.** `AgendamentoService` chama `IEmailService` após `SaveChangesAsync`. O `ResendEmailService` envia um `POST` com JSON para a API do Resend. Se o envio falhar, o serviço registra a falha e devolve `Resultado` com `Sucesso` e `EmailFalhou` verdadeiros. O controller redireciona para a lista e `_Layout.cshtml` exibe o aviso via `TempData`. [ResendEmailService.cs](../../LaboratHora.Web/Services/ResendEmailService.cs) · [_Layout.cshtml](../../LaboratHora.Web/Views/Shared/_Layout.cshtml)

## 4. Decisões técnicas · 2 min

O [SPEC](../../SPEC.md) define a stack, os papéis e as regras de negócio. Na defesa, explico a razão de essas escolhas servirem ao problema e como foram aplicadas no código.

| Decisão | Como eu defenderia | Onde mostrar |
| --- | --- | --- |
| Um projeto ASP.NET Core MVC, com Razor e Bootstrap local | As telas são formulários e tabelas. O servidor pode entregar o HTML e tratar a navegação na mesma aplicação. O layout reúne menu, identidade do usuário e alertas. As tabelas têm rolagem horizontal em telas estreitas. | [Program.cs](../../LaboratHora.Web/Program.cs) · [_Layout.cshtml](../../LaboratHora.Web/Views/Shared/_Layout.cshtml) · [Agenda](../../LaboratHora.Web/Views/Agendamentos/Index.cshtml) |
| `AgendamentoService` para as operações de reserva | Criação e cancelamento combinam regras de horário, permissão, persistência e notificação. Concentrar essas regras no serviço deixa o controller cuidar do formulário e da resposta HTTP. Os cadastros simples usam o `AppDbContext` diretamente. | [AgendamentoService.cs](../../LaboratHora.Web/Services/AgendamentoService.cs) · [LaboratoriosController.cs](../../LaboratHora.Web/Controllers/LaboratoriosController.cs) |
| Entidades e ViewModels com responsabilidades próprias | O formulário descreve os dados que o usuário pode informar. Na criação da reserva, o servidor define a identidade do professor e o serviço define o status. Em `UsuarioFormVM`, a senha é entrada de cadastro ou troca. O valor persistido está em `Usuario.SenhaHash`. | [AgendamentoFormVM.cs](../../LaboratHora.Web/ViewModels/AgendamentoFormVM.cs) · [UsuarioFormVM.cs](../../LaboratHora.Web/ViewModels/UsuarioFormVM.cs) · [Usuario.cs](../../LaboratHora.Web/Models/Usuario.cs) |
| PostgreSQL com EF Core e migrações | Cada `Agendamento` referencia um `Usuario` e um `Laboratorio`. `DateOnly` representa o dia e `TimeOnly` representa os horários, todos dentro do mesmo dia. As migrações versionam o esquema. O Compose facilita subir o banco local com volume persistente. | [Agendamento.cs](../../LaboratHora.Web/Models/Agendamento.cs) · [AppDbContext.cs](../../LaboratHora.Web/Data/AppDbContext.cs) · [Migração inicial](../../LaboratHora.Web/Migrations/20261204231458_Inicial.cs) · [docker-compose.yml](../../docker-compose.yml) |
| Validação no formulário e restrições no banco | As checagens dos cadastros dão mensagens compreensíveis. Índices únicos em `Email`, `Matricula` e `Numero` garantem unicidade mesmo quando duas gravações acontecem juntas. As chaves estrangeiras com `Restrict` impedem excluir cadastros usados pelo histórico. | [AppDbContext.cs](../../LaboratHora.Web/Data/AppDbContext.cs) · [DbUpdateExceptionExtensions.cs](../../LaboratHora.Web/Data/DbUpdateExceptionExtensions.cs) |
| Cookie, claims e papel | O navegador já envia o cookie nas requisições. O middleware reconhece a identidade e `[Authorize]` protege as rotas. As regras de papel e de dono protegem cada operação conforme a permissão exigida. | [Program.cs](../../LaboratHora.Web/Program.cs) · [AccountController.cs](../../LaboratHora.Web/Controllers/AccountController.cs) · [UsuariosController.cs](../../LaboratHora.Web/Controllers/UsuariosController.cs) |
| Gravar antes de enviar e-mail | A agenda é a fonte do estado da reserva. A confirmação por e-mail depende de um serviço externo. `IEmailService` permite que o código da reserva solicite o envio sem conhecer o endpoint nem a credencial do provedor. | [IEmailService.cs](../../LaboratHora.Web/Services/IEmailService.cs) · [ResendEmailService.cs](../../LaboratHora.Web/Services/ResendEmailService.cs) |

## 5. Perguntas da banca e encerramento · 1 min

**Duas pessoas podem reservar ao mesmo tempo?** A checagem e a inserção são operações separadas. Duas requisições concorrentes podem encontrar o intervalo livre antes que alguma grave. Uma restrição de exclusão por intervalo no PostgreSQL poderia garantir essa regra também sob concorrência.

**O que acontece quando o administrador altera o papel de alguém que já está logado?** A claim do cookie pode continuar com o papel anterior. O cookie é configurado com janela de 8 horas e renovação deslizante, e o projeto não tem revogação central. `UsuariosController.DeleteConfirmed` relê o papel no banco antes da exclusão.

**Qual relógio define que um horário está no passado?** `CriarAsync` compara o início com `DateTime.Now`, que usa a hora local do servidor. `CriadoEm` é registrado em UTC. Se houver implantação em outro fuso, o horário institucional deve ser definido explicitamente para a comparação.

> Professor, o fluxo principal é o mesmo que vimos na tela. O professor solicita um horário, o serviço aplica a regra de conflito e a agenda registra o resultado. Se houver cancelamento, o mesmo registro guarda o motivo, e o intervalo volta a ficar disponível.

## Verificação desta apresentação

- As permissões, a regra de horário, a persistência e o tratamento de e-mail foram conferidos no código e comparados com o `SPEC.md`.
- `dotnet build LaboratHora.Web --no-restore --nologo` concluiu com **0 erros e 0 avisos**.
- O roteiro da demonstração descreve resultados esperados. Esta conferência não incluiu execução ponta a ponta no navegador nem envio real pelo Resend.

Para aprofundar, consulte o [índice de estudo](README.md), o [guia de preparação](09-guia-de-apresentacao.md) e o [mapa de arquivos](10-mapa-de-arquivos.md).
