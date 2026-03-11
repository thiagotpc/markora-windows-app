# Contribuindo com o Markora

Obrigado por considerar contribuir com o **Markora**.

O Markora é um visualizador *offline-first* de Markdown para Windows (WinUI 3 + .NET 8 + WebView2). O foco do projeto é **leitura** (não é editor), com boa performance, segurança e experiência nativa.

## Como ajudar

- Reportar bugs e regressões
- Sugerir melhorias de UX
- Implementar correções e novas features (pequenas e bem delimitadas)
- Melhorar documentação (README, telas, termos, privacidade)

Antes de participar, leia também o nosso **Código de Conduta** em `CODE_OF_CONDUCT.md`.

## Antes de abrir uma issue

1. Verifique se já existe issue semelhante.
2. Informe:
   - versão do Windows
   - arquitetura (x64/ARM64)
   - como o app foi obtido (build local/MSIX)
   - arquivo `.md` de exemplo (se possível, **sem conteúdo sensível**)
   - logs/stack trace (se houver)

### Categorias úteis

Para facilitar a triagem e a organização, ao abrir uma issue tente indicar **a área afetada** (itens abaixo) e aplique **labels do GitHub** quando possível.

Labels sugeridas (padrão do GitHub): **bug**, **documentation**, **enhancement**, **question**.

- **Links e navegação** (externos, wiki links, histórico)
- **Imagens** (wiki images, caminhos relativos, permissões do WebView2)
- **Renderização** (Markdig, HTML gerado, TOC)
- **Empacotamento** (MSIX, assets, associações)

## Fluxo de desenvolvimento

### Requisitos

- Windows 10/11
- Visual Studio 2022 com workload de WinUI / Windows App SDK
- .NET 8

### Rodando localmente

- Abra a solução/projeto e compile em `Debug`.
- O app usa WebView2; certifique-se de ter runtime do Edge/WebView2 instalado.

### Branches / Pull Requests

- Crie uma branch a partir de `master`.
- PRs pequenos (idealmente < 300 linhas) são preferidos.
- Para features maiores, abra uma issue antes para alinhamento.

### Checklist do PR

- [ ] O projeto compila (`Release` e `Debug` se possível)
- [ ] Não quebra o modo offline
- [ ] Não introduz dependências desnecessárias
- [ ] Evita acesso amplo a arquivos por padrão (princípio do menor privilégio)
- [ ] Atualiza documentação (quando necessário)
- [ ] Não inclui arquivos de teste grandes ou dados pessoais

## Diretrizes técnicas (importantes para o Markora)

### Offline-first

- Evite bibliotecas/recursos que dependam de CDN.
- JS/CSS deve ser carregado localmente (como já é feito com `Assets/css` e `Assets/js`).

### WebView2 e segurança

- Recursos locais (imagens) devem ser carregados por mapeamento de host virtual (ex.: `SetVirtualHostNameToFolderMapping`).
- Links externos devem abrir no navegador padrão.
- Não execute conteúdo remoto por padrão.
- Prefira HTML/JS mínimo necessário.

### Compatibilidade

- O app deve funcionar em x86/x64/ARM64.
- Evite APIs exclusivas de versões muito recentes do Windows, a menos que seja necessário.

### Estilo de código

- Siga o estilo já presente no repositório.
- Evite comentários desnecessários; prefira nomes claros.
- Em mudanças relacionadas a UI, mantenha o XAML simples.

## Licença

Ao contribuir, você concorda que sua contribuição será licenciada sob a **GPLv3** (consulte `LICENSE`).

## Distribuição comercial (ex.: Microsoft Store)

- Contribuições para este repositório são voluntárias e **não conferem direito** a compensação, royalties, participação em receita, ou co-propriedade de listagens/contas em lojas (ex.: Microsoft Store).
- O mantenedor pode distribuir o aplicativo gratuitamente ou de forma comercial, desde que em conformidade com a licença do projeto.
- Ao enviar contribuições (PRs), você concorda que elas podem ser incluídas em builds públicos e distribuídas por diferentes canais.

## Segurança e privacidade

- Não adicione telemetria sem discussão explícita.
- Evite logar caminhos completos ou conteúdo do arquivo do usuário.
- Se encontrar vulnerabilidade, prefira abrir issue com detalhes mínimos e aguarde orientação do mantenedor.
