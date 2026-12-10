# 03 — Modelo de dados e EF Core

## O que você deve saber ao final

- Quais entidades, enums, campos e relacionamentos existem, e por que `DateOnly`/`TimeOnly`.
- Como o `AppDbContext` configura tabelas, índices únicos, enums e FKs `Restrict`.
- O que a migration `Inicial` cria e por que ela é versionada.
- Como o seed aplica migrations e cria o admin de forma idempotente.
- Como o EF Core participa de uma requisição (escopo, tracking, `SaveChanges`, tradução de LINQ).
- Por que não há Repository/Unit of Work e quais limitações de integridade permanecem.

## 1. Entidades e enums

### `Usuario`

| Campo | Tipo .NET | Regra | Evidência |
|---|---|---|---|
| `Id` | `int` | PK, identity | `Models/Usuario.cs:7` |
| `Nome` | `string` | obrigatório, máx. 100 | `Models/Usuario.cs:9-11` |
| `Email` | `string` | obrigatório, único, máx. 150, formato de e-mail, salvo em minúsculas | `Models/Usuario.cs:13-16`; índice em `Data/AppDbContext.cs:26` |
| `Matricula` | `string` | obrigatório, único, máx. 30 | `Models/Usuario.cs:18-20`; `Data/AppDbContext.cs:28` |
| `SenhaHash` | `string` | obrigatório, nunca exibido | `Models/Usuario.cs:22-23` |
| `Papel` | `enum Papel` | Admin = 1, Professor = 2; persistido como `int` | `Models/Papel.cs:3-7`; `Data/AppDbContext.cs:30` |
| `Agendamentos` | `ICollection<Agendamento>` | navegação 1:N | `Models/Usuario.cs:28` |

### `Laboratorio`

| Campo | Tipo .NET | Regra | Evidência |
|---|---|---|---|
| `Id` | `int` | PK | `Models/Laboratorio.cs:7` |
| `Numero` | `string` | obrigatório, único, máx. 20 (ex.: “Lab 03”) | `Models/Laboratorio.cs:9-11`; `Data/AppDbContext.cs:38` |
| `Capacidade` | `int` | obrigatório, `Range(1, int.MaxValue)` | `Models/Laboratorio.cs:13-15` |
| `Equipamentos` | `string?` | opcional, máx. 500 | `Models/Laboratorio.cs:17-18` |
| `Agendamentos` | `ICollection<Agendamento>` | navegação 1:N | `Models/Laboratorio.cs:20` |

### `Agendamento`

| Campo | Tipo .NET | Regra | Evidência |
|---|---|---|---|
| `Id` | `int` | PK | `Models/Agendamento.cs:7` |
| `UsuarioId` | `int` | FK obrigatória → `Usuario` | `Models/Agendamento.cs:9-10` |
| `LaboratorioId` | `int` | FK obrigatória → `Laboratorio` | `Models/Agendamento.cs:14-15` |
| `Data` | `DateOnly` | obrigatório | `Models/Agendamento.cs:19-20` |
| `HoraInicio` | `TimeOnly` | obrigatório | `Models/Agendamento.cs:22-23` |
| `HoraFim` | `TimeOnly` | obrigatório; regra `> HoraInicio` fica no service | `Models/Agendamento.cs:25-26`; `Services/AgendamentoService.cs:32-35` |
| `Motivo` | `string` | obrigatório, máx. 300 | `Models/Agendamento.cs:28-30` |
| `Status` | `enum StatusAgendamento` | padrão `Confirmado`; persistido como `int` | `Models/Agendamento.cs:32-33`; `Models/StatusAgendamento.cs:3-7` |
| `JustificativaCancelamento` | `string?` | máx. 300; exigida só no cancelamento | `Models/Agendamento.cs:35-36`; `Services/AgendamentoService.cs:89-99` |
| `CriadoEm` | `DateTime` | preenchido com `DateTime.UtcNow` | `Models/Agendamento.cs:38`; `Services/AgendamentoService.cs:66` |

### Por que `DateOnly` e `TimeOnly`

`DateTime` carrega data, hora e `Kind` (Local/Utc/Unspecified). Para “dia 10/12, das 14:00 às 16:00”, hora e fuso são ruído e fonte de bug: comparar horários passa a depender de fuso e horário de verão.

- `DateOnly` representa só a data e mapeia para `date` no PostgreSQL.
- `TimeOnly` representa só a hora do dia e mapeia para `time without time zone`.
- Os inputs HTML usam `type="date"` e `type="time"` (`Views/Agendamentos/Create.cshtml:32,38,44`), que casam com esses tipos.
- A migration confirma os tipos: `Data date`, `HoraInicio/HoraFim time without time zone` (`Migrations/20261204231458_Inicial.cs:55-57`).

