# Plano do Ramo

Lista única do que está pendente. Substitui a avaliação técnica de 24/12/2026, que continua disponível [no histórico](https://github.com/luizdeangeli/ramo/blob/939942c45ad0ba67113b68e919a871def3c0f411/docs/estrategia-e-melhorias.md), com as evidências de cada item.

**Ordem:** primeiro o que pode causar perda de trabalho ou vazamento, depois a estabilização e, por último, a evolução. A arquitetura (C#, .NET 10, Avalonia) e o layout não mudam.

Cada entrega vai em um PR próprio, com testes em repositório descartável. Esforço: **P** mudança localizada, **M** mais de uma camada, **G** projeto próprio.

## Resumo

| Entrega | Itens | Esforço | Situação |
|---|---|---|---|
| **A. Proteger o trabalho local** | 1 a 4 | M | Publicada na revisão 8, com correções na 10 |
| **B. Credenciais** | 5 e 6 | M | Em pré-release na revisão 9, com correções na 10 |
| **C. IA** | 7 e 8 | M | Em pré-release na revisão 9, com correções na 10 |
| **D. Falhas, cancelamento e stash** | 9 a 12 | M | Em pré-release na revisão 9, com correções na 10 |
| **E. Pacotes e publicação** | 13 e 14 | M | Implementada, falta promover uma pré-release |
| **F. Evolução** | 15 a 20 | P/M | Depois da estabilização |

## A. Proteger o trabalho local

- [x] **1. Só o arquivo escolhido muda.** Nomes com `[`, `*`, `?`, `:` no início, aspas, barra invertida ou quebra de linha não atingem mais outros arquivos. Vale para preparar, retirar, descartar, remover, stash parcial, conflitos, volta a uma revisão, diff e patch, submódulos, histórico de pastas e regras do `.gitignore`. O `git mergetool` não respeita esses nomes: se houver risco de abrir outro arquivo, o merge externo é recusado. "Salvar como patch" só grava o arquivo se todas as alterações escolhidas entrarem nele.
- [x] **2. O commit corresponde à confirmação.** Com filtro ativo, o aviso conta também os arquivos ocultos que serão preparados. Se a preparação falhar, não há commit nem envio, e a mensagem é mantida.
- [x] **3. Descarte recuperável.** Vão para a lixeira os arquivos novos, os renomeados e os que deixaram de ser rastreados. Submódulos e repositórios internos são recusados. Se um arquivo rastreado mudar com a janela aberta, o Ramo pede outra confirmação. Vale também para a opção "Descartar" do pull, do checkout e da criação de branch, que não usa mais `git checkout --force`. Tudo é conferido antes da primeira alteração, e a operação para na primeira falha.
- [x] **4. Falha de leitura não parece repositório limpo.** A última lista conhecida é mantida, com um aviso. A barra de status mostra "Estado não lido", e não "Nada para o commit". O mesmo vale para o histórico, que antes aparecia vazio.
- [x] Publicar a revisão 8, com notas em `docs/releases/ramo-2026.26-8.md`.

Limites conhecidos: o item 3 compara tamanho e data do arquivo, e recusa nomes fora de UTF-8. O reset pelo menu do histórico, no modo "Hard", segue o comportamento do Git e não usa a lixeira. O descarte de trechos no diff não pede confirmação. O item 4 avisa, mas não bloqueia ações na lista desatualizada. A busca no histórico e o blame ainda aparecem vazios se a leitura falhar.

## B. Credenciais

- [x] **5. URLs com senha ou token.** São recusadas ao clonar e ao criar ou editar remotos e submódulos. Nos remotos que já existem, há um aviso ao abrir o repositório, e a edição do remoto oferece mover a senha para o chaveiro. Isso inclui senhas com espaço, aspas, `/`, `?` ou `#`. A URL só muda depois que o Git confirma que a senha foi guardada em um lugar definitivo: o `cache`, que a esquece em minutos, não conta.
- [x] **6. Chaveiro sem travar a janela.** As chaves de API são lidas e gravadas fora da interface, com prazo de 60 segundos. O salvamento relê o valor; se ele não conferir ou o chaveiro der erro, a edição continua aberta e o valor anterior é reposto. Sem chaveiro, a chave não é mais descartada em silêncio. Uma chave digitada no lugar do nome da variável de ambiente é recusada, em vez de ir para o arquivo de configuração. O ajudante de senhas do Git também desiste depois de 60 segundos.
- [ ] Publicar junto com a próxima revisão e conferir com o chaveiro real do Ubuntu.

Limites conhecidos: uma senha com `/`, `?` ou `#` que começa só com números antes desse caractere parece uma porta e não é reconhecida. Se ela também tiver `@`, é recusada, mas não é movida. A senha em uma URL exclusiva de push gera o aviso, mas não é movida; o Git a pede de novo. Argumentos extras digitados no clone não são verificados, mas os cabeçalhos de autorização são ocultados no registro.

## C. IA

- [x] **7. Destino e consentimento.** Exigir HTTPS fora do próprio computador, não repassar a autorização em redirecionamentos e deixar o histórico de commits opcional e desligado. A decisão vale para o conteúdo exato e para o servidor: se um deles mudar, perguntar de novo. A chave de um servidor não é usada em outro, e endereços deste computador não passam por proxy. O que o repositório guarda cifrado não é decifrado para a IA. A verificação de segredos também reconhece senhas em URLs e tokens de outros serviços.
  *Aceite:* HTTP externo é bloqueado antes da conexão, e um marcador presente só no histórico não sai sem autorização.
- [x] **8. Limites e cancelamento.** Limitar rodadas e volume lido, e cancelar também a consulta de modelos e os processos.
  *Aceite:* cada limite interrompe o trabalho, e nada continua em segundo plano após o cancelamento.
- [x] Limites da tabela abaixo aprovados pelo dono do projeto.
- [ ] Publicar junto com a próxima revisão e conferir com um agente real.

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
- [ ] Publicar junto com a próxima revisão.

Limites conhecidos: a consulta depois do push não pede senha, então sem senha guardada o resultado é "não confirmado", assim como o das tags enviadas junto. O estado da interface de cada repositório (filtros e últimas mensagens) ainda volta ao inicial se o arquivo estiver ilegível. As leituras de branches, tags e stashes, que são curtas, terminam sozinhas após o cancelamento. O aviso do pull cancelado não inclui arquivos ignorados pelo `.gitignore` nem submódulos.

## E. Pacotes e publicação

- [x] **13. Provar que os pacotes abrem.** A cada PR e envio à `main`, o workflow abre o `.deb` instalado e o AppImage em uma tela virtual, com um repositório descartável. Reprova se a janela não aparecer com o repositório aberto, se ela estiver em branco, se não mostrar o branch e os commits, se mostrar um erro ou se o aplicativo fechar. O próprio teste é conferido com um Git que falha de propósito. As imagens das telas ficam nos artefatos da execução.
- [x] **14. Pré-release com promoção manual.** A tag publica uma pré-release, que o aviso de atualização não anuncia. Depois da conferência em um Ubuntu real, a promoção é feita na página da release (ver "Publicar uma versão" no `README.md`).
- [x] Publicar a revisão 9 como primeira pré-release.
- [ ] Publicar a revisão 10 como pré-release, com notas em `docs/releases/ramo-2026.26-10.md`, conferir em um Ubuntu real e promover. A 9 não deve ser promovida.

Limites conhecidos: a conferência automática usa o Ubuntu do GitHub Actions, sem área de trabalho, sem Wayland e sem chaveiro. A tag da revisão 8 aponta para um commit anterior a esta entrega, então ela é publicada direto como versão final.

## F. Evolução

- [ ] **15. Contas reais** no GitHub, GitLab e Bitbucket. Os testes atuais usam servidores simulados.
- [ ] **16. Atualizações do SourceGit.** Registrar as diferenças intencionais e testar uma atualização em PR isolado.
- [ ] **17. Uso cotidiano.** Validar os comportamentos marcados "a confirmar" na [especificação de layout](ESPECIFICACAO-LAYOUT.md), os atalhos e o leitor de tela. Todo botão já tem um nome, mas o Avalonia 11 não os expõe aos leitores de tela do Linux.
- [ ] **18. Diagnóstico da IA.** Testar a compatibilidade do agente sem enviar código e explicar por que um arquivo foi apontado.
- [ ] **19. Integração com o Linux.** Editor e chave SSH em caminhos com espaços, acentos e aspas. Corrigido e coberto por testes; falta conferir com uma chave real.
- [ ] **20. Traduções.** Os textos novos existem em português e inglês. Definir quais dos demais idiomas serão mantidos.

**Fora do plano por enquanto:** troca de nome, novos provedores, OAuth, outros pacotes e plataformas, compilação nativa como padrão e reformulação visual.

## Decisões adotadas

| Assunto | Decisão |
|---|---|
| Commit de tudo com filtro ativo | Inclui os ocultos, mas só depois de mostrar quantos são |
| Arquivos novos descartados | Lixeira. Se ela falhar, o arquivo fica onde está e a operação para |
| Alterações em arquivos rastreados | Sem cópia automática, porque ela pode reter dados sensíveis. O aviso sugere o stash |
| Arquivos ignorados | Só com a opção própria marcada, e apagados de vez |

**Dependem do dono do projeto:** publicar cada revisão e promovê-la a estável e liberar contas de teste (15).
