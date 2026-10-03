# Teta

Uma app de tarefas para Windows, ao estilo do Things, feita em **WinUI 3** (Windows App SDK) e **.NET 10**.

As funcionalidades estão a ser reconstruídas de raiz, por rondas.

**Ronda 1, criar:**
- **Criar** com o botão **Nova tarefa** ou `Ctrl+N`: título, notas, "Quando" (Entrada, Hoje, Esta noite, Amanhã, um dia à escolha, A qualquer altura, Algum dia), prazo, etiquetas e checklist.
- **Ver** cada tarefa na sua lista. As tarefas agendadas passam sozinhas para **Hoje** quando chega o dia.
- **Guardar** automaticamente em `teta.json`.

**Ronda 2, concluir, editar e apagar:**
- **Concluir** na bolinha. A tarefa fica riscada na lista até ao fim do dia e no dia seguinte passa para o **Registo**, agrupada pelo dia em que a acabaste. Uma tarefa fica concluída sozinha quando todas as suas subtarefas e itens de checklist estão feitos; reabri-la não a volta a fechar.
- **Editar** clicando na tarefa. Abre-se um painel à direita no mesmo estilo do criador: o título e as notas, as subtarefas, as checklists e as etiquetas (só aparecem as que a tarefa tem) e, em baixo, os mesmos botões em cápsula (Quando, Lista, Prazo, Repetir, Lembrete, Etiquetas, + Checklist), cada um a mostrar o que a tarefa já tem. As alterações gravam-se sozinhas. Em janelas estreitas o painel ocupa o lugar da lista.
- **Apagar** manda a tarefa para o **Lixo**, com "Desfazer" no aviso. No Lixo dá para **restaurar**, **apagar de vez** ou **esvaziar** tudo (com confirmação). Uma tarefa que está no Lixo há mais de 30 dias sai sozinha, de vez (as favoritas ficam). O **Registo** guarda as concluídas para sempre.
- **Virar o dia**: à meia-noite, ou ao acordar o PC, o Hoje, as contagens, "Hoje/Amanhã" e os prazos atualizam-se sem reiniciar.

**Ronda 3, listas, pesquisa e etiquetas:**
- **Listas próprias**, como "Casa" ou "Trabalho". Cria-as com **Nova lista**, no fundo do menu. Aparecem no menu com o progresso (2/5).
  - Clique direito numa lista, ou o botão **⋯** no cabeçalho, para **mudar o nome** ou **eliminar** a lista. Ao eliminar, com confirmação, as tarefas dela vão para o Lixo, sem a lista.
  - Uma tarefa de uma lista aparece **nos dois sítios**: na lista e em Hoje, Próximos, etc., conforme o "Quando", com o nome da lista na linha. Na vista da lista, a linha diz quando: Hoje, Esta noite ou o dia.
  - Uma tarefa com lista nunca fica na Entrada. Escolher uma lista passa-a para "A qualquer altura"; escolher "Entrada" tira-lhe a lista.
  - O criador e o painel têm o campo **Lista**. O criador, aberto numa lista, já vem com ela.
- **Pesquisa** na barra de título (`Ctrl+F`). Procura no título, nas notas, na checklist, nas etiquetas e no nome da lista, sem ligar a acentos nem a maiúsculas ("loiça" encontra "loica"). Com várias palavras, têm de aparecer todas; `#casa` procura essa etiqueta. Entra o Registo e fica de fora o Lixo.
- **Filtro por etiqueta**: por cima de cada lista há uma barra com as etiquetas que lá existem. Um clique mostra só as tarefas com essa etiqueta; outro clique mostra todas.

