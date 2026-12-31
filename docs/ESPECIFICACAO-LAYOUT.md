# Especificação de layout

Referência: Sourcetree para Windows 2.x/3.x, a partir de imagens públicas oficiais. Itens marcados com (memória) ainda não têm captura que os confirme.

## Janela
- Faixa azul no topo: linha 1 com ícone e menus (Arquivo, Editar, Exibir, Repositório, Ações, Ferramentas, Ajuda) e botões da janela; linha 2 com as abas dos repositórios e o botão +.
- Aba ativa clara, sem espaço entre ela e a barra de ferramentas.

## Painel local
- Uma nova aba mantém os grupos à esquerda e exibe Projeto, Branch, Alterações e Sincronização à direita. A estrela fixa os favoritos do espaço atual acima dos demais projetos, em ordem alfabética.
- Ctrl+F pesquisa nomes, caminhos, grupos e a branch atual. O filtro Só favoritos respeita o grupo selecionado.
- O menu de contexto abre o diagnóstico mesmo quando a pasta está indisponível. O relatório pode ser copiado sem incluir dados do servidor.

## Barra inferior (própria do Ramo)

Resumo do repositório da aba aberta: branch atual, branch remoto com commits a enviar e a receber, arquivos no stage e fora dele, conflitos, operação em andamento, stashes e última busca. Clicar em um item abre a tela dele. Em uma aba nova, mostra o número de repositórios. A dica de cada aba traz o resumo dos outros repositórios abertos.

## Barra de ferramentas do repositório (ícone sobre rótulo, cerca de 60 px)
- Esquerda: Commit | Pull, Push, Fetch, Atualizar | Branch, Merge | Stash | Discard, Tag. Pull e Push mostram contador. Atualizar recarrega o repositório como F5.
- Direita: Git-flow, Remoto, Terminal, Explorador, Configurações.
- Stash e Discard ficam desabilitados quando não há alterações.

## Lateral esquerda (sempre visível)
- WORKSPACE: File Status (com contador), History, Search.
- BRANCHES, TAGS, REMOTES, STASHES, SUBMODULES; depois os extras do SourceGit (worktrees).
- Branch atual em negrito, com um anel antes do nome. As demais branches e pastas não têm ícone; as abertas em outra worktree mantêm o do SourceGit.

## History
- Barra: filtro de branches, "Mostrar branches remotas", ordenação (data/topológica) e "Ir para".
- Colunas: Graph, Description, Date, Author, Commit (SHA curto).
- Menu de um commit → **Recuperar em nova branch…**. A janela mostra o assunto, o SHA completo e um nome editável. A confirmação cria a referência sem checkout nem substituição de branch existente.
- Embaixo, à esquerda: dados do commit em cima e arquivos alterados embaixo. À direita: diff do arquivo.

## Prévia da sincronização
- Push de branches e Pull abrem uma janela com origem, destino, horário, estratégia e avisos. Os commits e os arquivos ficam na área rolável, com Cancelar e a ação de confirmação no rodapé.
- Push em lote mostra o número da branch em revisão. Só a última confirmação inicia o envio. No pull, a consulta atualiza a referência remota antes de oferecer a integração.

## Recuperação
- Ações → Ver logs abre uma janela com as abas Logs e Recuperação.
- A aba Recuperação mostra primeiro as operações locais mais recentes. O botão Incluir reflog do Git intercala as entradas de HEAD por horário. As ações usam o commit anterior à operação ou o commit apontado pela entrada do reflog.

## File Status
- Barra: ordenação e modo de exibição, busca e opções.
- Esquerda: "Staged files" em cima e "Unstaged files" embaixo, com botões de texto (Unstage All/Selected, Stage All/Selected) (rótulos: relato da comunidade, versão 3.4.30).
- Direita: diff, com stage e discard por bloco e linha.
- Embaixo, em toda a largura: autor, mensagem, opções de commit, "Push changes immediately to origin/<branch>" e botões Commit e Cancel (memória).

## Nova aba
- Barra: Local, Remote | Clone, Add, Create.
- Título "Local repositories", pastas à esquerda, busca e lista de repositórios à direita com branch e contadores.
- Remote: contas de GitHub, GitLab e Bitbucket à esquerda; repositórios da conta à direita, com busca e link para clonar.

## Diálogos

Abrem presos ao topo da janela, com o título em uma faixa cinza e os botões OK (ou o nome da ação) e Cancelar embaixo. A data é a da captura usada como referência.

| Diálogo | Referência | Observação |
|---|---|---|
| Fetch e Pull | Windows, 2023 | |
| Push | Mac | Sem captura do Windows |
| Branch: aba Nova branch | Windows, 2023 e 2024 | |
| Branch: aba Excluir branches | Windows, por volta de 2015 | |
| Checkout de branch remota | Windows, sem data | Sem a aba "Checkout Existing", que escolhe um commit do histórico |
| Merge pela barra (escolhe o commit) | Windows, 2020 | |
| Merge pelo menu da branch | Windows, 2024 | |
| Tag e Stash | Windows, por volta de 2015 | |
| Contas (Edit Hosting Account) | Windows, sem data | Só token; sem OAuth |
| Descartar | Só descrição em texto | (memória) |
| Rebase, reset, worktree e demais | Diálogos do SourceGit | Só o título e os botões seguem o padrão |

## Atalhos

A Atlassian não publica a lista do Windows. Os atalhos do Ramo vêm da lista extraída por terceiros do instalador 3.4.33, conferida em parte por capturas do menu Ações. A lista completa está em Ajuda > Referência de atalhos (F1).

- Diferença: no Sourcetree, Ctrl+B mostra a barra de favoritos. No Ramo, cria uma branch, como no SourceGit.
- Para liberar as teclas, mudaram em relação ao SourceGit: paleta de comandos (Ctrl+K), copiar caminho absoluto (Ctrl+Alt+C), ferramenta de diff (Ctrl+D), abrir arquivo (Ctrl+Shift+O), detalhes em janela (Ctrl+Shift+N), pesquisa (Ctrl+3) e descartar o trecho selecionado no diff (Ctrl+Shift+D).

## Marca
- Nenhum nome, logotipo ou ícone da Atlassian. Ícones próprios ou os já incluídos no SourceGit (MIT).

## Itens sem fonte confirmada

Marcados como (memória): não há captura nem documentação oficial que os confirme. Conferir com quem usa o Sourcetree no Windows.

- Pull sem rebase por padrão (memória).
- Tag criada sem envio automático ao remoto por padrão (memória).
- Diálogo Descartar: abas, textos e o que vem marcado (memória).
- Push no Windows: a captura disponível é da versão Mac.
- Textos e posições dos diálogos de Tag, Stash e exclusão de branches em versões recentes.
