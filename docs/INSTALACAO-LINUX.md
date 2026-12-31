# Validação e distribuição no Ubuntu

## Matriz de instalação

O workflow Ramo, iniciado manualmente em Actions, roda o teste de instalação em imagens descartáveis de Ubuntu 24.04 e 26.04 amd64. Ele instala o .deb, abre um repositório sintético no Xvfb, verifica a integração opcional com Nautilus, remove o pacote e abre o AppImage em modo de extração. Cada ambiente publica suas capturas. O script aceita um .deb estável anterior como terceiro argumento para ensaiar a atualização e a reversão.

| Ambiente | Cobertura automatizada | Pendente em sessão gráfica real |
|---|---|---|
| Ubuntu 24.04 amd64 | .deb, atualização da estável 8 para a revisão 11, reversão para a 8, abertura em ambas, remoção, AppImage extraído | Wayland, FUSE, chaveiro, SSH e Nautilus |
| Ubuntu 26.04 amd64 | Instalação limpa do .deb, abertura, remoção, AppImage extraído | Abertura em Wayland via XWayland, recuperação de perfil e chaveiro pela interface conferidos. Restam atualização do pacote instalado, FUSE e SSH com a configuração da sessão |

Na conferência gráfica, crie dois espaços de trabalho, abra repositórios descartáveis, configure uma conta e uma chave de teste e instale a nova versão por cima. Confira se as abas, o espaço ativo e as preferências voltam ao abrir. Verifique que a conta continua acessível pelo chaveiro e que um fetch com a chave de teste funciona. Confirme a abertura do AppImage com FUSE, além da abertura em modo de extração. Registre a revisão, o ambiente e os resultados antes de anunciar suporte.

## Nautilus

Com o .deb instalado, instale o pacote opcional `python3-nautilus` e rode `ramo-nautilus --enable` como a pessoa que usa o Nautilus. Após reiniciar o gerenciador, abra **Abrir no Ramo** no menu de uma pasta local ou no fundo da janela. Use `ramo-nautilus --disable` para remover o vínculo. A desinstalação do .deb remove o código da extensão e o comando de abertura. O AppImage pode ser aberto diretamente pelo terminal com o caminho do repositório.

## Canal APT opcional

O mantenedor escolhe o endereço HTTPS e a custódia da chave antes de publicar o canal. O script recebe o .deb de uma release já promovida e o identificador completo de uma chave de assinatura existente no GnuPG. Requer `dpkg-dev`, `apt-utils`, `gnupg` e Python. O índice só é gerado quando o arquivo coincide com o digest do ativo na release estável informada.

```sh
gh api repos/luizdeangeli/ramo/releases/tags/ramo-2026.26-8 > release-estavel.json
build/scripts/prepare-apt.ramo.sh ramo_2026.26+ramo8_amd64.deb diretorio-vazio IMPRESSAO_DIGITAL_DA_CHAVE release-estavel.json
```

Hospede o diretório como um conjunto. Publique os arquivos em `pool` antes de trocar o índice assinado e mantenha os pacotes anteriores disponíveis para recuperação. Renove o índice antes de vencer e confirme a assinatura com uma instalação descartável. Distribua a impressão digital por um canal independente do repositório. Na troca de chave, distribua primeiro um chaveiro que confie nas duas chaves e só depois passe a assinar com a nova. A reversão usa um pacote anterior com sua versão explícita e autorização de downgrade. Preserve preferências e repositórios na máquina de teste para validar a recuperação.

Depois de verificar a impressão digital e instalar o chaveiro em `/etc/apt/keyrings/ramo.gpg`, a entrada deb822 segue este modelo. Substitua o domínio pelo endereço confirmado do canal.

```text
Types: deb
URIs: https://repositorio.example.invalid/ramo
Suites: stable
Components: main
Signed-By: /etc/apt/keyrings/ramo.gpg
```

A instalação automática é opcional no gerenciador do sistema. Em máquinas que usam `unattended-upgrades`, inclua o padrão `origin=Ramo,codename=stable` na configuração local e confira a seleção com `unattended-upgrade --dry-run`. O aviso do aplicativo continua disponível e o AppImage mantém o download manual. Este repositório de código não publica um canal APT nem contém chaves de distribuição.

## Resultado do ensaio local

No Ubuntu 24.04 em contêiner, o .deb publicado da revisão 8 foi instalado e atualizado para o pacote final da revisão 11. O aplicativo abriu no Xvfb depois da atualização e novamente depois de reinstalar a revisão 8. No Ubuntu 26.04 em contêiner, o pacote final da revisão 11 passou pela instalação limpa e abriu no Xvfb. Em ambos, a ativação opcional do Nautilus foi conferida pelo helper, a remoção concluiu e o AppImage abriu em modo de extração. A extensão também passou no teste de argumentos literais com espaço, aspas e acentos. Um fetch de Git em Ubuntu 26.04 usou uma chave descartável com esses caracteres no caminho contra um servidor SSH em loopback.

No desktop Ubuntu 26.04.1 com Wayland, o executável da revisão 11 extraído do .deb abriu um repositório descartável via XWayland. As revisões 8 e 11 usaram o mesmo perfil descartável em sequência. Ambas recuperaram a aba e o espaço de trabalho ativos, preservaram os dois espaços com suas listas de repositórios e mantiveram o tema configurado. A interface do Ramo validou um token fictício em servidor local, armazenou-o no GNOME Keyring isolado e o reutilizou em uma consulta de repositórios. O token ficou fora das preferências JSON. O chaveiro também confirmou gravação, leitura e remoção de credencial Git pelo executável e de tokens fictícios pelos modelos de conta dos três provedores.

Com Nautilus 50.2.2 e `python3-nautilus` 4.1.0 em sessão isolada, **Abrir no Ramo** abriu um repositório cujo nome contém espaços e acentos e termina em aspas. A extensão usa identificadores distintos para as ações da seleção e do fundo da janela. O aplicativo também abriu, na janela existente, um segundo repositório com aspas e um espaço final no nome. Após as correções, o executável extraído do .deb e o AppImage em modo de extração abriram o repositório com aspas e mostraram seu histórico no Xvfb. O modo de montagem do AppImage exigiu `/dev/fuse`, ausente no ambiente de validação.

Um índice APT de teste foi aceito com uma chave descartável e rejeitado depois de alterar o conteúdo assinado. O gerador conferiu o digest da revisão estável 8 e recusou metadados de pré-release. Em um canal local de teste no Ubuntu 24.04, o APT manteve a revisão 8 instalada quando o pacote da revisão 11 ficou indisponível. Após restabelecer o arquivo, a atualização para a 11 e a reversão para a 8 passaram. Arquivos de teste de configuração e repositório conservaram os mesmos hashes. A publicação, a assinatura e o ensaio no canal de produção continuam pendentes.
