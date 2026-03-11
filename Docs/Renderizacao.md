# Renderização (`RenderAsync`)

## Objetivo

`MainWindow.RenderAsync(string? filePath)` é o pipeline principal que:

- obtém o Markdown (arquivo ou welcome)
- transforma em HTML
- injeta ids/TOC
- monta uma página HTML completa
- exibe no `WebView2`

## Etapas

### 1) Escolha da origem

- Se `filePath` existe e é válido:
  - `md = File.ReadAllText(filePath)`
  - `Title = "Markora — <nome do arquivo>"`
- Caso contrário:
  - carrega `Assets/Welcome.lang-<tag>.md` (com fallback para `Assets/Welcome.md`)
  - `Title = "Markora"`

### 2) Pré-processamento “wiki”

`PreprocessWikiSyntax(md)` converte:

- `![[...]]` em `![](caminho)`
- `[[doc]]` ou `[[doc|Label]]` em `[Label](doc.md)`

Isso permite que o Markdig processe como Markdown padrão.

### 3) Markdig → HTML

O pipeline atual é:

- `new MarkdownPipelineBuilder().UseAdvancedExtensions().Build()`

A saída é `htmlBody`.

### 4) Heading IDs + TOC

`InjectHeadingIdsAndExtractToc(htmlBody, tocItems)`:

- procura headings `h1`..`h4`
- garante que tenham atributo `id`
- cria IDs únicos via `Slugify(...)` + `CreateUniqueId(...)`
- extrai itens para o TOC

O TOC é então convertido em árvore de UI em `UpdateToc(...)`.

### 5) HTML final (CSS/JS)

O HTML final é montado em string e inclui:

- CSS de highlight (`Assets/css/github.css`)
- JS highlight (`Assets/js/highlight.min.js`)
- JS de hotkeys (F5 e Ctrl+R) para recarregar
- JS para interceptar cliques em links (`open-link:`)

### 6) Exibição no WebView2

- `await Viewer.EnsureCoreWebView2Async()`
- `UpdateVirtualHostMapping(currentDirectory)`
- `Viewer.NavigateToString(html)`

O mapeamento de host virtual permite carregar recursos locais (ex.: imagens) pelo `base href`.

## Integração WebView ↔ App (mensagens)

O HTML posta mensagens usando `window.chrome.webview.postMessage(...)`.

No app:

- `WebMessageReceived`: trata `reload` e `open-link:<href>`
- `NavigationStarting`: cancela e abre links http/https externamente

Veja também: [[Navegacao]].