**Ronda 4, checklists, etiquetas, subtarefas, seleção múltipla e arrastar:**
- **Várias checklists** por tarefa, cada uma com título ("Mala", "Documentos"). Ficam **abertas na linha** da tarefa, e os itens marcam-se ali mesmo, sem abrir a tarefa. No criador e no painel, "Adicionar checklist" junta outra. As tarefas antigas ficam com a sua checklist, sem título.
- O cabeçalho fica na mesma posição em todas as listas.
- **Etiquetas com cor**: aparecem como cápsulas tingidas na cor da etiqueta (fundo suave, contorno subtil e o nome num tom da cor, sem o `#`), nas linhas, no criador e no painel. O tom do nome muda com o tema claro ou escuro para se ler sempre bem, e em alto contraste usam-se as cores do sistema. No criador e no painel, a caixa "Adicionar etiqueta" sugere as que já usas, e o × de cada cápsula tira-a da tarefa.
- **Barra de filtro**: cada etiqueta mostra quantas tarefas da lista a têm (`casa · 2`). Inativa é só um contorno; enquanto filtra, enche-se com a cor da etiqueta.
- **Subtarefas**: no painel de uma tarefa, "Adicionar subtarefa" cria tarefas dentro dela. Cada subtarefa tem o seu "Quando", prazo, etiquetas e checklists, e fica na lista da principal. Aparece indentada por baixo da principal em qualquer lista onde esta esteja; noutras listas aparece sozinha com "↳ principal". A principal mostra o progresso ("1/3"). Concluir a principal conclui as subtarefas; apagá-la manda-as também para o Lixo, e restaurar trá-las de volta.
- **Seleção múltipla**: `Ctrl+clique` junta ou tira tarefas da seleção e `Shift+clique` escolhe um intervalo. Com duas ou mais, o painel passa a agir sobre todas: concluir ou reabrir, "Quando", lista, juntar ou tirar etiquetas, e apagar (com um só "Desfazer").
- **Arrastar**: arrasta uma tarefa (ou várias escolhidas) para mudar a ordem dentro da secção. Largada no meio de outra tarefa, passa a ser subtarefa dela. Largada num item do menu, vai para lá: Entrada, Hoje, A qualquer altura, Algum dia, uma das tuas listas, ou o Lixo (com "Desfazer"). A ordem fica guardada.
- **Gerir etiquetas**: "Etiquetas", no fundo do menu, mostra todas, com o número de tarefas. Ali mudas o nome (dar o nome de outra junta as duas), a cor (8 à escolha) ou apagas uma etiqueta de todas as tarefas.

