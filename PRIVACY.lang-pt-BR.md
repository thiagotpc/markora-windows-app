# Política de Privacidade — Markora (pt-BR)

## 1. Visão geral

O Markora é um visualizador de arquivos Markdown que renderiza conteúdo local usando Markdig + WebView2.

Este documento descreve como o aplicativo trata dados e quais componentes podem processar informações.

## 2. Coleta de dados pelo Markora

O Markora, por padrão:

- **não solicita cadastro**;
- **não exige login**;
- **não coleta intencionalmente dados pessoais** do usuário;
- **não envia** o conteúdo dos seus arquivos Markdown para servidores do autor.

O conteúdo é processado localmente no dispositivo.

## 3. WebView2 (Microsoft Edge)

O Markora utiliza o **Microsoft WebView2 Runtime** para exibir HTML renderizado localmente.

O WebView2 é um componente da Microsoft e pode, dependendo das configurações do sistema e políticas do runtime, coletar dados de diagnóstico/telemetria conforme as políticas da Microsoft.

Para mais informações:

- https://learn.microsoft.com/microsoft-edge/webview2/concepts/data-privacy
- Política de Privacidade da Microsoft: https://privacy.microsoft.com/

## 4. Links externos

Quando você clica em um link externo (http/https/mailto), o Markora abre o link no navegador padrão do sistema.

A partir desse momento, a navegação e qualquer coleta de dados passam a depender do site acessado e do navegador.

## 5. Arquivos locais

O Markora acessa:

- arquivos `.md`/`.markdown` selecionados pelo usuário;
- imagens/recursos locais referenciados por caminhos relativos.

Esses arquivos permanecem no seu dispositivo.

## 6. Contato

Em caso de dúvidas:

- https://github.com/thiagotpc/markora-windows-app/issues
