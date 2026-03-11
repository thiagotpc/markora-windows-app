# Painéis e Splitters

## Painel de Arquivos

Componentes principais:

- `FolderPane`: container visual
- `FolderTree`: `TreeView` com documentos e pastas
- `FolderSplitter`: `SplitterThumb` que recebe eventos de ponteiro
- `FolderColumn` / `FolderSplitterColumn`: colunas do grid

### Mostrar / ocultar

`ApplyFolderVisibility(show)`:

- Ao ocultar, persiste a largura atual (`SaveFolderWidth`)
- Ajusta:
  - `FolderPane.Visibility`
  - `FolderSplitter.Visibility`
  - `FolderColumn.Width/MinWidth`
  - `FolderSplitterColumn.Width`

### Redimensionar

Handlers `FolderSplitter_Pointer*`:

- ao pressionar, captura ponteiro e grava posição inicial
- ao mover, calcula delta, aplica clamp (min/max)
- ao soltar/capture lost, salva a largura

O clamp de largura considera se o TOC está visível para evitar que os painéis “invadam” a área do viewer.

## Painel TOC

Componentes principais:

- `TocPane`: container visual
- `TocTree`: `TreeView` com headings
- `TocSplitter`: `SplitterThumb`
- `TocColumn` / `SplitterColumn`

### Mostrar / ocultar

`ApplyTocVisibility(show)`:

- Ao ocultar, persiste largura atual (`SaveTocWidth`)
- Ajusta:
  - visibilidade do painel/splitter
  - `SplitterColumn.Width`
  - `TocColumn.Width`
  - `TocColumn.MinWidth` (quando oculto fica `0` para não reservar espaço)

### Redimensionar

Handlers `TocSplitter_Pointer*` usam lógica semelhante ao painel de arquivos:

- captura ponteiro
- calcula delta (note que o delta é invertido, pois o splitter fica à esquerda do TOC)
- aplica clamp com `TocMinWidth`

## Cursor de resize

O componente `SplitterThumb` expõe `SetResizeCursor(bool)` para alternar o cursor `SizeWestEast`.

Veja também: [[JanelaPrincipal]].
