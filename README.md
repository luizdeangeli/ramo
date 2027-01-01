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

Os pacotes prontos ficam na página de [Releases](https://github.com/luizdeangeli/ramo/releases/latest). O `.deb` foi testado no Ubuntu 24.04 e 26.04 em computadores de 64 bits (amd64).

### Instalar em um comando

Use em Ubuntu `amd64`. O comando usa o `wget` e o `python3`, que já vêm no Ubuntu.

```sh
wget -qO ramo-install.sh https://raw.githubusercontent.com/luizdeangeli/ramo/main/install.sh && bash ramo-install.sh
```

O script baixa o `.deb` da última release estável, confere o SHA-256 publicado no GitHub e usa o APT para instalar o pacote e suas dependências. Ele usa o `curl` se estiver instalado e o `wget` se não estiver. Abra o **Ramo** pelo menu de aplicativos ou execute `ramo` no terminal. [Ver o código do instalador](install.sh)

O arquivo `ramo-install.sh` fica na pasta em que você rodou o comando. Pode apagá-lo depois, ou guardá-lo para atualizar.

### Instalação manual pelo .deb

1. Na página de [Releases](https://github.com/luizdeangeli/ramo/releases/latest), baixe o arquivo que termina em `_amd64.deb`. Para conferir o download, baixe também o `SHA256SUMS`.
2. Abra o terminal na pasta do download e, se quiser, confira o arquivo:

   ```sh
   cd ~/Downloads        # ou a pasta em que o arquivo foi salvo
   sha256sum -c --ignore-missing SHA256SUMS
   ```

   A resposta esperada é o nome do arquivo seguido de `OK` (ou `SUCESSO`). Se não for, baixe de novo.
3. Instale:

   ```sh
   sudo apt install ./ramo_*_amd64.deb
   ```

   O `./` antes do nome é necessário: sem ele, o `apt` procura o pacote na internet. As dependências, como o Git, são instaladas junto. Se houver mais de uma versão do Ramo na pasta, apague as antigas ou escreva o nome completo do arquivo.
4. Abra o **Ramo** pelo menu de aplicativos ou pelo terminal:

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

Para atualizar, feche o Ramo e execute o instalador de novo ou instale o novo `.deb` manualmente. As preferências e a lista de repositórios são mantidas.

O Ramo não se atualiza sozinho. Ao abrir, ele consulta no GitHub qual é a última release e, se houver uma mais nova, mostra o botão "Nova versão disponível", que leva à página de download. Nenhum dado seu é enviado além do próprio acesso. Para desligar a consulta, desmarque "Verificar atualizações na inicialização" em Ferramentas > Preferências.

Para remover:

```sh
sudo apt remove ramo
```

As preferências e a lista de repositórios continuam no computador, nas pastas listadas em [Dados do usuário](#dados-do-usuário). Os repositórios não são tocados.

### Abrir pelo gerenciador de arquivos (opcional)

Com o `.deb` instalado, este comando acrescenta **Abrir no Ramo** ao menu de pastas do Arquivos (Nautilus):

```sh
sudo apt install python3-nautilus
ramo-nautilus --enable
```

Reinicie o Arquivos para o item aparecer. `ramo-nautilus --disable` desfaz.

### AppImage (sem instalar)

Baixe o arquivo que termina em `.AppImage`, dê permissão de execução e abra:

```sh
chmod +x Ramo-*.AppImage
./Ramo-*.AppImage
```

Se ele não abrir por falta do FUSE, use `./Ramo-*.AppImage --appimage-extract-and-run`. O AppImage usa o Git e as bibliotecas do sistema (ICU, OpenSSL, X11 e fontconfig). Instale também o `libsecret-tools`, que o `.deb` já traz: sem ele, senhas e tokens não podem ser guardados no chaveiro.

## Acompanhar vários repositórios

Abra uma nova aba e escolha **Local**. A estrela coloca o projeto no início da lista de favoritos do espaço de trabalho ativo. Use **Só favoritos** para ocultar os demais. As pastas e subpastas da esquerda continuam compartilhadas entre os espaços. Com **Todos os repositórios** selecionado, Ctrl+F pesquisa por nome, pasta, caminho ou branch atual. Dois cliques abrem o projeto ou selecionam a aba já aberta.

- **Alterações** conta arquivos alterados, incluindo arquivos novos. Durante um conflito, mostra quantos arquivos precisam de resolução. Se a leitura falhar, aparece **Indisponível** e o nome da última branch conhecida fica esmaecido.
- **Sincronização** mostra quantos commits estão à frente (↑) ou atrás (↓) da referência local do upstream. **Sem upstream** indica que não há acompanhamento configurado. **Sem referência** indica que o Git não conseguiu calcular a distância. A abertura do painel e F5 consultam o estado local.
- **Diagnóstico do repositório** no menu do botão direito explica problemas de acesso, configuração, autenticação no último fetch e operações pendentes. **Copiar** usa somente mensagens predefinidas, contadores e nomes de operações Git.

### Fetch periódico opcional

Em **Workspaces**, selecione o espaço, marque **Fetch dos favoritos no painel** e escolha o intervalo de 1 a 60 minutos. A opção vem desligada. Quando ativada, a primeira consulta espera o intervalo escolhido, por padrão 10 minutos. O painel local precisa estar visível. Projetos com abas abertas continuam usando a configuração de atualização dessas abas. Remotos com fetch automático desativado são ignorados.

O painel atualiza até três projetos ao mesmo tempo, sem solicitar credenciais. O fetch atualiza as referências remotas sem integrar commits nem trocar de branch. Se a autenticação falhar, abra o projeto e faça um fetch manual.

### Perfis de trabalho

Em **Workspaces**, configure o nome e o e-mail Git do espaço. Você também pode escolher uma conta já cadastrada para abrir a página **Remoto** e indicar o caminho de uma chave SSH para um remoto específico, como `origin`. O token da conta continua no chaveiro. O perfil guarda apenas a referência da conta e o caminho da chave.

Na página **Local**, use **Aplicar perfil de trabalho…** no menu do projeto. Confira a identidade efetiva atual, as mudanças da configuração Git e a chave do remoto antes de confirmar. A aplicação é feita um projeto por vez. Trocar de espaço apenas seleciona o perfil. A configuração local do Git é compartilhada pelas worktrees vinculadas ao mesmo repositório. Variáveis de ambiente e configurações específicas de worktree podem prevalecer sobre a identidade registrada no perfil. A conta do provedor seleciona a listagem na página **Remoto**. O Git continua usando sua própria configuração de autenticação.

### Quadro de branches

**Quadro**, na barra lateral ou com Ctrl+5, mostra as branches em cartões: uma linha por pessoa e uma coluna por estado. Nada é arrastado: o cartão muda de coluna quando a branch muda.

- **Em andamento:** tem commits que a branch base não tem, o último nos últimos 14 dias.
- **Paradas:** o mesmo, sem commit há mais de 14 dias.
- **Integradas:** tudo já está na base. Aparecem por 30 dias depois do último commit.

A base é a branch padrão do remoto ou, sem remoto, `main` ou `master`. A pessoa é o autor do último commit da branch, porque o Git não guarda quem criou a branch. Cada cartão mostra a distância até a base (↑ à frente, ↓ atrás) e **só aqui** quando a branch não segue nenhuma remota. Um clique mostra o commit no histórico, e o botão direito faz o checkout ou copia o nome. O quadro lê só o que já está no computador: faça um fetch antes para ver o trabalho mais recente dos outros. Precisa do Git 2.41 ou mais novo.

Com uma conta do GitHub ou do GitLab cadastrada para o servidor do repositório, o quadro troca **Paradas** por duas colunas, e a branch parada ganha a marca **parada** em **Em andamento**:

- **Em revisão:** a branch tem uma solicitação aberta (Pull Request ou Merge Request).
- **Prontas para integrar:** o provedor diz que a solicitação já pode ser integrada, pelas regras do projeto.

O cartão mostra o número da solicitação, o estado das verificações, a revisão (aprovada ou com mudanças pedidas), rascunho e conflito, e o botão direito abre a solicitação no navegador. A solicitação aberta pela sua conta aparece na sua linha, mesmo que o último commit seja de outra pessoa ou de um agente. Uma solicitação integrada por squash leva a branch para **Integradas**. As solicitações são lidas quando o quadro abre pela primeira vez e em **Atualizar**; só as 20 abertas mais recentes têm verificações e revisão.

## Conferir um push ou pull

Escolha as branches em **Push** ou **Pull** e clique em **Ver prévia…**. Os atalhos diretos também abrem a prévia. Confira o endereço, as duas revisões, os commits exclusivos de cada lado e as diferenças entre as pontas. A lista exibe até 20 commits por lado e 40 arquivos, com totais completos. Renomeações contam como remoção e adição. Em branches divergentes, a diferença entre as pontas pode ser diferente do resultado final do merge.

- **Push de branches.** A prévia consulta o destino de envio, inclusive quando difere do endereço de leitura. Se selecionar várias branches, revise todas antes do envio. Cancelar durante a revisão não envia nenhuma delas. O push forçado usa a revisão remota conferida como condição. Se houver vários endereços de push no mesmo remoto, o Ramo interrompe a operação. O envio avulso de tags e de uma revisão pelo Histórico mantém os diálogos próprios.
- **Pull.** Abrir a prévia baixa os objetos e atualiza a referência de acompanhamento da branch escolhida. Cancelar preserva a branch local, o stage e os arquivos. Confirmar integra a revisão exibida, mesmo que outra tenha chegado ao servidor enquanto a janela estava aberta. Em divergências, o Ramo consulta `git merge-tree` quando disponível. A previsão não considera edições locais nem antecipa conflitos de rebase.

### Aviso de conflito antes do pull

Quando a branch atual e o upstream se afastaram, a barra de status avisa em quantos arquivos o pull vai conflitar. Passe o mouse para ver a lista. O aviso usa os commits que já foram baixados, então faça um fetch para atualizá-lo. Não considera edições locais nem o pull com rebase.

### Levar branches empilhadas no rebase

Se a branch atual foi feita sobre outras branches locais, o diálogo de rebase mostra essa pilha e a opção **Levar junto as branches empilhadas**, que vem marcada e usa `git rebase --update-refs`. Desmarque para mover só a branch atual.

## Consultar Pull Requests e Merge Requests

Abra **Repositório → Pull Requests e Merge Requests**. Escolha um remoto do GitHub ou GitLab e uma conta do mesmo provedor e servidor. O Ramo seleciona a conta do perfil quando ela corresponde ao remoto. Clique em **Atualizar** para consultar a lista. Use os filtros de estado e escolha uma proposta para ver a descrição, os patches e os comentários de cada trecho.

No GitLab, a lista inclui projetos em subgrupos, um filtro para MRs integradas e a seção **Issues relacionadas**. No GitHub, o Ramo reconhece referências do próprio repositório como `Fixes #123` na descrição. Use **Abrir no navegador** para consultar a proposta quando a conta não tem acesso pela API ou quando o provedor não fornece o patch.

### Acompanhar pipelines e logs

Em **Detalhes**, abra **Pipelines** para consultar GitHub Actions ou GitLab CI para o SHA exibido. Escolha uma execução e uma tarefa para ver o estado, a duração e as etapas que o provedor disponibilizar. O botão **Ler log da falha** fica disponível nas tarefas que falharam.

O Ramo mostra até 64 KiB do log, com um limite de 8 MiB de leitura por consulta, e mantém o trecho apenas durante a sessão. Use **Abrir no navegador** para execuções de outros serviços, logs que o provedor redireciona para um destino não reconhecido ou resultados de outro SHA.

### Trazer uma revisão para uma branch local

Em **Detalhes**, confira o identificador do commit, ajuste o nome sugerido e escolha **Criar branch local**. O Ramo busca a referência da proposta no repositório de destino, inclusive para propostas de forks. Se a referência apontar para outro commit, atualize os detalhes e revise novamente.

A branch nova é criada sem checkout. A branch atual, o stage e os arquivos locais ficam preservados. O Git pode pedir credenciais para o fetch. Se a referência de uma proposta antiga tiver expirado, consulte-a pelo navegador.

### Publicar uma proposta ou revisão

Na mesma janela, use **Publicar…** com a conta e o projeto selecionados. Para criar uma proposta, informe branches já publicadas no mesmo repositório e confira seus SHAs. A geração de rascunho com IA requer esses commits disponíveis localmente. Revise o texto na janela e confirme a publicação.

Para uma proposta existente, abra os detalhes e escolha comentar, aprovar ou, no GitHub, solicitar mudanças. O Ramo confere a conta e o SHA antes de publicar. Em caso de resposta incerta, verifique o resultado no provedor. Para criação, **Conferir revisões** consulta se a proposta apareceu. Para comentários e pareceres, use o navegador para verificar o resultado com segurança.

### Ver o que espera por você

**Repositório → Minhas pendências** lista, para uma conta do GitHub ou do GitLab, as revisões pedidas a você, as solicitações que você abriu e as issues atribuídas a você, em todos os projetos. São as 50 mais recentes de cada tipo. Dê dois cliques para abrir no navegador. Com o repositório do projeto aberto, **Criar branch a partir da issue** abre o diálogo de branch com um nome sugerido.

## Recuperar um commit

No Histórico (Ctrl+2), clique com o botão direito no commit e escolha **Recuperar em nova branch…**. Confira o identificador, escolha um nome livre e confirme. A nova branch aponta para esse commit. A branch em uso, os arquivos preparados e as edições locais continuam como estavam.

Se o commit saiu do histórico após um reset ou amend, ative **Exibir commits perdidos** nas opções do histórico. O Git precisa ainda ter o commit. Esse recurso não recupera edições descartadas que nunca entraram em um commit.

### Desfazer a última operação

**Repositório → Desfazer última operação do Git** leva de volta o último commit, amend, reset, rebase ou exclusão de branch feito no Ramo. A janela mostra de onde para onde a branch vai antes de você confirmar. Desfazer um commit ou amend deixa as alterações no stage. Desfazer um reset ou rebase mantém as edições locais e não faz nada se alguma delas atrapalhar. Use o mesmo comando de novo para refazer.

Só a última operação pode ser desfeita, e só enquanto a branch estiver onde a operação a deixou. Stash, merge, descarte de alterações e o rebase que levou branches empilhadas ficam de fora: para esses, use o histórico de operações abaixo.

### Histórico de operações

Em **Ações → Ver logs → Recuperação**, selecione uma operação para comparar o commit anterior com HEAD ou recuperá-lo em uma nova branch. **Incluir reflog do Git** acrescenta à consulta até 200 posições recentes de HEAD, inclusive as de operações feitas fora do Ramo. Essa consulta não copia o reflog para o histórico local.

O registro vem ligado. Guarda o horário, a operação, a referência, os identificadores dos commits e o resultado em `ramo.operations.json` no diretório Git da cópia de trabalho. Abrange commit e amend do painel de commit, reset, exclusão de branches locais, início de rebase e o próprio desfazer. Um rebase que parou por conflito fica como parcial mesmo que seja resolvido depois. Uma interrupção pode deixar o resultado sem confirmação.

O Ramo mantém até 200 operações e remove registros com mais de 30 dias ao consultar ou gravar o histórico. Desmarque **Registrar operações locais** para interromper a gravação. **Limpar histórico** remove os registros do Ramo e preserva o reflog do Git. O histórico não impede que o Git remova objetos expirados.

## Senhas e contas

- **Remotos HTTPS**: a senha ou o token que você digita fica no chaveiro do sistema, e o Ramo não pergunta de novo. Se o `git-credential-manager` ou o `git-credential-libsecret` estiver instalado, ele é usado no lugar. Sem o `libsecret-tools`, a senha fica só na memória, por 15 minutos.
- **Aba Remoto**: lista os repositórios das suas contas do GitHub, GitLab e Bitbucket para clonar. Cada conta precisa de um token de acesso com permissão de leitura, que é guardado só no chaveiro e usado só para listar. A lista foi testada com servidores simulados, não com os serviços reais.

## IA (opcional)

Vem desligada. Em Ferramentas > Preferências > IA, escolha o Claude Code, o Codex, o Gemini CLI, o Copilot CLI, um modelo local pelo Ollama ou um serviço com chave de API. O agente de linha de comando precisa estar instalado e com o seu login feito: o Ramo usa a ferramenta dele e não vê nenhuma senha ou chave.

- **Escrever a mensagem de commit** e **revisar as alterações do stage**: botão de IA abaixo da mensagem de commit. A mensagem segue as regras que você escrever nas preferências ou, se você autorizar, o estilo dos últimos commits.
- **Explicar** um commit, um arquivo alterado ou a diferença de um branch para o atual: botão direito.
- **Gerar textos**: nome de branch e mensagem de stash nos próprios diálogos, notas de versão no menu de uma tag e um plano de squash e reword no rebase interativo.
- **Explicar um erro**: botão de IA no aviso de erro do Git e no log de uma pipeline que falhou.
- **Rascunhar a revisão de um pull request**: ao comentar, aprovar ou pedir mudanças. O rascunho vai para a caixa de comentário e só é publicado quando você enviar.
- **Conversar com a IA**: menu Ações. Tire dúvidas sobre o Git ou sobre o que fazer no repositório. A conversa leva só o que você digita. Se você marcar **Enviar o estado do repositório**, vão também o branch atual, o upstream, a operação em andamento e os caminhos dos arquivos alterados, nunca o conteúdo; cada pergunta mostra o que foi junto. **Perguntar à IA sobre isto…**, no menu de um commit, de um branch ou das alterações locais, abre a conversa com esse conteúdo anexado; ele só vai junto com a sua pergunta. A resposta é só texto: nenhum comando é executado. Quando ela cita uma operação que o Ramo conhece, como `git reset` ou `git rebase`, aparece **Abrir no Ramo**, que abre o diálogo para você conferir e confirmar. A conversa não é guardada depois que a janela fecha.
- **Abrir o agente no terminal**, na pasta do repositório: menu Ações.

Nas preferências, **Modelo** e **Esforço** valem para todas as ações de IA e para a conversa. O modelo é o nome ou apelido que o agente aceita (por exemplo `opus` ou `sonnet` no Claude Code). Vazio usa o padrão da sua conta. **Textos curtos** aceita outro modelo, em geral mais rápido, para mensagem de commit, nome de branch e mensagem de stash. Ao trocar de agente, tudo volta ao padrão. No Ollama, o modelo é obrigatório.

A IA só sugere: nada é alterado no repositório sem você. Antes de usar, saiba que:

- O conteúdo das alterações é enviado à empresa do agente escolhido (Anthropic, OpenAI, Google ou GitHub) ou ao serviço que você cadastrou, e conta no seu plano. Com o Ollama, fica no computador. As últimas mensagens de commit só vão se você marcar essa opção nas preferências, sem as linhas com e-mail e sem as mensagens com formato de token conhecido. Ao explicar um commit ou um branch, vão também as mensagens dele.
- Arquivos que costumam ter segredos (como `.env` e chaves) e textos com formato de token conhecido são apontados antes do envio, e você escolhe se vão. Se esse conteúdo mudar, o Ramo pergunta de novo. A verificação não reconhece todo tipo de senha.
- O agente recebe só esse texto, em uma pasta vazia e sem ferramentas. O Gemini CLI e o Copilot CLI não têm um modo sem ferramentas: rodam na pasta vazia com as opções mais restritas que oferecem. A exceção é a opção do terminal, em que o agente trabalha no repositório com as permissões que você der.

Também é possível usar um serviço compatível com a API da OpenAI. Cadastrado em **Serviços com chave de API**, ele escreve a mensagem de commit; escolhido como agente (**Serviço com chave de API**), o primeiro da lista atende todas as ações. A chave fica no chaveiro ou em uma variável de ambiente. A verificação de segredos antes do envio é a mesma. O endereço precisa usar HTTPS, a não ser que o servidor esteja no próprio computador, e redirecionamentos não são seguidos.

Limites de cada pedido: 200 mil caracteres de alterações, até 60 mil por arquivo; na conversa, 200 mil no total e 150 mil de anexo. No serviço com chave, também 20 rodadas e 10 minutos; nos agentes, 5 minutos.

### Mais ações de IA

- No menu dos arquivos alterados do **Status**, use **Sugerir grupos de commits**. Escolha um grupo para selecionar os arquivos e prepare o commit manualmente.
- No editor de conflitos, selecione um trecho para explicar os dois lados ou pré-visualizar uma proposta. A base aparece na entrada quando o conflito usa marcadores diff3. Você pode aplicar o trecho ao editor, desfazer e decidir depois se quer salvar e preparar.
- Ao comparar duas revisões, clique com o botão direito em um arquivo e escolha **Investigar regressão**. O Ramo lista candidatos do lado de destino do intervalo. Abra o diff ou peça análise do arquivo naquele commit.
- Em **Preferências → IA**, **Verificar agente local** consulta a versão e a ajuda do executável.

Os novos pedidos mostram o conteúdo e o executável de destino antes do envio. Depois da confirmação, o agente produz apenas texto. Etapas de preparo, salvamento e publicação exigem ações na interface.

## Acentos e métodos de entrada

O Ramo só usa o ibus ou o fcitx quando o idioma do sistema é chinês, japonês, coreano ou vietnamita. Nos demais, eles atrapalham os acentos. Para usar um deles mesmo assim, abra o aplicativo com `AVALONIA_IM_MODULE=ibus ramo` (ou `fcitx`).

A matriz de instalação, a integração opcional com Nautilus e o preparo do índice APT estão no [guia de distribuição](docs/INSTALACAO-LINUX.md).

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
