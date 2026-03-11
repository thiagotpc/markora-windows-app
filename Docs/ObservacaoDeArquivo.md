# Observação de arquivo e recarregamento automático

## Objetivo

Quando um arquivo Markdown está aberto, o Markora observa mudanças no disco e recarrega a visualização automaticamente.

## Como funciona

### Início

`StartWatchingCurrentFile()`:

- para qualquer watcher anterior (`StopWatching()`)
- se `_currentFilePath` é válido:
  - cria `FileSystemWatcher(dir, name)`
  - observa `LastWrite`, `Size`, `FileName`
  - registra handlers:
    - `Changed`
    - `Renamed`
    - `Deleted`

### Debounce

Mudanças em arquivo podem disparar múltiplos eventos em sequência. Para evitar múltiplas renderizações:

- `OnWatchedFileChanged` reinicia um `Timer`
- após `_reloadDebounce` (350ms), faz enqueue no `DispatcherQueue`
- se o arquivo ainda existe, chama `RenderAsync(_currentFilePath)`

### Renomeado / Excluído

`OnWatchedFileRenamedOrDeleted`:

- chama `StopWatching()`
- volta para a tela de boas-vindas: `RenderAsync(null)`

## Dica de evolução

Se você quiser observar toda a pasta (ex.: atualizar árvore de arquivos automaticamente), este módulo é o ponto inicial.

Veja também: [[Renderizacao]] e [[JanelaPrincipal]].