`CriadoEm`, por outro lado, é um instante real e por isso é `DateTime` em UTC, persistido como `timestamp with time zone` (`Migrations/20261204231458_Inicial.cs:61`).

## 2. Diagrama ER

```mermaid
erDiagram
    USUARIO ||--o{ AGENDAMENTO : "possui"
    LABORATORIO ||--o{ AGENDAMENTO : "recebe"
    USUARIO {
        int Id PK
        string Nome
        string Email UK
        string Matricula UK
        string SenhaHash
        int Papel
    }
    LABORATORIO {
        int Id PK
        string Numero UK
        int Capacidade
        string Equipamentos
    }
    AGENDAMENTO {
        int Id PK
        int UsuarioId FK
        int LaboratorioId FK
        date Data
        time HoraInicio
        time HoraFim
        string Motivo
        int Status
        string JustificativaCancelamento
        timestamptz CriadoEm
    }
```

Cardinalidades: um `Usuario` tem muitos `Agendamento`; um `Laboratorio` tem muitos `Agendamento`; cada `Agendamento` pertence a exatamente um de cada. Não há tabela de junção porque a reserva é o próprio relacionamento.

## 3. `AppDbContext`

```csharp
public DbSet<Usuario> Usuarios => Set<Usuario>();
public DbSet<Laboratorio> Laboratorios => Set<Laboratorio>();
public DbSet<Agendamento> Agendamentos => Set<Agendamento>();

modelBuilder.Entity<Usuario>(entity =>
{
    entity.ToTable("Usuarios");
    entity.HasKey(u => u.Id);
    entity.Property(u => u.Nome).HasMaxLength(100).IsRequired();
    entity.Property(u => u.Email).HasMaxLength(150).IsRequired();
    entity.HasIndex(u => u.Email).IsUnique();
    entity.Property(u => u.Matricula).HasMaxLength(30).IsRequired();
    entity.HasIndex(u => u.Matricula).IsUnique();
    entity.Property(u => u.Papel).HasConversion<int>().IsRequired();
});
```

Esse bloco (`Data/AppDbContext.cs:12-31`) resume o padrão do arquivo:

- **DbSets com `Set<T>()`**: não exigem campo de backing; o `DbContext` cria o conjunto.
- **Nomes de tabela no plural** (`ToTable`): combinam com o `SPEC.md` §3 e com o SQL gerado.
- **Índices únicos em `Email` e `Matricula`** (`:26`, `:28`) e em `Numero` (`:38`): a unicidade é garantida pelo banco, não só pela checagem no controller.
- **Enums como `int`** (`:30`, `:49`): legível no C#, estável no banco (não quebra se o nome do membro mudar).
- **Tamanhos máximos**: viram `character varying(n)`, limitando o dado na origem.

As FKs ficam em `Agendamento` (`:52-60`):

```csharp
entity.HasOne(a => a.Usuario)
    .WithMany(u => u.Agendamentos)
    .HasForeignKey(a => a.UsuarioId)
    .OnDelete(DeleteBehavior.Restrict);
```

`Restrict` impede apagar um usuário/laboratório que ainda tenha agendamentos no nível do banco. O controller também verifica antes (`UsuariosController.cs:247-251`, `LaboratoriosController.cs:181-185`), mas a FK é a garantia final contra corrida.

## 4. Migration `20261204231458_Inicial`

**O que é uma migration.** Um arquivo C# com dois métodos: `Up()` aplica a mudança de schema; `Down()` a desfaz. O nome começa com timestamp para ordenar a aplicação.

**O que esta cria** (`Migrations/20261204231458_Inicial.cs`):

| Objeto | Linhas |
|---|---|
| Tabela `Laboratorios` (Id identity, Numero 20, Capacidade, Equipamentos 500) | `:15-28` |
| Tabela `Usuarios` (Id, Nome 100, Email 150, Matricula 30, SenhaHash text, Papel int) | `:30-45` |
| Tabela `Agendamentos` (Fks, `date`, dois `time without time zone`, Motivo 300, Status int, Justificativa 300, CriadoEm timestamptz) | `:47-78` |
| FKs `FK_Agendamentos_Laboratorios_LaboratorioId` e `FK_Agendamentos_Usuarios_UsuarioId` com `ReferentialAction.Restrict` | `:66-77` |
| Índices de FK `IX_Agendamentos_LaboratorioId` e `IX_Agendamentos_UsuarioId` | `:80-88` |
| Índices únicos `IX_Laboratorios_Numero`, `IX_Usuarios_Email`, `IX_Usuarios_Matricula` | `:90-106` |

