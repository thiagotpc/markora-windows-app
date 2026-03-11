# Janela Principal (`MainWindow`)

## Estrutura de UI (XAML)

A janela é composta por:

1. Barra de comandos superior (`CommandBar`)
2. Área de conteúdo (Grid com colunas)

### Barra superior

A barra superior usa um `CommandBar`, mas o conteúdo é composto manualmente para permitir:

- Grupo à esquerda: **Abrir**, **Voltar**, **Arquivos**
- Grupo à direita: **TOC**, **Idioma**, **Sobre**

Observação: o alinhamento da direita é garantido forçando a largura do container (`TopCommandBarContentGrid`) em `TopCommandBar_SizeChanged`.

### Área principal (colunas)

A área principal possui colunas para:

- Painel de arquivos (`FolderPane`)
- Splitter do painel de arquivos (`FolderSplitter`)
- Visualizador (`Viewer` - `WebView2`)
- Splitter do TOC (`TocSplitter`)
- Painel TOC (`TocPane`)

As larguras dos painéis são persistidas em `ApplicationData.Current.LocalSettings`.

## Principais eventos e handlers

### Abertura de arquivo

- `OpenButton_Click`: abre um `FileOpenPicker` filtrando `.md` e `.markdown`.
- Drag-and-drop:
  - `Root_DragOver`: define UI do drag
  - `Root_Drop`: valida o item e chama a abertura

Ambos chamam `OpenRootDocumentAsync(path)`, que:

- limpa o histórico (`_history.Clear()`)
- redefine a pasta base do painel de arquivos (`_folderBaseDirectory`)
- chama `RenderAsync(path)`

### Histórico

- `NavigateToDocumentAsync(path)`: navegação “normal” (empilha o arquivo atual em `_history`).
- `BackButton_Click`: desempilha e renderiza o arquivo anterior.

### TOC / Arquivos

- `TocToggleButton_Checked` / `Unchecked`: mostra/oculta TOC.
- `FolderToggleButton_Checked` / `Unchecked`: mostra/oculta painel de arquivos.

## Como localizar responsabilidades no código

- Renderização: `RenderAsync(...)` (veja [[Renderizacao]])
- Resolução de links: `HandleLinkClickAsync(...)` e `TryResolveMarkdownTarget(...)` (veja [[Navegacao]])
- Splitters: handlers `FolderSplitter_*` e `TocSplitter_*` (veja [[PaineisESplitters]])
- Watcher: `StartWatchingCurrentFile()` e `OnWatchedFileChanged(...)` (veja [[ObservacaoDeArquivo]])
