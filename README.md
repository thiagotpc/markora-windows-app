# Markora

[Read this in English (en-US)](README.en-US.md)

![Logo do Markora](Assets/StoreLogo.scale-400.png)

O **Markora** é um visualizador *offline-first* de Markdown para Windows (WinUI 3 + .NET 8 + WebView2).

O projeto é intencionalmente um **viewer** (não é editor), com foco em simplicidade, performance e experiência nativa.

Obtenha a versão compilada em [markora.app.br](https://markora.app.br)!

## Recursos

- Abrir arquivos `.md` e `.markdown` (Explorer, botão **Abrir** e *drag-and-drop*)
- Renderização offline (Markdig + WebView2)
- Realce de sintaxe (highlight.js offline)
- Suporte a tabelas (GFM)
- Sintaxe Wiki (estilo Obsidian)
  - Links: `[[documento]]` / `[[documento|rótulo]]`
  - Imagens: `![[imagem.png]]`
- Sumário (TOC) com rolagem para títulos
- Painel **Arquivos** para navegar na pasta do documento
- Histórico (botão **Voltar**)
- Links externos abrem no navegador padrão
- Recarregamento automático ao salvar o arquivo (FileSystemWatcher)

## Stack / Tecnologias

- WinUI 3 (Windows App SDK)
- .NET 8
- WebView2
- Markdig
- highlight.js
- Empacotamento MSIX

## Desenvolvimento

Pré-requisitos:

- Windows 10/11
- Visual Studio 2022 (workload: Windows App SDK / WinUI 3)
- .NET 8

Para rodar localmente:

1. Abra `Markora.csproj` no Visual Studio.
2. Compile/execute em `Debug`.

## Documentação

- Documentação técnica: `Docs/README.md` (os arquivos em `Docs/` usam links no formato `[[...]]` e podem ser lidos no próprio Markora)
- Termos de uso: `TERMS.lang-pt-BR.md` / `TERMS.lang-en-US.md`
- Política de privacidade: `PRIVACY.lang-pt-BR.md` / `PRIVACY.lang-en-US.md`
- Avisos de terceiros: `THIRD-PARTY-NOTICES.lang-pt-BR.md` / `THIRD-PARTY-NOTICES.lang-en-US.md`

## Contribuição

- Guia: `CONTRIBUTING.md`
- Código de conduta: `CODE_OF_CONDUCT.md`

## Licença

Licenciado sob **GPLv3**. Veja `LICENSE`.
