# Teta

Uma app de tarefas para Windows, ao estilo do Things, feita em **WinUI 3** (Windows App SDK) e **.NET 10**.

## Requisitos

- Windows 10 1809 (build 17763) ou mais recente.
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).
- Opcional: Visual Studio 2022 17.14+ ou Visual Studio 2026 com a carga de trabalho "Desenvolvimento de aplicações Windows".

## Correr

```powershell
dotnet run --project Teta.csproj
```

No Visual Studio, abre `Teta.csproj` e usa o perfil **Teta (Package)**. O perfil **Teta (Unpackaged)** corre sem instalar o pacote MSIX.

Para medir o arranque, usa uma build Release (`-c Release`). Em Debug o JIT torna tudo mais lento.

## Integração contínua

A cada push, `.github/workflows/ci.yml`:

1. compila a app como o Visual Studio a compila (empacotada);
2. compila uma cópia sem pacote e corre um teste de fumo (`.github/scripts/smoke.ps1`): abre a app, cria uma tarefa com o teclado, reinicia e confirma que a tarefa foi guardada. As capturas de ecrã ficam no artefacto `screenshots` da execução.

As versões dos pacotes NuGet estão fixas em `Teta.csproj`. Atualiza-as de propósito, não por acaso.
