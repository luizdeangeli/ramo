# Plano do Ramo

Lista única do que está pendente. Substitui a avaliação técnica de 24/12/2026, que continua disponível [no histórico](https://github.com/luizdeangeli/ramo/blob/939942c45ad0ba67113b68e919a871def3c0f411/docs/estrategia-e-melhorias.md), com as evidências de cada item.

**Ordem:** primeiro o que pode causar perda de trabalho ou vazamento, depois a estabilização e, por último, a evolução. A arquitetura (C#, .NET 10, Avalonia) e o layout não mudam.

Cada entrega vai em um PR próprio, com testes em repositório descartável. Esforço: **P** mudança localizada, **M** mais de uma camada, **G** projeto próprio.

## Resumo

| Entrega | Itens | Esforço | Situação |
|---|---|---|---|
| **A. Proteger o trabalho local** | 1 a 4 | M | Publicada na revisão 8, com correções na 10 |
| **B. Credenciais** | 5 e 6 | M | Em pré-release na revisão 10 |
| **C. IA** | 7 e 8 | M | Em pré-release na revisão 10 |
| **D. Falhas, cancelamento e stash** | 9 a 12 | M | Em pré-release na revisão 10 |
| **E. Pacotes e publicação** | 13 e 14 | M | Implementada, falta promover uma pré-release |
| **F. Evolução** | 15 a 20 | P/M | Diagnóstico, integração Linux e traduções conferidos. Ensaios com contas reais, uso cotidiano e atualização do SourceGit seguem abertos |
| **G a K. Novos recursos** | 21 a 40 | Por PR | Implementação local na revisão 11. Validação externa e ativação do canal APT seguem abertas |
| **L. Agentes e conversa** | 41 a 52 | Por PR | 41 e 42 implementados. 43 a 52 são candidatos, ainda sem decisão do dono |

## A. Proteger o trabalho local

- [x] **1. Só o arquivo escolhido muda.** Nomes com `[`, `*`, `?`, `:` no início, aspas, barra invertida ou quebra de linha não atingem mais outros arquivos. Vale para preparar, retirar, descartar, remover, stash parcial, conflitos, volta a uma revisão, diff e patch, submódulos, histórico de pastas e regras do `.gitignore`. O `git mergetool` não respeita esses nomes: se houver risco de abrir outro arquivo, o merge externo é recusado. "Salvar como patch" só grava o arquivo se todas as alterações escolhidas entrarem nele.
- [x] **2. O commit corresponde à confirmação.** Com filtro ativo, o aviso conta também os arquivos ocultos que serão preparados. Se a preparação falhar, não há commit nem envio, e a mensagem é mantida.
- [x] **3. Descarte recuperável.** Vão para a lixeira os arquivos novos, os renomeados e os que deixaram de ser rastreados. Submódulos e repositórios internos são recusados. Se um arquivo rastreado mudar com a janela aberta, o Ramo pede outra confirmação. Vale também para a opção "Descartar" do pull, do checkout e da criação de branch, que não usa mais `git checkout --force`. Tudo é conferido antes da primeira alteração, e a operação para na primeira falha.
- [x] **4. Falha de leitura não parece repositório limpo.** A última lista conhecida é mantida, com um aviso. A barra de status mostra "Estado não lido", e não "Nada para o commit". O mesmo vale para o histórico, que antes aparecia vazio.
- [x] Publicar a revisão 8, com notas em `docs/releases/ramo-2026.26-8.md`.

Limites conhecidos: o item 3 compara tamanho e data do arquivo, e recusa nomes fora de UTF-8. O reset pelo menu do histórico, no modo "Hard", segue o comportamento do Git e não usa a lixeira. O reset hard e o descarte pelo botão de trecho no diff pedem confirmação. O item 4 avisa, mas não bloqueia ações na lista desatualizada. A busca no histórico e o blame ainda aparecem vazios se a leitura falhar.

## B. Credenciais

- [x] **5. URLs com senha ou token.** São recusadas ao clonar e ao criar ou editar remotos e submódulos. Nos remotos que já existem, há um aviso ao abrir o repositório, e a edição do remoto oferece mover a senha para o chaveiro. Isso inclui senhas com espaço, aspas, `/`, `?` ou `#`. A URL só muda depois que o Git confirma que a senha foi guardada em um lugar definitivo: o `cache`, que a esquece em minutos, não conta.
- [x] **6. Chaveiro sem travar a janela.** As chaves de API são lidas e gravadas fora da interface, com prazo de 60 segundos. O salvamento relê o valor; se ele não conferir ou o chaveiro der erro, a edição continua aberta e o valor anterior é reposto. Sem chaveiro, a chave não é mais descartada em silêncio. Uma chave digitada no lugar do nome da variável de ambiente é recusada, em vez de ir para o arquivo de configuração. O ajudante de senhas do Git também desiste depois de 60 segundos.
- [x] Conferir a revisão 11 com o chaveiro do Ubuntu. A tela de contas validou um token fictício em um servidor local, salvou-o no GNOME Keyring isolado e o reutilizou na listagem de repositórios. O token ficou fora das preferências JSON. Gravação, leitura e remoção de credencial Git e tokens fictícios dos três provedores também foram conferidas.

Limites conhecidos: uma senha com `/`, `?` ou `#` que começa só com números antes desse caractere parece uma porta e não é reconhecida. Se ela também tiver `@`, é recusada, mas não é movida. A senha em uma URL exclusiva de push gera o aviso, mas não é movida; o Git a pede de novo. Argumentos extras digitados no clone não são verificados, mas os cabeçalhos de autorização são ocultados no registro.

## C. IA

- [x] **7. Destino e consentimento.** Exigir HTTPS fora do próprio computador, não repassar a autorização em redirecionamentos e deixar o histórico de commits opcional e desligado. A decisão vale para o conteúdo exato e para o servidor: se um deles mudar, perguntar de novo. A chave de um servidor não é usada em outro, e endereços deste computador não passam por proxy. O que o repositório guarda cifrado não é decifrado para a IA. A verificação de segredos também reconhece senhas em URLs e tokens de outros serviços.
  *Aceite:* HTTP externo é bloqueado antes da conexão, e um marcador presente só no histórico não sai sem autorização.
- [x] **8. Limites e cancelamento.** Limitar rodadas e volume lido, e cancelar também a consulta de modelos e os processos.
  *Aceite:* cada limite interrompe o trabalho, e nada continua em segundo plano após o cancelamento.
- [x] Limites da tabela abaixo aprovados pelo dono do projeto.
- [x] O Codex CLI 0.180.0 autenticado pelo ChatGPT respondeu ao marcador de uma requisição sintética executada pela integração do Ramo. O ensaio usou somente o texto de teste.

| Limite | Valor | Ao atingir |
|---|---|---|
| Leitura das alterações no Git | 10 milhões de caracteres | Nada é enviado, com aviso |
| Conteúdo enviado por pedido | 200 mil caracteres, 60 mil por arquivo | O restante é cortado, com aviso |
| Mensagens de commit enviadas junto | 20 mil caracteres | O restante é cortado, com aviso |
| Rodadas no serviço com chave | 20 | A última exige a resposta; sem ela, para com erro |
| Tempo | 10 minutos no serviço com chave, 5 nos agentes | Para com erro |

Limites conhecidos: servidores de IA em outro computador da rede local também precisam de HTTPS. Os cabeçalhos extras do serviço ficam nas preferências, então não devem conter senhas. Cancelar não fecha um pedido de desbloqueio do chaveiro já aberto, que termina sozinho em até 60 segundos.

## D. Falhas, cancelamento e stash

- [x] **9. Stash automático pela identidade.** Pull, checkout e criação de branch reaplicam só o stash que criaram, identificado pelo commit. Se a operação falhar sem mudar nada, o trabalho volta na hora. Se não der para reaplicar, um aviso diz em qual stash ele está. Se voltar com conflitos, o aviso diz para não aplicar o stash de novo. Se a lista de stashes não puder ser lida, a operação não começa. Aplicar e excluir um stash pela lista também usam o commit, não a posição. Depois de um pull com squash ou sem commit, o trabalho fica no stash, com aviso, para não tirar do stage o que chegou. Fechar o Ramo durante uma operação pede confirmação e, se o trabalho tiver ficado no stash, um aviso aparece ao reabrir o repositório.
- [x] **10. Cancelamento não é sucesso.** Os comandos distinguem concluído, falhou e cancelado. Cancelar encerra o Git e os processos filhos, com até 10 segundos para ele remover os arquivos de trava. Se um pull cancelado deixar arquivos pela metade, um aviso diz quais. As leituras do histórico, da busca, do blame e dos detalhes do commit também são encerradas.
- [x] **11. Resultado remoto incerto.** A exclusão de branches mostra o que foi e o que não foi excluído, com o motivo. Se o remoto não responder, nada é excluído. Um branch remoto só é excluído se ainda estiver no commit que o Ramo conhece. Todo envio forçado exige que o destino esteja no commit mostrado na janela ou, se for um branch novo, que ele ainda não exista. Depois de um push cancelado ou interrompido, o Ramo consulta o remoto e diz se chegou, se não chegou ou se não foi possível confirmar.
- [x] **12. Configurações ilegíveis.** O arquivo original é copiado antes de qualquer gravação, com aviso. Se a cópia falhar, nada é gravado sobre ele. A cópia não se repete a cada abertura, e só o dono do arquivo pode lê-la. Vale para as preferências, a lista de chaves de API e as configurações do repositório.
- [x] Publicar na pré-release 10.

Limites conhecidos: a consulta depois do push não pede senha, então sem senha guardada o resultado é "não confirmado", assim como o das tags enviadas junto. O estado da interface de cada repositório (filtros e últimas mensagens) ainda volta ao inicial se o arquivo estiver ilegível. As leituras de branches, tags e stashes, que são curtas, terminam sozinhas após o cancelamento. O aviso do pull cancelado não inclui arquivos ignorados pelo `.gitignore` nem submódulos.

## E. Pacotes e publicação

- [x] **13. Provar que os pacotes abrem.** A cada PR e envio à `main`, o workflow abre o `.deb` instalado e o AppImage em uma tela virtual, com um repositório descartável. Reprova se a janela não aparecer com o repositório aberto, se ela estiver em branco, se não mostrar o branch e os commits, se mostrar um erro ou se o aplicativo fechar. O próprio teste é conferido com um Git que falha de propósito. As imagens das telas ficam nos artefatos da execução.
- [x] **14. Pré-release com promoção manual.** A tag publica uma pré-release, que o aviso de atualização não anuncia. Depois da conferência em um Ubuntu real, a promoção é feita na página da release (ver "Publicar uma versão" no `README.md`).
- [x] Publicar a revisão 9 como primeira pré-release.
- [x] Publicar a revisão 10 como pré-release em 27 de dezembro de 2026.
- [ ] Conferir a revisão escolhida em um Ubuntu real e promover. A revisão estável publicada ainda é a 8. A revisão 11 foi preparada localmente.

Limites conhecidos: a conferência automática usa o Ubuntu do GitHub Actions, sem área de trabalho, sem Wayland e sem chaveiro. A tag da revisão 8 aponta para um commit anterior a esta entrega, então ela é publicada direto como versão final.

## F. Evolução

- [ ] **15. Contas reais** no GitHub, GitLab e Bitbucket. O cliente do Ramo autenticou com uma conta do GitHub e leu dados de repositórios públicos. GitLab e Bitbucket ainda precisam de contas de teste.
- [ ] **16. Atualizações do SourceGit.** Diferenças e ensaio de integração registrados em [SOURCEGIT.md](SOURCEGIT.md). A tag estável consultada já é ancestral do Ramo. A ponta de desenvolvimento gerou conflitos no ensaio. O PR isolado fica para a próxima atualização estável.
- [ ] **17. Uso cotidiano.** Validar os comportamentos marcados "a confirmar" na [especificação de layout](ESPECIFICACAO-LAYOUT.md) e os atalhos. No ensaio de acessibilidade do Ubuntu 26.04, o barramento AT-SPI identificou um diálogo GTK de controle. A janela do Ramo com Avalonia 11.3.22 ficou fora do barramento, então o ensaio de leitor de tela continua aberto.
  *Ensaio de migração:* o Avalonia 12 oferece AT-SPI no backend X11. Em uma cópia descartável, o Avalonia 12.2.2 encontrou incompatibilidades de foco e rolagem com a revisão de AvaloniaEdit usada pelo Ramo. Uma migração precisa atualizar também o editor e validar os diffs, o foco pelo teclado e a leitura no AT-SPI antes da distribuição. [Guia de Linux do Avalonia](https://docs.avaloniaui.net/docs/platform-specific-guides/linux) · [Mudanças do Avalonia 12](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes)
- [x] **18. Diagnóstico da IA.** Preferências consulta versão e opções locais do agente. A revisão de arquivos sensíveis informa se o motivo foi o caminho ou o conteúdo.
- [x] **19. Integração com o Linux.** Testes do Ramo cobrem os argumentos do editor e do SSH. Um fetch em Ubuntu 26.04 com OpenSSH em loopback confirmou o uso de uma chave descartável em caminho com espaços, acentos e aspas.
- [x] **20. Traduções.** Português e inglês recebem os textos próprios do Ramo. Os demais idiomas continuam disponíveis com os textos herdados do SourceGit.

**Fora do plano por enquanto:** troca de nome, novos provedores, OAuth, outros pacotes e plataformas, compilação nativa como padrão e reformulação visual.

## Decisões adotadas

| Assunto | Decisão |
|---|---|
| Commit de tudo com filtro ativo | Inclui os ocultos, mas só depois de mostrar quantos são |
| Arquivos novos descartados | Lixeira. Se ela falhar, o arquivo fica onde está e a operação para |
| Alterações em arquivos rastreados | Sem cópia automática, porque ela pode reter dados sensíveis. O aviso sugere o stash |
| Arquivos ignorados | Só com a opção própria marcada, e apagados de vez |

**Dependem do dono do projeto:** publicar cada revisão e promovê-la a estável e liberar contas de teste (15).

## Sequência de implementação

Os marcos 1.1 a 1.5 indicam ordem de trabalho. As versões publicadas continuam usando `ramo-<VERSION>-<revisão>`. Cada caixa abaixo corresponde a um PR. Nos projetos grandes, abrir um PR por etapa ou provedor, mantendo a caixa aberta até cumprir o aceite completo.

| Marco | Resultado para quem usa | Dependências |
|---|---|---|
| Estável | Instalar e atualizar a partir da versão anterior sem perder preferências | Fechar B a E na revisão 10 ou sucessora corrigida. Conferir no Ubuntu 26.04, incluindo chaveiro e agente. Promoção manual pelo dono |
| [1.1](#g-11-recuperação-e-sincronização) | Encontrar trabalho anterior e entender o impacto de pull e push | Estável. Começar pelo 21. Fazer 16 e 17 durante o marco |
| [1.2](#h-12-vários-repositórios) | Acompanhar projetos e separar identidades | 21 e 25. Preparar o 15 em paralelo |
| [1.3](#i-13-revisão-e-integração-contínua) | Revisar mudanças e acompanhar verificações | 15 por provedor e 29 para seleção de conta |
| [1.4](#j-14-assistência-por-ia) | Receber sugestões verificáveis sem alteração automática | 18 e C. Só a descrição de PR depende do 33 |
| [1.5](#k-15-ubuntu-e-atualizações) | Abrir projetos pelo gerenciador de arquivos e atualizar pelo sistema | 19 e E. Validar distribuição antes de automatizar |

### Regras de entrega

- Manter o layout e a arquitetura atuais. Separar consultas Git, estado da tela e apresentação em `Commands`, `ViewModels` e `Views`. Registrar no item 16 as extensões do Ramo e automatizar um relatório periódico de mudanças do SourceGit desde a última integração, sem merge automático.
- Todo PR inclui cenário de sucesso, falha e cancelamento quando aplicável. Usar `GitSandbox`, remotos locais descartáveis e `FakeHostingServer`. Rodar `dotnet test tests/Ramo.Tests`, verificar formatação dos dois projetos e exigir o workflow de pacotes verde antes de publicar.
- Para telas, incluir português e inglês, navegação por teclado, nomes acessíveis e teste nos temas claro e escuro. Seguir a decisão do item 20 para os demais idiomas. Documentar mudanças no README e na especificação de layout quando aplicável.
- Nunca registrar tokens, conteúdo de arquivos ou argumentos sensíveis. Falha de leitura mantém o último resultado identificado como desatualizado. Revalidar o estado antes de executar uma ação baseada em prévia.

## G. 1.1 Recuperação e sincronização

- [x] **21. Referência de qualidade (M).** [Teste e medições locais](PERFIL.md) incluem o pacote estável da revisão 8 no mesmo ambiente. Estender o teste de abertura de E com operações por teclado em Histórico e Status. Comparar capturas com dados, fonte e escala fixos, mascarando horários. Medir abertura, atualização e memória em repositórios sintéticos com 100 mil commits e 10 mil arquivos. Registrar ambiente e mediana de cinco execuções.
  *Aceite:* uma regressão visual induzida aparece no relatório com imagem da diferença. Guardar medições da versão estável para comparar os próximos marcos.
- [x] **22. Histórico de operações (M).** Ações → Ver logs → Recuperação mostra reset, exclusão local, amend do painel de commit e início de rebase. Por cópia de trabalho, até 200 registros por 30 dias, com limpeza e opção de desligar. O resultado descreve a execução inicial. Continuar ou abortar um rebase depois não reclassifica o registro.
  *Aceite:* após reiniciar, distinguir cancelamento de sucesso e localizar a ponta de uma branch excluída pelo Ramo. Limpar eventos não altera o reflog do Git.
- [x] **23. Central de recuperação (M, após 22).** A aba Recuperação combina os registros locais com até 200 entradas do reflog de HEAD sob demanda. Oferece comparação com HEAD e recuperação em branch nova sem checkout. O Histórico também oferece recuperação direta. Reset hard e descarte de trecho alertam sobre edições sem commit.
  *Aceite:* recuperar a ponta anterior a reset, amend, rebase e exclusão registrada sem mudar HEAD, stage ou arquivos locais. Testar nome ocupado, objeto expirado e reflog ausente. Não prometer recuperar edições nunca gravadas pelo Git nem criar cópias automáticas.
- [x] **24. Prévia de push (M).** Push de uma ou várias branches consulta o destino de envio e mostra revisões, commits exclusivos, arquivos, linhas e binários. A confirmação envia o SHA local exibido e usa o SHA remoto como condição no envio forçado. Vários endereços de envio no mesmo remoto não são suportados. Tags avulsas e envio de revisão pelo Histórico seguem com diálogos próprios.
  *Aceite:* um segundo clone que avança o remoto após a prévia impede a sobrescrita. Testar primeira publicação, destino diferente do upstream e desconexão com a confirmação pós-envio existente.
- [x] **25. Prévia de pull (M).** O fetch atualiza a referência de acompanhamento selecionada. A prévia mostra horário, commits exclusivos, diferenças entre as pontas, estratégia e possibilidade de avanço direto. Para merge divergente, usa `git merge-tree` quando compatível. Rebase informa a indisponibilidade da previsão. A integração usa o SHA exibido.
  *Aceite:* fechar a prévia preserva branch local, índice e arquivos. Testar divergência, conflito, ausência de upstream, trabalho local e mudança da ponta entre consulta e execução. Integrar apenas a revisão apresentada.

## H. 1.2 Vários repositórios

- [x] **26. Painel por espaço de trabalho (M).** A página Local mantém grupos compartilhados, favoritos por espaço e busca por projeto, pasta, caminho ou branch atual. Mostra alterações e distância do upstream. Abrir um projeto reutiliza a aba existente.
  *Aceite:* distinguir repositório limpo, inacessível, sem upstream e HEAD destacado. Abrir o painel sem rede nem pedido de credenciais.
- [x] **27. Atualização em segundo plano (M, após 26).** A consulta inicial é local. O fetch dos favoritos sem aba aberta é opcional, com intervalo de 1 a 60 minutos enquanto o painel local está visível. Limite de três projetos, sem prompts, com cancelamento ao descarregar o painel.
  *Aceite:* com 50 projetos sintéticos e um remoto lento, a busca continua disponível, as demais linhas atualizam e nenhuma consulta é duplicada. Comparar consumo com o item 21.
- [x] **28. Diagnóstico por projeto (M, após 26).** O menu de contexto explica problemas de acesso, Git ausente, upstream indisponível, operação pendente e falha de autenticação do último fetch do painel. Oferece acesso às preferências, seleção de pasta ou abertura do projeto.
  *Aceite:* reproduzir cada caso e conferir que o diagnóstico não modifica o projeto nem expõe credenciais ao copiar o relatório.
- [x] **29. Perfis de trabalho (M).** O espaço referencia uma conta cadastrada para a página Remoto e guarda nome, e-mail e caminho opcional da chave SSH por remoto. O painel mostra a identidade efetiva e as mudanças antes de gravar a configuração de cada projeto selecionado.
  *Aceite:* alternar entre dois clientes no mesmo servidor sem cruzar contas. Abrir um espaço não reescreve a configuração Git. Aplicação explícita afeta somente os projetos selecionados.

## I. 1.3 Revisão e integração contínua

Entregar primeiro no GitHub e depois no GitLab. Reutilizar contas existentes. Validar cada fluxo em servidor simulado e depois em projeto descartável do provedor. Bitbucket segue no item 15 para os recursos atuais.

- [ ] **30. Consultar PRs e MRs (M por provedor).** Listar com paginação e filtros, abrir detalhes, diff, comentários e issues vinculadas. Exibir link para o navegador quando faltar permissão ou suporte.
  *Situação:* no GitHub real, o Ramo consultou a lista de PRs, detalhes, arquivos e comentários de um PR público do Ramo e duas páginas distintas de PRs fechados do SourceGit. No GitLab, os filtros aberto, fechado, integrado e todos têm cobertura com servidor simulado.
  *Aceite:* testar lista vazia, segunda página, acesso negado e limite de requisições sem misturar dados entre contas.
  *GitHub:* filtros, paginação, detalhes, patches, comentários e referências a issues na descrição.
  *GitLab:* mesmos controles, com subgrupos, filtro de MRs integradas, discussões e issues relacionadas pela API. Ambos os provedores foram testados com respostas simuladas. O item permanece aberto até a validação com contas reais.
- [x] **31. Checkout de revisão (M, após 30).** Em Detalhes, criar uma branch local no SHA mostrado pela API, após conferir a referência da PR ou MR no remoto. A operação preserva a branch ativa, o stage e a cópia de trabalho.
  *Aceite:* testar fork, branch homônima, revisão atualizada e alterações locais incompatíveis, sem descarte ou sobrescrita.
- [x] **32. Pipelines e logs (M, após 30).** A janela da proposta mostra GitHub Actions e GitLab CI para o SHA exibido, com tarefas, etapas e duração quando disponíveis. O log de falha é lido sob demanda, com até 64 KiB exibidos e 8 MiB lidos por consulta. O fechamento cancela a leitura.
  *Aceite:* resultado de um commit anterior não aparece como aprovação do atual. Testar indisponibilidade, log extenso e cancelamento.
- [x] **33. Criar e revisar propostas (G, após 30).** Separar criação, comentários e parecer em PRs próprios. A tela confere conta, origem, destino, revisão e texto antes da publicação. A criação local usa branches do mesmo projeto. GitLab oferece comentário e aprovação, com as demais ações no navegador.
  *Aceite:* preservar rascunho em falha, pedir nova revisão se o SHA mudar e consultar o servidor antes de repetir uma publicação com resposta incerta.

## J. 1.4 Assistência por IA

Preservar geração de mensagens, revisão do stage e explicações existentes. Reutilizar agentes e serviços configurados, consentimento por destino e conteúdo, limites e cancelamento da seção C. Usar respostas simuladas nos testes. Manter todos os fluxos Git disponíveis com IA desligada.

- [x] **34. Divisão de commits (M).** Propor grupos de arquivos com justificativa e mensagem. Vincular cada sugestão ao diff original e encaminhar a seleção ao preparo manual.
  *Aceite:* detectar trechos duplicados, omitidos ou alterados. Gerar a proposta não muda o stage.
- [x] **35. Descrição de PR (P, após 33).** Gerar rascunho editável a partir do diff autorizado entre origem e destino. Separar resumo, riscos e testes informados.
  *Aceite:* não afirmar que testes foram executados sem evidência. Cancelar preserva o texto anterior e nada é publicado automaticamente.
- [x] **36. Conflitos assistidos (G).** Explicar os dois lados e a base presente nos marcadores diff3. Depois exibir uma proposta comparável e permitir aplicá-la ao editor por trecho, com desfazer. Manter salvamento e marcação de resolução manuais.
  *Aceite:* testar merge e rebase, arquivo alterado durante a consulta, binário, segredo detectado e resposta inválida. Nenhuma sugestão executa comandos ou conclui o conflito.
- [x] **37. Investigação de regressões (M).** Entre duas revisões escolhidas, filtrar localmente por caminho e abrir o diff dos commits candidatos. Solicitar análise apenas dos trechos autorizados.
  *Aceite:* em histórico sintético com regressão conhecida, cada hipótese aponta para evidência conferível. Indicar incerteza, sem checkout ou execução automática de código.

## K. 1.5 Ubuntu e atualizações

- [ ] **38. Matriz de instalação (M).** Testar instalação limpa, atualização, abertura e remoção do .deb e execução do AppImage no Ubuntu 26.04 e 24.04 LTS amd64. Conferir Wayland, chaveiro, SSH, preferências e espaços de trabalho.
  *Situação:* os pacotes passaram em contêineres com Xvfb. No Ubuntu 24.04, a revisão 11 abriu após atualizar da estável 8, e a revisão 8 abriu após a reversão. No desktop Ubuntu 26.04, a revisão 11 recuperou a aba, o tema e os espaços de trabalho de um perfil descartável da revisão 8, em sessão Wayland via XWayland. A interface confirmou o chaveiro com servidor local. Restam a atualização do pacote instalado no desktop 26.04, o AppImage com FUSE e o SSH com a configuração da sessão gráfica. [Matriz e limites](INSTALACAO-LINUX.md).
  *Aceite:* publicar matriz com resultados por ambiente e limitações. Só anunciar suporte às combinações aprovadas.
- [x] **39. Nautilus (P, após 38).** O .deb inclui a extensão opcional “Abrir no Ramo” e o comando de ativação por usuário. A seleção de pasta é passada como argumento ao Ramo.
  *Situação:* o menu do Nautilus abriu o repositório selecionado com espaços, acentos e aspas. Com a janela já aberta, o Ramo recebeu também um caminho com espaço final e abriu o segundo repositório.
  *Aceite:* testar espaços, acentos, aspas, subpasta, pasta sem Git e aplicativo já aberto. Remover a integração ao desinstalar.
- [ ] **40. Atualização automática opcional (G, após 38).** Manter o aviso atual. Primeiro definir hospedagem e custódia da chave. O ensaio com chave descartável confirmou a rejeição de assinatura alterada, a preservação da instalação quando o pacote ficou indisponível e a atualização e reversão em um canal APT local. O preparo do índice e a rotação de chave estão no [guia de distribuição](INSTALACAO-LINUX.md). Depois oferecer canal APT assinado para versões estáveis do .deb e instalação automática optativa pelo gerenciador do sistema. Para AppImage, manter aviso e download manual até haver verificação de assinatura e substituição reversível.
  *Aceite:* em máquina descartável, atualizar preservando dados, rejeitar assinatura inválida e pré-release, simular interrupção e retornar à versão anterior. O aplicativo não solicita senha administrativa nem instala por conta própria.

## L. Agentes e conversa

- [x] **41. Modelo e esforço do agente (P).** Preferências → IA tem os campos Modelo e Esforço para o agente escolhido. Vazio usa o padrão do agente. Os valores viram as opções `--model` e `--effort` do Claude Code e do Codex. Um nome de modelo que pareça uma opção ou tenha espaço, aspas ou outro caractere fora do esperado é ignorado. A janela de cada pedido mostra agente, modelo e esforço.
  *Aceite:* um agente simulado recebe as opções escolhidas e nenhuma quando os campos estão vazios. A verificação do agente local acusa a falta dessas opções.
  *Limite:* o ensaio usou o Claude Code 2.1 para conferir as opções e um agente simulado para a execução. As opções do Codex não foram conferidas com o Codex real.
- [x] **42. Conversa com a IA (M).** Ações → Conversar com a IA abre uma janela de perguntas e respostas com o agente escolhido. O agente continua sem ferramentas e fora do repositório. O estado do repositório (nomes, nunca conteúdo) só vai com a opção marcada, e cada pergunta mostra o que foi junto. Arquivos que costumam ter segredos são contados, mas não nomeados. Uma pergunta com formato de token conhecido não é enviada. Limite de 60 mil caracteres por pedido: as mensagens mais antigas ficam de fora, com aviso.
  *Aceite:* falha e cancelamento devolvem a pergunta ao campo e não deixam pergunta sem resposta na conversa.
  *Limite:* a resposta chega inteira, sem transmissão aos poucos, e é mostrada como texto simples. A conversa não é guardada.

### Comparação com outros clientes

Os itens 43 a 54 vêm da comparação com GitKraken, Tower, Fork, Sublime Merge, SmartGit, GitHub Desktop e GitButler, feita de memória em dezembro de 2026: conferir cada produto antes de citar a comparação. Valem as mesmas regras: a IA só sugere, e o que sai do computador é mostrado antes. Nenhum agente real foi chamado nos ensaios: a execução usou agentes simulados, e os provedores, um servidor simulado. As telas dos dez itens foram conferidas assim, em tela virtual e com repositório descartável.

- [x] **43. Conversa com leitura consentida (M, após 42).** **Perguntar à IA sobre isto…** no menu de um commit, de um branch e das alterações locais abre a conversa com esse conteúdo anexado. O anexo passa pela mesma conferência de arquivos sensíveis e só vai junto com a pergunta, que mostra o que foi enviado. Pode ser removido antes do envio.
  *Aceite:* o anexo com arquivo sensível fica de fora até a pessoa decidir, e a pergunta sem anexo não leva conteúdo.
  *Limite:* até 150 mil caracteres de anexo e 200 mil por pedido.
- [x] **44. Explicar erro do Git e log de pipeline (P).** Botão de IA no aviso de erro e na janela de pipelines, com o texto exibido como entrada, mostrado antes do envio.
  *Aceite:* conferido na tela com um fetch que falha e com o log de uma tarefa que falhou.
- [x] **45. Do texto à tela (M, após 42).** Quando a resposta cita `git reset`, `revert`, `cherry-pick`, `rebase`, `merge`, `stash`, `switch -c`, `pull`, `push` ou `fetch` a conversa oferece **Abrir no Ramo**, que abre o diálogo correspondente se o alvo existir no repositório. Nada roda sem a confirmação do próprio diálogo.
  *Aceite:* comandos com `--continue`, `--abort`, alvos de exemplo e caminhos com `..` não viram botão. No máximo quatro por resposta.
  *Limite:* o diálogo abre com o alvo, não com todas as opções que o texto sugerir: um `reset --soft` abre o diálogo de reset no modo padrão.
- [x] **46. Mais textos gerados (P).** Nome de branch e mensagem de stash nos próprios diálogos, notas de versão no menu da tag (da tag anterior até ela) e plano de squash e reword no rebase interativo.
  *Limite:* o plano do rebase é texto: a pessoa aplica as ações na lista.
- [x] **47. Revisão de PR com IA (M, após 33).** Ao comentar, aprovar ou pedir mudanças, **Rascunhar revisão com IA** lê os patches que o provedor informa, mostra o que seria enviado e põe o rascunho na caixa de comentário. Arquivos sensíveis ficam de fora, e o título e os patches são tratados como dado.
  *Aceite:* um patch com uma linha em forma de cabeçalho de arquivo não troca o arquivo em análise.
  *Limite:* é um comentário único, não comentários por linha. Lê até 8 páginas de arquivos (200) e avisa quando a revisão é parcial. Não foi conferido em um provedor real.
- [x] **48. Mais agentes e modelo por ação (M, após 41).** Gemini CLI, Copilot CLI, Ollama e **Serviço com chave de API**, que leva todas as ações de IA ao primeiro serviço cadastrado, em uma única chamada sem ferramentas. O campo **Textos curtos** escolhe outro modelo para mensagem de commit, nome de branch e mensagem de stash. O esforço do Codex passou a usar `--effort`.
  *Aceite:* cada agente simulado recebe as opções do seu tipo. O Ollama sem modelo não é chamado.
  *Limite:* Codex 0.180, Gemini CLI 0.74 e Copilot CLI 1.0 aceitaram as opções até o ponto do login. O Gemini e o Copilot não têm um modo sem ferramentas como o do Claude Code: rodam em pasta vazia com as opções mais restritas que oferecem, e o Gemini avisou que ignora o modo de aprovação em pasta não confiável. O Ollama não foi instalado nem conferido.
- [x] **49. Desfazer e refazer (M, após 22).** **Repositório → Desfazer última operação do Git** leva de volta o último commit, amend, reset, rebase ou exclusão de branch feito no Ramo. O commit comum passou a entrar no histórico de operações. O desfazer é registrado, então desfazê-lo refaz. Commit e amend voltam com `reset --soft`; reset e rebase, com `reset --keep`, que não passa por cima de alteração local.
  *Aceite:* nada é desfeito se o branch saiu de onde a operação o deixou, se o branch atual é outro, durante merge, rebase ou cherry-pick, ou se a operação não terminou bem. Um branch recriado só é excluído de novo se continuar no mesmo commit. Conferido na tela com commit, desfazer e refazer.
  *Limite:* só a última operação, e sem atalho: Ctrl+Z continua sendo o desfazer de texto. Não cobre stash, merge, descarte de alterações nem o rebase que levou branches empilhadas.
- [x] **50. Branches empilhadas (M).** O diálogo de rebase mostra as branches locais sobre as quais o branch atual foi feito e, por padrão, as leva junto com `git rebase --update-refs`. Sem a opção, o Ramo passa `--no-update-refs`.
  *Aceite:* a pilha vem da base para cima e ignora branches fora dela.
  *Limite:* não há visão de pilha na lista de branches, e o rebase interativo e o pull com rebase não mudaram.
- [x] **51. Painel de pendências (M, após 30).** **Repositório → Minhas pendências** lista, para uma conta do GitHub ou do GitLab, as revisões pedidas à pessoa, as solicitações que ela abriu e as issues atribuídas a ela, em todos os projetos. Abre no navegador e, no repositório do projeto, **Criar branch a partir da issue** abre o diálogo de branch com um nome sugerido.
  *Aceite:* links para outro servidor são descartados, e a conta de um servidor não é consultada em outro.
  *Limite:* uma conta por vez, as 50 mais recentes de cada tipo, sem Bitbucket. Conferido só com servidor simulado.
- [x] **52. Aviso antecipado de conflito (M, após 25).** Quando o branch atual e o upstream se afastaram, a barra de status mostra em quantos arquivos o pull vai conflitar, com a lista na dica. Usa `git merge-tree` e não altera nada.
  *Aceite:* conferido na tela com um repositório divergente.
  *Limite:* vale para os commits já baixados e para o merge: não considera edições locais nem o rebase, e não compara com outros branches.
- [x] **53. Quadro de branches (M).** A página **Quadro** (Ctrl+5) mostra as branches locais e remotas em cartões, com uma linha por autor do último commit e as colunas Em andamento, Paradas (sem commit há mais de 14 dias) e Integradas (tudo já na base, por 30 dias). Compara com a branch padrão do remoto, ou `main`, ou `master`. Um clique leva ao commit no histórico, e o menu faz o checkout. Só lê: usa `git for-each-ref` com `ahead-behind`.
  *Aceite:* a branch remota que uma local segue não vira um segundo cartão, e a base não aparece. Conferido na tela com um repositório de três autores: filtro **Só as minhas**, menu do cartão, clique e atualização depois de uma branch criada por fora.
  *Limite:* o Git não guarda o dono da branch: vale o autor do último commit, então commits feitos por um agente aparecem na linha do agente. Sem o provedor (item 54) não há colunas de revisão nem de aprovação, e uma branch integrada por squash continua em Em andamento. Mostra as 500 branches mais recentes e precisa do Git 2.41.
- [x] **54. Quadro com o provedor (M, após 53 e 30).** Com uma conta do GitHub ou do GitLab para o servidor do repositório, o Quadro ganha **Em revisão** (solicitação aberta) e **Prontas para integrar** (o provedor diz que pode integrar: `mergeable_state` limpo no GitHub, `detailed_merge_status` no GitLab), no lugar de **Paradas**, que vira uma marca no cartão. O cartão mostra número, verificações, revisão, rascunho e conflito, e abre a solicitação no navegador. A solicitação aberta pela conta vai para a linha de quem usa o computador, e a integrada por squash leva a branch para **Integradas**.
  *Aceite:* a branch de outro remoto, a de um fork e a que recebeu commits depois da integração não são confundidas com a da solicitação. O endereço aberto no navegador é montado pelo Ramo. O que o token não pode ler fica como desconhecido. Conferido na tela com um servidor simulado no formato do GitHub.
  *Limite:* lê as 100 solicitações abertas mais recentes e detalha 20 (três consultas por solicitação no GitHub, duas no GitLab), só ao abrir o quadro e em **Atualizar**. Uma conta e um projeto por vez, sem Bitbucket. Não foi conferido em um provedor real, e o GitLab só em testes automatizados.

**Decisões antes da distribuição:** o dono define a infraestrutura e a custódia das chaves do item 40. A promoção de cada versão estável continua manual.
