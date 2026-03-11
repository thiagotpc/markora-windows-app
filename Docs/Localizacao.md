# Localização (múltiplos idiomas)

## Visão geral

O Markora suporta múltiplos idiomas para:

- **Interface (XAML)**: strings em `.resw` usando `x:Uid`
- **Conteúdo embutido**:
  - `Assets/Welcome.lang-<lang>.md`
  - Documentos legais (ex.: `TERMS.lang-<lang>.md`, `PRIVACY.lang-<lang>.md`)

O idioma selecionado pelo usuário é persistido e aplicado na inicialização.

## Onde ficam as traduções

### UI (XAML)

Os recursos de string ficam em:

- `Strings/pt-BR/Resources.resw`
- `Strings/en-US/Resources.resw`

O XAML usa `x:Uid` para mapear controles → chaves no `.resw`.
Exemplos de chaves:

- `MainWindow_OpenLabel.Text`
- `MainWindow_BackButton.ToolTipService.ToolTip`

Observação: textos “hard-coded” no XAML (atributo `Text="..."`) são apenas fallback/design-time; em runtime o valor vem do `.resw`.

### Welcome (Assets)

O conteúdo de boas-vindas é carregado de:

- `Assets/Welcome.lang-pt-BR.md`
- `Assets/Welcome.lang-en-US.md`

A escolha é feita em `MainWindow.LoadWelcomeMarkdown()`.

> Observação (MRT/PRI): para que o gerador de `resources.pri` reconheça o qualificador de idioma,
> o nome do arquivo precisa conter `lang-` (ex.: `Welcome.lang-en-US.md`).
> O app mantém um fallback de compatibilidade para o padrão antigo `Welcome.<lang>.md`, mas o padrão recomendado é `lang-`.

### Documentos legais

A janela `LegalWindow` tenta resolver um arquivo localizado antes do “original”:

- Ex.: `TERMS.md` → tenta `TERMS.lang-en-US.md`, `TERMS.lang-pt-BR.md`, etc.

A resolução é feita em `LegalWindow.ResolveLocalizedPath(...)`.

> Observação (MRT/PRI): assim como no Welcome, o padrão recomendado é usar `lang-<BCP47>` no nome do arquivo.

## Como o idioma é escolhido

A lógica de idioma fica centralizada em `Localization.cs`:

- `Localization.GetPrimaryLanguageTag(...)`
  - Retorna o idioma efetivo atual (considerando override do usuário)
- `Localization.GetLanguageCandidates()`
  - Lista de idiomas tentados para localizar arquivos
  - Inclui fallback por família (ex.: `en-*` → `en-US`, `pt-*` → `pt-BR`)
- `Localization.GetLanguageDisplayName(tag)`
  - Nome amigável exibido no botão/menu (ex.: “Português (Brasil)”, “English (United States)”) 

## Persistência e alternância pelo usuário

### Persistência

A seleção do idioma é persistida em:

- `ApplicationData.Current.LocalSettings.Values["LanguageOverride"]`

### Alternância (menu de idioma)

A alternância fica na `MainWindow`:

- O botão mostra o nome amigável do idioma atual.
- Ao selecionar um idioma, o app:
  1. Persiste `LanguageOverride`
  2. Reinicia o aplicativo com argumentos:
     - `--lang <tag>`
     - `--file "<path>"` (quando existe documento aberto)

A estratégia de restart é intencional: em WinUI 3 / Windows App SDK, mudar idioma dentro do mesmo processo pode não re-resolver recursos `x:Uid` de forma consistente.

### Startup (`App.OnLaunched`)

No startup, `App.OnLaunched(...)`:

1. Lê `--lang`/`--file` da linha de comando (se existir)
2. Caso não exista `--lang`, usa `LocalSettings["LanguageOverride"]`
3. Aplica o idioma *antes* de criar a `MainWindow`, ajustando:

- `Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride`
- `Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride`
- `Windows.ApplicationModel.Resources.Core.ResourceContext` (qualifier `Language` + `Reset`)
- `Windows.ApplicationModel.Resources.Core.ResourceManager.Current.DefaultContext.QualifierValues["Language"]` + `Reset`
- `CultureInfo.DefaultThreadCurrentCulture` / `DefaultThreadCurrentUICulture`

Isso garante que a UI (`.resw`) e o conteúdo localizado sejam carregados no idioma esperado.

## Como adicionar um novo idioma

### 1) Criar os recursos de UI

1. Crie a pasta `Strings/<lang-tag>/`
2. Crie `Strings/<lang-tag>/Resources.resw`
3. Copie as chaves existentes (ex.: de `Strings/en-US/Resources.resw`) e traduza os valores

Regras importantes:

- As chaves devem manter exatamente o mesmo nome (ex.: `MainWindow_OpenLabel.Text`)
- O `<lang-tag>` deve ser um BCP-47 válido (ex.: `es-ES`, `fr-FR`)

### 2) (Opcional) Adicionar Welcome localizado

Crie:

- `Assets/Welcome.lang-<lang-tag>.md`

### 3) (Opcional) Adicionar docs legais localizados

Para cada doc legal, crie a variação localizada ao lado do original:

- `TERMS.lang-<lang-tag>.md`
- `PRIVACY.lang-<lang-tag>.md`
- `THIRD-PARTY-NOTICES.lang-<lang-tag>.md`

Se você mantiver um “arquivo base” sem idioma (ex.: `TERMS.md`), ele será usado como fallback
quando não houver uma variante localizada encontrada para o idioma atual.

### 4) Expor o idioma no menu

Atualmente o menu de idiomas é explícito (pt-BR/en-US) em `MainWindow.xaml`.
Para adicionar um idioma novo:

- Adicione um `ToggleMenuFlyoutItem` com:
  - `Tag="<lang-tag>"`
  - `Text` (nome amigável)

E (recomendado):

- Atualize `Localization.GetLanguageDisplayName(...)` com um nome amigável fixo (principalmente se quiser controlar a forma como aparece no menu).

## Teste rápido (linha de comando)

Você pode iniciar o app forçando idioma/arquivo:

- `Markora.exe --lang en-US`
- `Markora.exe --lang pt-BR --file "C:\\path\\doc.md"`
