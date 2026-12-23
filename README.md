# Ramo

<img src="build/resources/ramo/icon.svg" width="96" alt="Ícone do Ramo">

Cliente Git com interface gráfica para Ubuntu, com as telas organizadas no layout de abas, barra de ferramentas e painel lateral conhecido de outros clientes Git de desktop. "Ramo" é um nome provisório.

## Origem

O Ramo é derivado do [SourceGit](https://github.com/sourcegit-org/sourcegit), de sourcegit-org, e mantém os recursos dele. O código é distribuído sob a mesma [licença MIT](LICENSE); as licenças dos componentes de terceiros estão em [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).

O projeto não tem vínculo com o SourceGit nem com a Atlassian. Sourcetree é marca da Atlassian e nenhum nome, logotipo ou ícone dela é usado no aplicativo. Problemas do Ramo devem ser relatados [neste repositório](https://github.com/luizdeangeli/sourcetree_linux/issues), não ao SourceGit.

## Instalar

Os pacotes prontos ficam na página de [Releases](https://github.com/luizdeangeli/sourcetree_linux/releases/latest). Foram testados no Ubuntu 26.04, em computadores de 64 bits (amd64). Outras versões do Ubuntu e o Debian podem funcionar, mas não foram testados.

### Pacote .deb (recomendado)

1. Na página de [Releases](https://github.com/luizdeangeli/sourcetree_linux/releases/latest), baixe o arquivo que termina em `_amd64.deb`.
2. Abra o terminal na pasta do download e instale:

   ```sh
   cd ~/Downloads        # ou a pasta em que o arquivo foi salvo
   sudo apt install ./ramo_*_amd64.deb
   ```

   O `./` antes do nome é necessário: sem ele, o `apt` procura o pacote na internet. As dependências, como o Git, são instaladas junto.
3. Abra o **Ramo** pelo menu de aplicativos ou pelo terminal:

   ```sh
   ramo                      # abre o aplicativo
   ramo ~/projetos/meu-app   # abre direto em um repositório
   ```

O aviso `Download is performed unsandboxed as root` pode aparecer no fim da instalação e não é um erro.

Recursos opcionais, caso o `apt` não os tenha instalado:

```sh
sudo apt install git-lfs git-flow libsecret-tools
```

O `libsecret-tools` guarda no chaveiro do sistema as chaves de API do assistente de IA.

### Atualizar e remover

Para atualizar, feche o Ramo, baixe o `.deb` novo e repita o comando de instalação. As preferências e a lista de repositórios são mantidas. Não há atualização automática.

Para remover:

```sh
sudo apt remove ramo
```

### AppImage (sem instalar)

Baixe o arquivo que termina em `.AppImage`, dê permissão de execução e abra:

```sh
chmod +x Ramo-*.AppImage
./Ramo-*.AppImage
```

Se ele não abrir por falta do FUSE, use `./Ramo-*.AppImage --appimage-extract-and-run`. O AppImage usa o Git e as bibliotecas do sistema (ICU, OpenSSL, X11 e fontconfig).

## Compilar

É preciso ter o Git e o [.NET SDK 10](https://dotnet.microsoft.com/download). Baixe o código com o submódulo `depends/AvaloniaEdit` e execute:

```sh
git clone --recurse-submodules https://github.com/luizdeangeli/sourcetree_linux.git
cd sourcetree_linux
dotnet run --project src/SourceGit.csproj
```

Para gerar o `.deb` e o AppImage em `build/dist`, sem `sudo`:

```sh
REVISION=3 AOT=0 build/scripts/package.ramo.sh                  # os dois
REVISION=3 AOT=0 build/scripts/package.ramo.sh --no-appimage    # só o .deb
```

`REVISION` é o número no fim da versão do pacote. `AOT=0` gera a versão autocontida comum, a mesma dos pacotes publicados; sem essa opção, o script usa compilação nativa quando encontra o `clang`. As outras opções estão no início do script. Os demais arquivos de empacotamento em `build` são do SourceGit e não foram adaptados.

## Dados do usuário

| Conteúdo | Local |
|---|---|
| Preferências | `${XDG_CONFIG_HOME:-~/.config}/Ramo` |
| Avatares e registros de falhas | `${XDG_CACHE_HOME:-~/.cache}/Ramo` |
| Modo portátil (AppImage) | pasta `ramo-data` ao lado do AppImage, se existir |

As pastas de um SourceGit instalado não são lidas nem alteradas. Dentro de cada repositório, os arquivos `.git/sourcegit.*` mantêm o nome original e são compartilhados com o SourceGit.

## Trocar o nome

O nome do produto está em um único lugar: a propriedade `Product` de `src/SourceGit.csproj`. Dela saem o título, as pastas de dados, a classe da janela, o serviço no chaveiro e o nome do pacote. O namespace e o nome do assembly continuam `SourceGit`, para facilitar trazer atualizações do projeto original.
