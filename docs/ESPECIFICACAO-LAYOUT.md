# Especificação de layout

Referência: Sourcetree para Windows 2.x/3.x, a partir de imagens públicas oficiais. Itens marcados com (memória) ainda não têm captura que os confirme.

## Janela
- Faixa azul no topo: linha 1 com ícone e menus (Arquivo, Editar, Exibir, Repositório, Ações, Ferramentas, Ajuda) e botões da janela; linha 2 com as abas dos repositórios e o botão +.
- Aba ativa clara, sem espaço entre ela e a barra de ferramentas.

## Barra de ferramentas do repositório (ícone sobre rótulo, cerca de 60 px)
- Esquerda: Commit | Pull, Push, Fetch | Branch, Merge | Stash | Discard | Tag. Pull e Push mostram contador.
- Direita: Git-flow, Remoto, Terminal, Explorador, Configurações.
- Stash e Discard ficam desabilitados quando não há alterações.

## Lateral esquerda (sempre visível)
- WORKSPACE: File Status (com contador), History, Search.
- BRANCHES, TAGS, REMOTES, STASHES, SUBMODULES; depois os extras do SourceGit (worktrees).
- Branch atual em negrito, com marcador circular.

## History
- Barra: filtro de branches, "Mostrar branches remotas", ordenação (data/topológica) e "Ir para".
- Colunas: Graph, Description, Date, Author, Commit (SHA curto).
- Embaixo, à esquerda: dados do commit em cima e arquivos alterados embaixo. À direita: diff do arquivo.

## File Status
- Barra: ordenação e modo de exibição, busca e opções.
- Esquerda: "Staged files" em cima e "Unstaged files" embaixo, com botões de texto (Unstage All/Selected, Stage All/Selected) (rótulos: relato da comunidade, versão 3.4.30).
- Direita: diff, com stage e discard por bloco e linha.
- Embaixo, em toda a largura: autor, mensagem, opções de commit, "Push changes immediately to origin/<branch>" e botões Commit e Cancel (memória).

## Nova aba
- Barra: Local, Remote | Clone, Add, Create.
- Título "Local repositories", pastas à esquerda, busca e lista de repositórios à direita com branch e contadores.

## Marca
- Nenhum nome, logotipo ou ícone da Atlassian. Ícones próprios ou os já incluídos no SourceGit (MIT).

## Itens sem fonte confirmada

Marcados como (memória): não há captura nem documentação oficial que os confirme. Conferir com quem usa o Sourcetree no Windows.

- Pull sem rebase por padrão (memória).
- Tag criada sem envio automático ao remoto por padrão (memória).
- Atalhos: só Ctrl+1 (File Status) e Ctrl+2 (History) têm relato de usuários. A Atlassian não publica a lista do Windows. Os demais atalhos são os do SourceGit.
- Pull, Branch, Merge, Stash, Tag e Descartar usam os diálogos do SourceGit. Só o Push foi refeito, com base na captura da versão Mac.