O `Down()` apenas remove as três tabelas (`:110-120`), na ordem inversa por causa das FKs.

**Como o EF gera.** `dotnet ef migrations add Inicial` compara o modelo (`AppDbContext` + data annotations) com o snapshot anterior e escreve o diff. O `AppDbContextModelSnapshot.cs` guarda o estado atual para o próximo diff — por isso ele também é versionado.

**Por que versionar.** O schema deixa de ser um passo manual e passa a fazer parte do código: qualquer clone recria o banco igual, e a evolução fica auditável no Git. `Database.MigrateAsync()` aplica só o que falta (`Data/SeedData.cs:18`).

## 5. Seed do administrador

```csharp
await context.Database.MigrateAsync();

if (await context.Usuarios.AnyAsync(u => u.Papel == Papel.Admin))
    return;

var senha = configuration["SeedAdmin:Senha"];
if (string.IsNullOrWhiteSpace(senha))
    throw new InvalidOperationException("SeedAdmin:Senha não está configurada. ...");

var admin = new Usuario { Nome = ..., Email = ..., Matricula = "ADMIN", Papel = Papel.Admin };
admin.SenhaHash = new PasswordHasher<Usuario>().HashPassword(admin, senha);
context.Usuarios.Add(admin);
await context.SaveChangesAsync();
```

Esse é o núcleo de `Data/SeedData.cs:18-45`. Pontos que valem defesa:

- **Escopo próprio**: o seed roda no startup, sem requisição; `CreateScope()` resolve `AppDbContext`, `IConfiguration` e logger (`:11-16`).
- **Migrations primeiro**: `MigrateAsync()` garante que as tabelas existam antes de consultar (`:18`).
- **Idempotência por consulta**: se já existe qualquer Admin, retorna (`:20-23`). Reiniciar o app não duplica o admin.
- **Falha explícita**: senha vazia lança `InvalidOperationException` com instrução clara (`:26-31`), em vez de criar admin sem senha.
- **Configuração**: nome/e-mail vêm de `SeedAdmin:*`, com padrões `Administrador` e `admin@labagenda.local` (`:35-36`); a senha vem de user-secret/variável de ambiente, nunca do `appsettings.json` (`appsettings.json:12`).
- **Normalização**: e-mail em `Trim().ToLowerInvariant()` (`:36`), coerente com o índice único e com o login.

**Limitação atual.** A idempotência é “existe algum Admin?”, não “existe este e-mail?”. Se o e-mail do seed mudar depois do primeiro start, o admin antigo permanece e nenhum novo é criado. **Como seria em produção:** reconciliar por e-mail/ID ou tratar o seed como um comando administrativo separado.

## 6. Como o EF Core funciona na requisição

1. **Escopo.** `AddDbContext<AppDbContext>` (`Program.cs:10-11`) registra o contexto como scoped: um por requisição HTTP. O mesmo contexto é injetado no controller e no `AgendamentoService`, então ambos veem o mesmo cache de identidade.
2. **Consulta.** LINQ é traduzido para SQL. Exemplo real da checagem de conflito:

```csharp
var conflito = await _context.Agendamentos
    .AsNoTracking()
    .Where(a => a.LaboratorioId == novo.LaboratorioId
                && a.Data == novo.Data
                && a.Status == StatusAgendamento.Confirmado
                && novo.HoraInicio < a.HoraFim
                && novo.HoraFim > a.HoraInicio)
    .Select(a => new { a.HoraInicio, a.HoraFim, UsuarioNome = a.Usuario!.Nome })
    .FirstOrDefaultAsync();
```

O `Select` busca só três colunas e faz `JOIN` com `Usuario`; `AsNoTracking` evita rastrear o resultado, pois ele é apenas leitura (`Services/AgendamentoService.cs:42-55`).

3. **Tracking.** O contexto guarda uma cópia rastreada de cada entidade carregada. Alterar propriedades marca o objeto como `Modified`. `AsNoTracking()` é usado nas listagens (`AgendamentosController.cs:32`, `LaboratoriosController.cs:28`) porque não há intenção de salvar.
4. **Escrita.** `Add` marca `Added`; `SaveChangesAsync()` gera `INSERT/UPDATE/DELETE` e confirma em transação. Cada chamada é atômica; duas chamadas separadas não são uma transação única.
5. **Recarregar com navegação.** Depois do `INSERT`, o service busca o agendamento com `Include(a => a.Usuario)` e `Include(a => a.Laboratorio)` para montar o e-mail (`Services/AgendamentoService.cs:70-74`). Isso é necessário porque o objeto recém-criado só tem as FKs, não as entidades relacionadas.
6. **`FindAsync`.** Usado em edições/exclusões (`UsuariosController.cs:132`, `LaboratoriosController.cs:96`): retorna do cache de tracking se já carregado; caso contrário, consulta pela PK.

