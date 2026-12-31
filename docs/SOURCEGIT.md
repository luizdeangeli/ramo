# Integração com o SourceGit

O Ramo acompanha as tags estáveis do SourceGit. O repositório fonte é `sourcegit-scm/sourcegit`. A versão estável consultada em 31 de dezembro de 2026 apontava para `50d7101d`, ancestral de `main` no Ramo. O ensaio em clone descartável com `develop` em `1217021a` encontrou conflitos. A integração de código de desenvolvimento fica para uma mudança isolada.

## Diferenças que devem ser revisadas

- Marca, atalhos, barras e painel de repositórios. Veja a [especificação de layout](ESPECIFICACAO-LAYOUT.md).
- Distribuição Ubuntu e workflow próprio em `.github/workflows/ramo.yml`. A remoção do workflow de release upstream é intencional.
- Operações Git com prévia e tratamento de falha ou cancelamento, proteção de credenciais e histórico de recuperação. Os principais pontos estão nos modelos e comandos de sincronização, nos fluxos de branch e nas preferências.
- Contas de provedor, perfis de trabalho e consultas de revisão. Segredos ficam no chaveiro e o cliente verifica o destino das requisições.
- Agentes locais com leitura limitada e autorização do conteúdo nos fluxos novos. Português e inglês recebem os textos do Ramo.

## Ensaio de atualização

O workflow Acompanhar SourceGit gera um relatório semanal e pode ser executado manualmente. Mantém a comparação e o ensaio de merge restritos ao ambiente do workflow.

Em um clone descartável, busque a referência que pretende avaliar e rode `git merge-tree --write-tree HEAD FETCH_HEAD`. Em 31 de dezembro, o ensaio sobre o HEAD publicado de trabalho apontou conflitos no workflow de release, no fetch, nos modelos de remotos, no tratamento de worktrees e na classe `Repository`. O resultado descreve a base em Git. Refaça o ensaio na ponta do Ramo depois que as alterações locais estiverem commitadas.

Quando sair uma tag estável com mudanças, prepare uma branch de integração separada. Revise o comportamento dos dois lados em cada conflito, rode os testes, os dois pacotes e a matriz de instalação. Mantenha essas mudanças em um PR próprio para facilitar a comparação e a reversão.
