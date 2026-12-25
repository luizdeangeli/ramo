# Ramo

<img src="build/resources/ramo/icon.svg" width="96" alt="Ícone do Ramo">

Cliente Git com interface gráfica para Ubuntu, com as telas organizadas no layout de abas, barra de ferramentas e painel lateral conhecido de outros clientes Git de desktop. "Ramo" é um nome provisório.

![Histórico de um repositório no Ramo, no tema claro](screenshots/ramo-claro.png)

<details>
<summary>Tema escuro</summary>

![Status dos arquivos no Ramo, no tema escuro](screenshots/ramo-escuro.png)

</details>

## Origem

O Ramo é derivado do [SourceGit](https://github.com/sourcegit-org/sourcegit), de sourcegit-org, e mantém os recursos dele. O código é distribuído sob a mesma [licença MIT](LICENSE); as licenças dos componentes de terceiros estão em [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).

O projeto não tem vínculo com o SourceGit nem com a Atlassian. Sourcetree é marca da Atlassian e nenhum nome, logotipo ou ícone dela é usado no aplicativo. Problemas do Ramo devem ser relatados [neste repositório](https://github.com/luizdeangeli/ramo/issues), não ao SourceGit.

## Instalar

Os pacotes prontos ficam na página de [Releases](https://github.com/luizdeangeli/ramo/releases/latest). Foram testados no Ubuntu 26.04, em computadores de 64 bits (amd64). Outras versões do Ubuntu e o Debian podem funcionar, mas não foram testados.

### Pacote .deb (recomendado)

1. Na página de [Releases](https://github.com/luizdeangeli/ramo/releases/latest), baixe o arquivo que termina em `_amd64.deb`.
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
sudo apt install git-lfs git-flow
```

### Atualizar e remover

Para atualizar, feche o Ramo, baixe o `.deb` novo e repita o comando de instalação. As preferências e a lista de repositórios são mantidas.

O Ramo não se atualiza sozinho. Ao abrir, ele consulta no GitHub qual é a última release e, se houver uma mais nova, mostra o botão "Nova versão disponível", que leva à página de download. Nenhum dado seu é enviado além do próprio acesso. Para desligar a consulta, desmarque "Verificar atualizações na inicialização" em Ferramentas > Preferências.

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

Se ele não abrir por falta do FUSE, use `./Ramo-*.AppImage --appimage-extract-and-run`. O AppImage usa o Git e as bibliotecas do sistema (ICU, OpenSSL, X11 e fontconfig). Instale também o `libsecret-tools`, que o `.deb` já traz: sem ele, senhas e tokens não podem ser guardados no chaveiro.

## Senhas e contas

- **Remotos HTTPS**: a senha ou o token que você digita fica no chaveiro do sistema, e o Ramo não pergunta de novo. Se o `git-credential-manager` ou o `git-credential-libsecret` estiver instalado, ele é usado no lugar. Sem o `libsecret-tools`, a senha fica só na memória, por 15 minutos.
- **Aba Remoto**: lista os repositórios das suas contas do GitHub, GitLab e Bitbucket para clonar. Cada conta precisa de um token de acesso com permissão de leitura, que é guardado só no chaveiro e usado só para listar. A lista foi testada com servidores simulados, não com os serviços reais.

## IA (opcional)

Vem desligada. Em Ferramentas > Preferências > IA, escolha o Claude Code ou o Codex. O agente precisa estar instalado e com o seu login feito: o Ramo usa a ferramenta de linha de comando dele e não vê nenhuma senha ou chave.

- **Escrever a mensagem de commit** e **revisar as alterações do stage**: botão de IA abaixo da mensagem de commit. A mensagem segue as regras que você escrever nas preferências ou, se você autorizar, o estilo dos últimos commits.
- **Explicar** um commit, um arquivo alterado ou a diferença de um branch para o atual: botão direito.
- **Abrir o agente no terminal**, na pasta do repositório: menu Ações.

A IA só sugere: nada é alterado no repositório sem você. Antes de usar, saiba que:

- O conteúdo das alterações é enviado à Anthropic (Claude) ou à OpenAI (Codex) e conta no seu plano. As últimas mensagens de commit só vão se você marcar essa opção nas preferências, sem as linhas com e-mail e sem as mensagens com formato de token conhecido. Ao explicar um commit ou um branch, vão também as mensagens dele.
- Arquivos que costumam ter segredos (como `.env` e chaves) e textos com formato de token conhecido são apontados antes do envio, e você escolhe se vão. Se esse conteúdo mudar, o Ramo pergunta de novo. A verificação não reconhece todo tipo de senha.
- O agente recebe só esse texto, em uma pasta vazia e sem ferramentas. A exceção é a opção do terminal, em que ele trabalha no repositório com as permissões que você der.

Também é possível usar um serviço compatível com a API da OpenAI para a mensagem de commit. A chave fica no chaveiro ou em uma variável de ambiente. A verificação de segredos antes do envio é a mesma. O endereço precisa usar HTTPS, a não ser que o servidor esteja no próprio computador, e redirecionamentos não são seguidos.

Limites de cada pedido: 200 mil caracteres de alterações, até 60 mil por arquivo. No serviço com chave, também 20 rodadas e 10 minutos; nos agentes, 5 minutos.

## Acentos e métodos de entrada

O Ramo só usa o ibus ou o fcitx quando o idioma do sistema é chinês, japonês, coreano ou vietnamita. Nos demais, eles atrapalham os acentos. Para usar um deles mesmo assim, abra o aplicativo com `AVALONIA_IM_MODULE=ibus ramo` (ou `fcitx`).

## Compilar

É preciso ter o Git e o [.NET SDK 10](https://dotnet.microsoft.com/download). Baixe o código com o submódulo `depends/AvaloniaEdit` e execute:

```sh
git clone --recurse-submodules https://github.com/luizdeangeli/ramo.git
cd ramo
dotnet run --project src/SourceGit.csproj
```

Para gerar o `.deb` e o AppImage em `build/dist`, sem `sudo`:

```sh
REVISION=7 AOT=0 build/scripts/package.ramo.sh                  # os dois
REVISION=7 AOT=0 build/scripts/package.ramo.sh --no-appimage    # só o .deb
```

`REVISION` é o número no fim da versão do pacote. `AOT=0` gera a versão autocontida comum, a mesma dos pacotes publicados; sem essa opção, o script usa compilação nativa quando encontra o `clang`. As outras opções estão no início do script. Os demais arquivos de empacotamento em `build` são do SourceGit e não foram adaptados.

Os testes automáticos rodam com `dotnet test tests/Ramo.Tests`. O [workflow](.github/workflows/ramo.yml) compila, testa, gera os pacotes e confere se eles abrem, a cada PR e envio à `main`. Para fazer a mesma conferência no seu computador, com `xvfb`, `xauth`, `xdotool`, `imagemagick` e `tesseract-ocr` instalados:

```sh
build/scripts/smoke.ramo.sh tela.png build/dist/Ramo-*.AppImage
```

### Publicar uma versão

1. Escreva as notas em `docs/releases/ramo-<VERSION>-<revisão>.md` e envie uma tag com o mesmo nome, como `ramo-2026.26-9`. O workflow publica uma **pré-release**, que não aparece como a mais recente nem no aviso de atualização do Ramo.
2. Baixe os pacotes da página da pré-release e confira em um Ubuntu real: abrir, clonar com senha do chaveiro, fazer commit e enviar.
3. Para promover, edite a release no GitHub, desmarque "Set as a pre-release" e marque "Set as the latest release". Os arquivos são os mesmos que você conferiu.

Se houver um problema, não promova: corrija e publique a revisão seguinte.

## Dados do usuário

| Conteúdo | Local |
|---|---|
| Preferências | `${XDG_CONFIG_HOME:-~/.config}/Ramo` |
| Avatares e registros de falhas | `${XDG_CACHE_HOME:-~/.cache}/Ramo` |
| Modo portátil (AppImage) | pasta `ramo-data` ao lado do AppImage, se existir |

As pastas de um SourceGit instalado não são lidas nem alteradas. Dentro de cada repositório, os arquivos `.git/sourcegit.*` mantêm o nome original e são compartilhados com o SourceGit.

## Trocar o nome

O nome do produto está em um único lugar: a propriedade `Product` de `src/SourceGit.csproj`. Dela saem o título, as pastas de dados, a classe da janela, o serviço no chaveiro e o nome do pacote. O namespace e o nome do assembly continuam `SourceGit`, para facilitar trazer atualizações do projeto original.
