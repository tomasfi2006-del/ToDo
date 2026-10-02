# Teta

Uma app de tarefas para Windows, ao estilo do Things, feita em **WinUI 3** (Windows App SDK) e **.NET 10**.

As funcionalidades estão a ser reconstruídas de raiz, por rondas.

**Ronda 1, criar:**
- **Criar** com o botão **Nova tarefa** ou `Ctrl+N`: título, notas, "Quando" (Entrada, Hoje, Esta noite, Amanhã, um dia à escolha, A qualquer altura, Algum dia), prazo, etiquetas e checklist.
- **Ver** cada tarefa na sua lista. As tarefas agendadas passam sozinhas para **Hoje** quando chega o dia.
- **Guardar** automaticamente em `teta.json`.

**Ronda 2, concluir, editar e apagar:**
- **Concluir** na bolinha. A tarefa fica riscada na lista até ao fim do dia e no dia seguinte passa para o **Registo**, agrupada pelo dia em que a acabaste.
- **Editar** clicando na tarefa. Abre-se um painel à direita com os mesmos campos do criador; as alterações gravam-se sozinhas. Em janelas estreitas o painel ocupa o lugar da lista.
- **Apagar** manda a tarefa para o **Lixo**, com "Desfazer" no aviso. No Lixo dá para **restaurar**, **apagar de vez** ou **esvaziar** tudo (com confirmação).
- **Virar o dia**: à meia-noite, ou ao acordar o PC, o Hoje, as contagens, "Hoje/Amanhã" e os prazos atualizam-se sem reiniciar.

Listas próprias e pesquisa vêm nas próximas rondas. Por agora esses controlos aparecem desativados.

## Requisitos

- Windows 10 1809 (build 17763) ou mais recente.
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).
- Opcional: Visual Studio 2022 17.14+ ou Visual Studio 2026 com a carga de trabalho "Desenvolvimento de aplicações Windows".

## Correr

```powershell
dotnet run --project Teta.csproj
```

No Visual Studio, abre `Teta.csproj` e usa o perfil **Teta (Package)**. O perfil **Teta (Unpackaged)** corre sem instalar o pacote MSIX.

Para medir o arranque, usa uma build Release. Em Debug o JIT torna tudo mais lento.

> **Release num clone novo.** Em Release o projeto liga `PublishTrimmed`, que exige uma app self-contained. Essa definição vem dos perfis `Properties/PublishProfiles/*.pubxml`, que o `.gitignore` deixa fora do repositório. Sem eles, `dotnet build -c Release` falha com NETSDK1102; usa `-p:SelfContained=true`, como faz o CI.

## Teclado

| Tecla | O que faz |
|---|---|
| `Ctrl+N` | Abre o criador (ou volta ao título) |
| `Enter` no título ou nas etiquetas do criador | Cria a tarefa e deixa o criador aberto para a seguinte |
| `Ctrl+Enter` no criador | Cria a tarefa e fecha |
| `Esc` no criador | Fecha; o rascunho fica guardado até criares ou descartares |
| `Esc` no painel de detalhes | Fecha o painel |
| `Enter` no título do painel | Passa para as notas |
| `Enter` num item da checklist | Vai para a linha de adicionar outro item |

## Estrutura

| Pasta | O quê |
|---|---|
| `Teta.Core/` | Tudo o que não depende do WinUI: modelos (`TodoItem`, `PtDates`, `TagText`), o rascunho do criador (`TaskDraft`), que tarefas cada lista mostra (`TaskViews`), as linhas da lista (`RowCollection`) e o ficheiro de dados (`TodoRepository`). Compila e é testado em qualquer sistema. |
| `Teta.Tests/` | Testes xUnit do núcleo. |
| `Services/TodoStore.cs` | Tem as tarefas em memória: lê o ficheiro em background no arranque e grava com debounce, fora da thread de UI. |
| `ViewModels/` | Estado da página (`MainViewModel`), do criador (`ComposerViewModel`) e do painel de detalhes (`EditorViewModel`). |
| `MainPage.xaml`, `TaskDetailsPane.xaml`, `MainWindow.xaml` | Interface: a página com as listas e o criador, e o painel de detalhes. |
| `App.xaml`, `Styles.xaml` | Cores das listas para claro, escuro e alto contraste, e os estilos partilhados. |

```powershell
dotnet test Teta.Tests
```

## Dados

- Instalada (MSIX): na pasta de dados da app, `ApplicationData.LocalFolder`.
- Sem pacote: `%LOCALAPPDATA%\Teta`.

O ficheiro é `teta.json`. A escrita é atómica: primeiro vai para um `.tmp` e depois troca. Se o ficheiro estiver danificado, é copiado para `teta.corrupt-<data>.json` antes de se começar de novo. Se não puder ser lido, ou tiver sido escrito por uma versão mais recente, a app não grava por cima. Uma exceção não tratada fica registada em `crash.log`, na mesma pasta.

## Integração contínua

A cada push, `.github/workflows/ci.yml`:

1. corre os testes do núcleo em Linux;
2. compila a app em Windows como o Visual Studio a compila (empacotada);
3. compila uma cópia sem pacote e corre um teste de fumo (`.github/scripts/smoke.ps1`) com UI Automation:
   - abre a app e cria uma tarefa com o teclado;
   - abre-a no painel, muda-lhe o nome e conclui-a;
   - apaga outra e confirma que está no Lixo;
   - reinicia e confirma o que ficou guardado.

   Pelo caminho verifica que nada se sobrepõe. As capturas de ecrã ficam no artefacto `screenshots` da execução.

As versões dos pacotes NuGet estão fixas em `Teta.csproj`. Atualiza-as de propósito, não por acaso.