## 7. Helper `DbUpdateExceptionExtensions`

```csharp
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

(`Data/DbUpdateExceptionExtensions.cs:9-23`)

**Por que existe.** O controller checa duplicidade antes de inserir, mas duas requisições simultâneas podem passar pela checagem. O banco então rejeita o `INSERT` com `23505` (unique violation) ou o `DELETE` com `23503` (foreign key violation). Sem o helper, isso viraria um erro 500; com ele, o controller converte em erro de `ModelState` ou em aviso:

- `UsuariosController.cs:94-99` trata `23505` e usa o nome da constraint para apontar o campo (`AdicionarErroDuplicidade`, `:273-287`);
- `LaboratoriosController.cs:82-87` trata `23505` no `Numero`;
- `UsuariosController.cs:259-264` e `LaboratoriosController.cs:193-198` tratam `23503` como “existem agendamentos vinculados”.

É um exemplo de “a validação amigável é do app; a integridade é do banco”.

## 8. Por que não Repository/Unit of Work

- `DbContext` **é** a Unit of Work: acumula mudanças e confirma com `SaveChanges`.
- `DbSet<T>` **é** o repositório: expõe consultas, `Add`, `Remove`, `Find`.
- Não há segundo provedor nem necessidade de trocar o ORM; uma interface só teria uma implementação.
- Consultas com `Include`, `Select` e projeções ficariam menos expressivas atrás de métodos genéricos.
- O custo é concreto: mais arquivos, mais injeção, mais mapeamento e uma camada que o aluno teria de explicar sem ganho.

Onde a abstração **faz** sentido, ela existe: `IEmailService` isola um serviço externo que realmente pode ser trocado ou simulado. A diferença é ter um segundo consumidor/implementação plausível.

## 9. Limitações atuais

| Limitação | Consequência | Como seria em produção |
|---|---|---|
| Sem constraint de exclusão para sobreposição | Duas requisições concorrentes podem criar reservas sobrepostas; a regra só existe no service | Extensão `btree_gist` + `EXCLUDE USING gist (laboratorio_id WITH =, tsrange(...) WITH &&)` |
| Sem transação explícita entre checar e inserir | A checagem e o `INSERT` são operações separadas | Transação com isolamento `Serializable` ou constraint no banco |
| Sem concorrência otimista | Duas edições simultâneas: a última sobrescreve | Coluna de versão (`xmin` do PostgreSQL) e tratamento de conflito |
| `HoraFim > HoraInicio` só no service | Um `INSERT` direto no banco pode violar | `CHECK (hora_fim > hora_inicio)` |
| Sem índice composto para conflito | A consulta usa o índice da FK e filtra o resto | Índice em `(LaboratorioId, Data, Status)` |
| Seed não reconcilia e-mail | Mudar `SeedAdmin:Email` após o primeiro start não cria outro admin | Comando de seed idempotente por chave natural |
| `DateTime.Now`/`Today` no fuso do servidor | “Hoje” e “passado” variam com o ambiente | `TimeProvider` + fuso institucional fixo |

## Resumo em 5 pontos

1. Três entidades (`Usuario`, `Laboratorio`, `Agendamento`) e dois enums persistidos como `int`, com `DateOnly`/`TimeOnly` para evitar ambiguidade de fuso.
2. `AppDbContext` configura tabelas, tamanhos, índices únicos e FKs `Restrict`, deixando a integridade também no banco.
3. A migration `Inicial` cria o schema completo e é versionada; `MigrateAsync()` o aplica no startup.
4. O seed cria um único Admin, exige senha configurada e não duplica ao reiniciar.
5. O EF Core é scoped por requisição, traduz LINQ para SQL e usa `SaveChangesAsync`; a corrida de conflito e a ausência de transação explícita são limitações conhecidas.

## Arquivos para abrir

- `LaboratHora.Web/Models/Usuario.cs`, `Laboratorio.cs`, `Agendamento.cs`, `Papel.cs`, `StatusAgendamento.cs`
- `LaboratHora.Web/Data/AppDbContext.cs`
- `LaboratHora.Web/Data/SeedData.cs`
- `LaboratHora.Web/Data/DbUpdateExceptionExtensions.cs`
- `LaboratHora.Web/Migrations/20261204231458_Inicial.cs`
- `LaboratHora.Web/Services/AgendamentoService.cs`
- `LaboratHora.Web/Controllers/UsuariosController.cs` (tratamento de duplicidade e vínculo)
