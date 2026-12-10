# Refino visual e conformidade do LaboratHora

## Intenção

Melhorar a apresentação e a clareza de todas as telas do LaboratHora, mantendo o projeto simples de explicar e sem alterar os fluxos previstos no `SPEC.md`. A auditoria funcional também deve identificar e corrigir lacunas demonstráveis de requisitos.

## Objetivos

- Criar uma identidade visual acadêmica, sóbria e legível, sem aparência de template genérico.
- Melhorar hierarquia, navegação, formulários, filtros, tabelas, alertas, estados vazios e confirmações destrutivas.
- Preservar responsividade, acessibilidade básica e todos os comportamentos existentes que já atendem ao SPEC.
- Entregar um resumo final requisito a requisito, separando o que foi verificado por inspeção, build e navegação.

## Não objetivos

- Não adicionar SPA, framework JavaScript, biblioteca de ícones, fontes externas ou novas dependências.
- Não criar dashboard com métricas, sidebar, notificações, busca avançada ou funcionalidades fora do SPEC.
- Não alterar regras de negócio válidas nem introduzir novas camadas arquiteturais.

## Restrições

- ASP.NET Core MVC, Razor e Bootstrap 5 local.
- CSS próprio em `wwwroot/css/site.css`; HTML e classes Bootstrap nas views existentes.
- Nenhum segredo ou dado real novo no repositório.
- Mudanças funcionais somente quando houver evidência de divergência do `SPEC.md`.

## Abordagens consideradas

1. **Refino visual completo e consistente — escolhida pelo usuário.** Revisar o shell e as telas existentes, usando somente Razor, Bootstrap e CSS. Maior ganho de clareza e identidade sem mudar a arquitetura.
2. **Somente ajustes superficiais de CSS.** Menor diff, mas preservaria formulários e listagens genéricos; rejeitada por não atender ao objetivo de melhoria perceptível.
3. **Redesign estrutural com novos componentes e JavaScript.** Complexidade desnecessária e contrária ao SPEC; descartada.

## Desenho escolhido

- **Identidade:** fundo neutro levemente frio, superfícies brancas, azul-marinho para navegação e azul como ação principal; verde e vermelho continuam reservados a estados. Tipografia do sistema, títulos mais firmes, bordas discretas e foco visível.
- **Shell:** navbar com marca distinguível, links com estado ativo quando disponível pelo contexto da view, área de usuário mais clara e logout ainda por POST. Conteúdo centralizado com largura confortável e footer discreto.
- **Páginas públicas:** landing e login mais orientados à ação, explicando o acesso administrado sem elementos decorativos supérfluos.
- **Listagens:** cabeçalho com título, descrição curta e ação principal; filtros agrupados; tabelas com cabeçalho legível, ações consistentes e estado vazio útil. Manter `table-responsive`.
- **Formulários:** cartão simples, labels e ajudas visíveis, validação existente preservada, ações alinhadas e largura limitada para leitura.
- **Cancelamento e exclusão:** alerta e botão destrutivo com hierarquia inequívoca; resumo do registro antes da confirmação.
- **Acessibilidade:** preservar labels, `lang`, roles e escopo das tabelas; garantir contraste, foco por teclado e alvos utilizáveis no celular.

## Verificação

- `dotnet build LaboratHora.Web --nologo` sem erros ou warnings.
- Navegação desktop e móvel pela landing, login e telas autenticadas existentes.
- Conferência de overflow, menu móvel, formulários e ausência de erros no console.
- Correções funcionais, se necessárias, acompanhadas de verificação proporcional ao comportamento afetado.

## Decisões deixadas à implementação

Os espaçamentos exatos, pequenos textos de apoio e classes utilitárias podem ser ajustados conforme o resultado visual, sem criar novos fluxos ou dependências.
