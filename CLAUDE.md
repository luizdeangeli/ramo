# Ramo

Cliente Git para Ubuntu, derivado do SourceGit (C#, .NET 10, Avalonia). O layout segue `docs/ESPECIFICACAO-LAYOUT.md`.

- O repositório é público: não incluir dados pessoais, caminhos locais nem capturas com dados reais.
- Não usar nome, logotipo ou ícone da Atlassian. O nome do produto muda só em `<Product>`, no `src/SourceGit.csproj`.
- Testar com repositório descartável, nunca nos repositórios reais do usuário.
- Release: enviar a tag `ramo-<VERSION>-<revisão>`; o `.github/workflows/ramo.yml` testa, gera os pacotes, confere se abrem e publica uma pré-release, com as notas de `docs/releases/<tag>.md`. Só o usuário promove, na página da release. Não enviar as tags `v*` do `upstream`.
- Senhas e tokens ficam só no chaveiro do sistema: nunca em preferências, registros ou argumentos de processo.

## Comandos

O SDK local fica em `.dotnet/`. Se o NuGet travar, use `DOTNET_SYSTEM_NET_DISABLEIPV6=1`.

- `dotnet run --project src/SourceGit.csproj`
- `dotnet test tests/Ramo.Tests`
- `dotnet format --verify-no-changes src/SourceGit.csproj` (e o mesmo para `tests/Ramo.Tests/Ramo.Tests.csproj`): o workflow recusa código fora do formato.
- Pacotes: `build/scripts/package.ramo.sh` (opções na seção "Compilar" do `README.md`).