**Ronda 5, criador, favoritos, repetir e lembretes:**
- **Em atraso**: uma tarefa aberta com prazo de hoje ou já passado aparece também em **Hoje** (fora a Entrada e "Algum dia"), e as que já passaram ficam no topo, na secção **Em atraso**, com o número no cabeçalho. "Reagendar para hoje" passa-as todas para hoje e põe-lhes hoje como prazo.
- **Criador** numa janela por cima da lista: o título em cima, e em baixo os botões Quando, Lista, Prazo, Repetir, Lembrete, Etiquetas, Subtarefas e Checklist, que passam para outra linha quando não cabem. Notas, subtarefas e checklists ficam no meio, com scroll quando são muitas. As subtarefas escritas no criador são criadas com a tarefa.
- **Favoritos**: a estrela na linha ou no painel junta a tarefa à lista **Favoritos**, no topo do menu. Uma favorita não sai sozinha do Lixo.
- **Estatísticas no Registo**: por cima da lista, quantas tarefas acabaste hoje e nos últimos 7 dias, os dias seguidos com pelo menos uma, o melhor dia e o total, e uma barra por cada um dos últimos 14 dias (a de hoje na cor de destaque).
- **Registo por dia**: no Registo, "Todos", "Hoje", "Ontem" ou "Outro dia…" mostram só as tarefas concluídas nesse dia.
- **Repetir**: no criador e no painel, "Repetir" faz uma tarefa voltar todos os dias, semanas, meses ou anos. Ao concluí-la, a próxima aparece logo, para o passo seguinte ao dia em que esta era (ou a seguir a hoje, se não tinha dia), com as subtarefas e as checklists por marcar; o prazo anda o mesmo. As repetições que ficaram para trás são saltadas. Reabrir a concluída tira a próxima, se ainda não fizeste nada nela. A linha mostra o ícone de repetir.
- **Aparência** (no fim do menu): densidade das linhas (larga ou compacta, que se vê logo), tema (do Windows, claro ou escuro) e cor de destaque, tudo com efeito logo ao guardar. Ficam em `settings.json`, ao lado dos dados.
- **Áreas**: agrupam listas no menu (Casa, Trabalho). "Mover para área", no menu `⋯` da lista ou com o botão direito, põe a lista numa área, ou numa nova ("Nova área…"); o botão direito no título da área muda-lhe o nome ou apaga-a (as listas ficam, sem área).
- **Cabeçalhos** dentro de uma lista: "Novo cabeçalho", no `⋯` da lista, divide-a em blocos. Arrasta tarefas para o título de um cabeçalho, ou escolhe-o no botão "Cabeçalho" do painel de detalhes. O botão direito no título muda-lhe o nome ou apaga-o (as tarefas ficam na lista).
- **Cor e ícone por lista**: no menu `⋯` de uma lista (ou com o botão direito no menu), "Cor" e "Ícone" escolhem entre 8 cores e 12 ícones. Aparecem no menu (onde a entrada da lista fica com um tom suave da cor) e no cabeçalho da lista. A opção **Tingir as tarefas**, no mesmo menu, tinge as tarefas dessa lista com a cor dela (linha, bolinha e ícone), onde quer que apareçam; a página não muda.
- **Arrastar para a janela**: um texto selecionado, um link do navegador ou ficheiros do Explorador, largados na janela, abrem o criador já preenchido (a primeira linha é o título, o resto e o link vão para as notas). Vários ficheiros pedem confirmação e fazem uma tarefa cada, com o caminho nas notas.
- **Assistente** (no fim do menu, painel à direita): escreve-lhe o que tens para fazer («amanhã ligar à avó às 18h e comprar pão») e ele propõe as tarefas, com dia, lembrete, lista, etiquetas e subtarefas; pergunta-lhe o que tens em atraso, ou pede-lhe para concluir ou reagendar tarefas. Nada muda até carregares em **Aceitar** (e `Ctrl+Z` desfaz tudo de uma vez). Usa o Gemini 2.5 Flash Lite, da Google: precisa de uma chave da API (grátis em aistudio.google.com/apikey), que escreves no próprio painel, ou em `settings.json` como `"AssistantKey": "…"`. Fica guardada cifrada para a tua conta do Windows (`AssistantKeyProtected`) e a de `settings.json` desaparece. Na primeira vez pede o teu acordo: o que escreves e um resumo das tarefas abertas (título, dia, prazo, lista, etiquetas, até 200; sem notas nem subtarefas) é enviado à Google. A conversa só existe enquanto a app está aberta. A variável `TETA_ASSISTANT_URL` muda o endereço do serviço (usada pelo teste de fumo, com um servidor falso).
- **Atalhos na lista**: com uma ou mais tarefas escolhidas, `Ctrl+K` conclui ou reabre, `Ctrl+D` duplica, `Delete` apaga e `Alt+↑`/`Alt+↓` sobem ou descem a tarefa. `Ctrl+1` a `Ctrl+6` vão para Entrada, Hoje, Próximos, A qualquer altura, Algum dia e Registo.
- **Desfazer**: `Ctrl+Z` desfaz a última mudança (apagar, concluir, mover, mudar o dia ou a lista, reagendar), até 30 seguidas. Os avisos de apagar e de reagendar também têm "Desfazer".
- **Duplicar** (no painel ou com `Ctrl+D`) faz outra tarefa igual, com as subtarefas e as checklists por marcar. **Transformar em lista** (no painel) faz da tarefa uma lista, com as subtarefas como tarefas, e a tarefa vai para o Lixo. **Concluir todas as tarefas**, no menu `⋯` de uma lista, conclui as que estão abertas, com um só "Desfazer".
- **Lembretes**: no criador e no painel, "Lembrete" com dia e hora (só o dia: às 9:00; só a hora: a próxima vez que chegar). Enquanto a app está aberta, à hora certa aparece uma notificação do Windows e uma barra por cima da lista, que fica até a fechares; "Abrir", ou um clique na notificação, abre a tarefa. Um lembrete que passou com a app fechada aparece quando a abres, se foi há menos de 12 horas. A linha mostra um sino. Numa tarefa que se repete, a próxima fica com o lembrete à mesma hora.

