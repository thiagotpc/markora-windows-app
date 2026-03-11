# Arquitetura

## Visão geral

O Markora é um visualizador de Markdown para Windows, implementado em **WinUI 3** (Windows App SDK) com **.NET 8**.

A arquitetura é propositalmente simples e centrada em uma janela:

- `App` (bootstrap)
- `MainWindow` (UI principal + lógica)
- `AboutWindow` (janela “Sobre”)
- `SplitterThumb` (componente mínimo de splitter)

A renderização de Markdown é feita com:

- **Markdig**: transforma Markdown em HTML
- **WebView2**: exibe o HTML gerado

## Fluxo principal (alto nível)

1. O `App.OnLaunched(...)` interpreta argumentos de linha de comando e tenta obter um caminho de arquivo.
2. O `App` cria `new MainWindow(startupFilePath)`.
3. Na primeira ativação (`MainWindow_Activated`), a janela chama `RenderAsync(...)`.
4. `RenderAsync`:
   - lê o Markdown (ou carrega o “Welcome”)
   - pré-processa sintaxe wiki
   - renderiza HTML (Markdig)
   - injeta IDs nos headings e monta o TOC
   - constrói o HTML final (com CSS/JS) e navega no `WebView2`

## Componentes e responsabilidades

### `App`

- Responsável por bootstrap e criação da janela principal.
- Propriedade: `StartupFilePath` (quando há caminho inicial).
- Aplica idioma selecionado pelo usuário (ver [[Localizacao]]).

### `MainWindow`

Concentra os principais comportamentos:

- Abertura de arquivo (botão Abrir e drag-and-drop)
- Renderização e exibição no WebView2
- Navegação interna (links) + histórico (botão Voltar)
- Painel de arquivos (TreeView) e painel de sumário/TOC
- Redimensionamento de painéis via splitters
- Observação do arquivo atual e recarregamento automático
- Alternância de idioma via seletor na barra superior (ver [[Localizacao]]).

### `AboutWindow`

- Janela dedicada para informações do aplicativo.
- Abre links externos via `Launcher.LaunchUriAsync`.

### `SplitterThumb`

- Um `Grid` que encapsula o cursor de redimensionamento.
- O comportamento de arrastar é implementado na `MainWindow`.

## Decisões importantes

### HTML + WebView2

O HTML final é gerado em memória e carregado com `WebView2.NavigateToString(html)`. Isso simplifica o empacotamento.

### Mapeamento de recursos locais (Virtual Host)

Para permitir que o HTML carregue imagens/recursos locais referenciados no Markdown, é usado:

- `VirtualHostName = "markora.local"`
- `WebView2.CoreWebView2.SetVirtualHostNameToFolderMapping(...)`

Assim, o HTML pode usar `<base href="https://markora.local/" />` e links relativos funcionam para assets do diretório do documento.

## Próximos pontos de evolução

- Separar lógica de renderização e navegação para serviços (facilita testes)
- Cache do HTML/TOC para evitar recomputação em arquivos grandes
- Suporte a múltiplas abas ou múltiplas janelas

Veja também: [[JanelaPrincipal]], [[Renderizacao]], [[Navegacao]].
