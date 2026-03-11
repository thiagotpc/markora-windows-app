# Compilação (executável portável)

Este documento descreve como gerar uma build **portável** do Markora (pasta com o executável + dependências), usando `dotnet publish`.

## Comando padrão

Execute a partir da raiz do repositório:

```powershell
dotnet publish .\Markora.csproj -o .\artifacts\markora-v1.0.0-win-x64-portable -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:Platform=x64 -p:WindowsAppSDKSelfContained=true
```

## O que cada parâmetro faz

- `dotnet publish`
  - Compila e “publica” o app em uma pasta pronta para distribuição (mais do que apenas `build`).

- `.\Markora.csproj`
  - Projeto a ser publicado.

- `-o .\artifacts\markora-v1.0.0-win-x64-portable`
  - Diretório de saída.
  - Dica: ajuste a parte `v1.0.0` conforme a versão que você está gerando.

- `-c Release`
  - Usa a configuração `Release` (otimizações habilitadas).

- `-r win-x64`
  - Define o *Runtime Identifier* (RID) como `win-x64`.
  - Isso faz o publish gerar uma saída específica para Windows 64-bit.

- `--self-contained true`
  - Gera uma saída **self-contained** (inclui o runtime do .NET), para que o app rode mesmo sem .NET previamente instalado.

- `-p:PublishTrimmed=false`
  - Desativa *trimming* (remoção de código não utilizado).
  - Em apps WinUI/WebView2 e cenários com reflexão, trimming pode quebrar funcionalidades se não houver uma configuração bem controlada.

- `-p:Platform=x64`
  - Força a plataforma MSBuild para `x64`.
  - Ajuda a manter consistência com o `-r win-x64` e com os artefatos gerados.

- `-p:WindowsAppSDKSelfContained=true`
  - Publica o app incluindo as dependências do Windows App SDK junto ao output (cenário unpackaged/portável).

## Resultado

Após o comando, a pasta `artifacts/markora-v1.0.0-win-x64-portable/` conterá o executável e os arquivos necessários para executar o Markora nessa arquitetura.
