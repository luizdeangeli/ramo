# Histórico e Status em um repositório grande

Em Actions, execute o workflow Ramo manualmente e baixe a pasta `perfil` do artefato `telas`. Para repetir no Ubuntu com o pacote instalado e as dependências do teste de abertura, use uma pasta de saída nova.

```sh
xvfb-run -a -s "-screen 0 1280x800x24" python3 build/scripts/profile.ramo.py perfil ramo
bash build/scripts/compare.ramo.sh perfil
bash build/scripts/compare.ramo.sh perfil perfil-da-versao-estavel
```

A segunda linha compara a primeira e a quinta execução. A terceira compara a última com uma referência já extraída. Guarde a referência com o identificador da versão. Use o mesmo sistema, fontes, resolução, escala e tema. O teste mascara a coluna de datas e produz imagens de diferença. O controle negativo cobre a barra de ferramentas de magenta e deve gerar diferenças em `control.png`.

Cada abertura usa um perfil novo e o mesmo repositório temporário com 100 mil commits e 10 mil arquivos rastreados. O teste observa o commit mais recente, abre Status com Ctrl+1, cria um arquivo, pressiona F5 e verifica o novo nome. Ctrl+2 deve voltar ao Histórico. O relatório registra o instante da captura confirmada por OCR. Os tempos incluem esperas entre capturas e a atualização pode ocorrer também pelo monitor de arquivos. O pico de memória é o VmHWM do processo principal.

## Referência local preliminar

Build Release de 03019baf (revisão 10), Ubuntu 26.04.1 amd64, Git 2.53.0, 20 CPUs lógicas, Noto Sans, Xvfb 1280 × 800, escala 1, tema escuro. Cinco execuções locais, sem limite de aprovação por tempo. Repetir com o pacote estável antes de comparar versões.

| Medida | 1 | 2 | 3 | 4 | 5 | Mediana |
|---|---:|---:|---:|---:|---:|---:|
| Abertura (ms) | 3302 | 2910 | 3721 | 3267 | 2237 | 3267 |
| Atualização (ms) | 732 | 1127 | 1109 | 725 | 793 | 793 |
| Pico (KiB) | 310056 | 311168 | 310852 | 309100 | 309312 | 310056 |

## Conferência após o painel local

Mesmo ambiente e repositório sintético da referência preliminar, com o build Release local dos itens 26 a 28. A comparação com as capturas anteriores encontrou zero pixels diferentes em Histórico e Status e 67.840 no controle negativo.

| Medida | 1 | 2 | 3 | 4 | 5 | Mediana | Referência |
|---|---:|---:|---:|---:|---:|---:|---:|
| Abertura (ms) | 3152 | 2695 | 3521 | 3237 | 2755 | 3152 | 3267 |
| Atualização (ms) | 782 | 737 | 781 | 814 | 776 | 781 | 793 |
| Pico (KiB) | 309272 | 312488 | 313104 | 309760 | 309652 | 309760 | 310056 |

A variação entre execuções não permite atribuir ganho de desempenho ao painel. A medição acima cobre a abertura de um repositório grande. Para a lista de projetos, o teste `PanelTests.FiftyRepositoriesHandleSlowRemoteAndCancellationWithoutDuplicateFetch` cria 50 repositórios, simula um remoto que demora a responder e confere a atualização dos demais, a busca, o cancelamento e a ausência de consulta duplicada.

Em uma execução separada na tela virtual com 50 clones pequenos, a busca encontrou o projeto 49 pela branch. Com intervalo de um minuto, a referência do favorito recebeu um commit novo e o painel mostrou ↓ 1. A branch local e a referência do projeto de controle sem estrela permaneceram iguais. O pico acumulado do processo principal foi de 274.240 KiB após a busca e 285.532 KiB após o fetch.

## Revisão estável publicada 8

Pacote `ramo-2026.26-8` obtido do GitHub releases e conferido com o SHA256 publicado. Mesmo ambiente, repositório sintético e teste de Histórico e Status da referência local.

| Medida | 1 | 2 | 3 | 4 | 5 | Mediana |
|---|---:|---:|---:|---:|---:|---:|
| Abertura (ms) | 2860 | 3290 | 3371 | 2860 | 2870 | 2870 |
| Atualização (ms) | 799 | 781 | 743 | 784 | 764 | 781 |
| Pico (KiB) | 307672 | 309548 | 311272 | 309340 | 311768 | 309548 |
