# Markora

[Leia em Português (pt-BR)](README.md)

![Markora logo](Assets/StoreLogo.scale-400.png)

**Markora** is an *offline-first* Markdown viewer for Windows (WinUI 3 + .NET 8 + WebView2).

This project is intentionally a **viewer** (not an editor), focused on simplicity, performance, and a native Windows experience.

Get the compiled version at [markora.app.br](https://markora.app.br)!

## Features

- Open `.md` and `.markdown` files (Explorer, **Open** button, and drag-and-drop)
- Offline rendering (Markdig + WebView2)
- Syntax highlighting (offline highlight.js)
- Tables (GFM)
- Wiki syntax (Obsidian-style)
  - Links: `[[document]]` / `[[document|label]]`
  - Images: `![[image.png]]`
- Table of contents (TOC) with heading scroll
- **Files** pane to navigate the document folder
- History navigation (**Back** button)
- External links open in the default browser
- Auto reload on file save (FileSystemWatcher)

## Stack / Technologies

- WinUI 3 (Windows App SDK)
- .NET 8
- WebView2
- Markdig
- highlight.js
- MSIX packaging

## Development

Prerequisites:

- Windows 10/11
- Visual Studio 2022 (Windows App SDK / WinUI 3 workload)
- .NET 8

To run locally:

1. Open `Markora.csproj` in Visual Studio.
2. Build/run in `Debug`.

## Documentation

- Technical docs: `Docs/README.md` (files under `Docs/` use `[[...]]` links and can be read inside Markora)
- Terms of use: `TERMS.lang-pt-BR.md` / `TERMS.lang-en-US.md`
- Privacy policy: `PRIVACY.lang-pt-BR.md` / `PRIVACY.lang-en-US.md`
- Third-party notices: `THIRD-PARTY-NOTICES.lang-pt-BR.md` / `THIRD-PARTY-NOTICES.lang-en-US.md`

## Contributing

- Guide: `CONTRIBUTING.md`
- Code of conduct: `CODE_OF_CONDUCT.md`

## License

Licensed under **GPLv3**. See `LICENSE`.