## Requisitos

- Windows 10 1809 (build 17763) ou mais recente.
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).
- Opcional: Visual Studio 2022 17.14+ ou Visual Studio 2026 com a carga de trabalho "Desenvolvimento de aplicações Windows".

## Correr

A forma mais simples, com duplo clique na pasta do repositório:

| Ficheiro | O que faz |
|---|---|
| `update.bat` | Vai buscar a versão mais recente ao GitHub (`git pull`) e compila a app. Se houver ficheiros alterados na pasta, não atualiza, para não os perder, e só compila. |
| `run.bat` | Abre a app. Se ainda não estiver compilada, compila-a primeiro; `run.bat --rebuild` compila de novo antes de abrir. |

A primeira compilação demora alguns minutos. Precisa do SDK do .NET 10 e, para atualizar, do Git. A app compilada assim não precisa de instalar nada: corre sem pacote MSIX e guarda os dados em `%LOCALAPPDATA%\Teta`.

Para quem desenvolve:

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
| `Enter` no título do criador (ou na caixa das etiquetas, vazia) | Cria a tarefa e deixa o criador aberto para a seguinte |
| `Enter` na caixa das etiquetas | Junta a etiqueta escrita ou sugerida |
| `Enter` em "Adicionar subtarefa" | Cria a subtarefa |
| `Ctrl+Enter` no criador | Cria a tarefa e fecha |
| `Esc` no criador | Fecha; o rascunho fica guardado até criares ou descartares |
| `Esc` no painel de detalhes | Fecha o painel |
| `Enter` no título do painel | Passa para as notas |
| `Enter` no título ou num item de uma checklist | Vai para a linha de adicionar outro item |
| `Ctrl+F` | Vai para a pesquisa |
| `Ctrl+Z` | Desfaz a última mudança |
| `Ctrl+1` … `Ctrl+6` | Entrada, Hoje, Próximos, A qualquer altura, Algum dia, Registo |
| `Ctrl+K` na lista | Conclui ou reabre as tarefas escolhidas |
| `Ctrl+D` na lista | Duplica a tarefa escolhida |
| `Delete` na lista | Apaga as tarefas escolhidas (com "Desfazer") |
| `Alt+↑` / `Alt+↓` na lista | Sobe ou desce a tarefa escolhida |
| `Esc` na pesquisa | Limpa a pesquisa e volta à lista |
| `Enter` no nome de uma lista nova | Cria a lista |

## Estrutura

| Pasta | O quê |
|---|---|
| `Teta.Core/` | Tudo o que não depende do WinUI: modelos (`TodoItem`, `Project`, `PtDates`, `TagText`, `TextFold`, as cores das etiquetas em `TagShades`), o rascunho do criador (`TaskDraft`), que tarefas cada lista mostra (`TaskViews`), a pesquisa (`TaskSearch`), as regras das listas (`ListNames`, `ProjectOps`), as linhas da lista (`RowCollection`) e o ficheiro de dados (`TodoRepository`). Compila e é testado em qualquer sistema. |
| `Teta.Tests/` | Testes xUnit do núcleo. |
| `Teta.Core/Assistant/` | O assistente sem interface: o cliente do Gemini (`GeminiClient`), o que se lhe conta das tarefas (`AssistantContextBuilder`), as instruções (`AssistantPrompt`) e a leitura da resposta em propostas validadas (`AssistantParser`). Testado sem rede. |
| `Services/TodoStore.cs` | Tem as tarefas e as listas em memória: lê o ficheiro em background no arranque e grava com debounce, fora da thread de UI. |
| `ViewModels/` | Estado da página (`MainViewModel`: lista no ecrã, pesquisa, etiquetas), das listas no menu (`ListEntry`), do criador (`ComposerViewModel`) e do painel de detalhes (`EditorViewModel`). |
| `MainPage.xaml`, `MainPage.Lists.cs`, `TaskDetailsPane.xaml`, `MainWindow.xaml` | Interface: a página com as listas e o criador, as listas no menu e os diálogos delas, o painel de detalhes, e a janela com a pesquisa. |
| `App.xaml`, `Styles.xaml` | Cores das listas para claro, escuro e alto contraste, e os estilos partilhados. |

