# Navegação e Links

## Objetivo

O Markora trata dois tipos de navegação:

1. **Interna**: abrir outro Markdown local (por link no documento ou pela árvore)
2. **Externa**: abrir URL http/https/mailto no navegador padrão

## Histórico

- `NavigateToDocumentAsync(path)`: empilha o `_currentFilePath` antes de renderizar o destino.
- `BackButton_Click`: desempilha e chama `RenderAsync(previous)`.

Quando o usuário usa **Abrir** ou **drag-and-drop**, o histórico é limpo em `OpenRootDocumentAsync(...)`.

## Captura de cliques no HTML

O HTML injetado adiciona um listener de click:

- encontra o `<a href>` mais próximo
- ignora `href="#..."`
- cancela o evento e posta `open-link:<href>` para o host

No lado C#:

- `HandleLinkClickAsync(href)` decide o destino:
  - http/https/mailto → `Launcher.LaunchUriAsync`
  - `file://` → tenta resolver Markdown local
  - relativo/sem esquema → tenta resolver e navegar

## Resolução de caminhos

`TryResolveMarkdownTarget(href, out markdownPath)`:

- remove fragment (`#...`)
- aceita:
  - caminhos relativos
  - caminhos absolutos
  - `file://...`
- combina com o diretório do arquivo atual (`_currentFilePath`)
- se não houver extensão, assume `.md`
- valida existência no disco

### Observação

Atualmente, links sem extensão assumem `.md`. Se você quiser suportar `.markdown` também nesse fallback, este é o ponto de alteração.

## Navegação via árvore (TreeView)

- Arquivos do painel são `DocItem`.
- Ao invocar um item (`FolderTree_ItemInvoked`), a janela chama `NavigateToDocumentAsync(doc.FilePath)`.

Veja também: [[Renderizacao]] e [[PaineisESplitters]].