```powershell
dotnet test Teta.Tests
```

## Dados

- Sempre em `%LOCALAPPDATA%\Teta`, instalada (MSIX) ou não, para os dados sobreviverem a atualizações e a desinstalar. O manifesto desliga a cópia privada que o Windows faria dessa pasta para a app instalada (`FileSystemWriteVirtualization`), por isso a versão instalada e a de `run.bat` usam o mesmo ficheiro. Uma versão MSIX antiga que guardava na pasta do pacote tem o `teta.json` copiado para lá na primeira abertura.

A app abre uma só vez: abri-la outra vez traz a janela que já está aberta para a frente, para duas cópias não gravarem uma por cima da outra.

O ficheiro é `teta.json`, com as tarefas e as listas. A escrita é atómica: primeiro vai para um `.tmp` e depois troca. Se o ficheiro estiver danificado, é copiado para `teta.corrupt-<data>.json` antes de se começar de novo. Se não puder ser lido, ou tiver sido escrito por uma versão mais recente, a app não grava por cima. Uma exceção não tratada fica registada em `crash.log`, na mesma pasta.

## Integração contínua

A cada push, `.github/workflows/ci.yml`:

1. corre os testes do núcleo em Linux;
2. compila a app em Windows como o Visual Studio a compila (empacotada);
3. compila uma cópia sem pacote e corre um teste de fumo (`.github/scripts/smoke.ps1`) com UI Automation:
   - abre a app e cria uma tarefa com o teclado;
   - abre-a no painel, muda-lhe o nome e conclui-a;
   - apaga outra e confirma que está no Lixo;
   - confirma que o cabeçalho fica no mesmo sítio em Hoje, Entrada e Lixo;
   - cria a lista "Casa" com duas tarefas, filtra pela etiqueta `casa` (e confirma o contador e que as cápsulas não mostram o `#`) e procura "loiça";
   - elimina a lista e confirma que as tarefas foram para o Lixo;
   - cria uma tarefa com duas checklists e marca um item na própria linha;
   - junta e tira uma etiqueta, e muda o nome e a cor de outra em "Etiquetas";
   - cria uma subtarefa, vê-a indentada e conclui-a com a principal;
   - escolhe duas tarefas, junta-lhes uma etiqueta e conclui-as de uma vez;
   - arrasta com o rato uma tarefa para cima de outra e para "Algum dia" (aviso, não falha, se o runner não aceitar arrastos sintéticos);
   - duplica uma tarefa no painel e confirma que ficam duas;
   - cria uma tarefa que se repete todos os dias, conclui-a e vê a próxima em "Próximos"; reabre-a e confirma que essa sai;
   - reinicia e confirma o que ficou guardado, listas incluídas;
   - com um lembrete que passou enquanto a app estava fechada, confirma que aparece ao abrir e que "Abrir" abre a tarefa;
   - abre uma segunda cópia e confirma que ela fecha e deixa a primeira aberta.

   Pelo caminho verifica que nada se sobrepõe. As capturas de ecrã ficam no artefacto `screenshots` da execução.

As versões dos pacotes NuGet estão fixas em `Teta.csproj`. Atualiza-as de propósito, não por acaso.
