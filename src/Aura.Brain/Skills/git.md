---
name: git
description: Git e controle de versão
quando: git, commit na branch, repositorio publico, commit*, branch*, merge*, rebase, repositorio*, pull request, stash, cherry*, push
tambem: controle de versao, github, gitlab, conflito de merge, versionar
---
- Primeira pergunta: já foi enviado (push)? Se não foi, dá para reescrever à vontade; se foi e outros usam, use git revert com o código do commit: ele desfaz com um commit novo e não mexe no histórico de ninguém. O que estraga o trabalho dos outros é git reset com push forçado.
- Levar commit para outra branch: vá até a certa (git switch), copie com git cherry-pick e o código dele, volte à errada e tire com git reset --hard HEAD~1. Antes do --hard, confira com git status que não há trabalho sem commit, pois ele apaga.
- Mudança ainda sem commit, na branch errada: não há commit para copiar. git switch com o nome da certa leva as mudanças junto; se ele recusar, git stash, troque e git stash pop. Aqui nunca reset --hard: perderia tudo.
- Só a mensagem do último commit está errada: git commit --amend -m "mensagem certa". Já enviado e ninguém baixou: depois, git push --force-with-lease. Se alguém baixou, deixe.
- Juntar os últimos commits em um só, sem ter enviado: git reset --soft HEAD~3 (o número é quantos são) e depois um git commit novo.
- Desfazer mantendo as mudanças: git reset --soft HEAD~1.
- Nome da branch errado: nela, git branch -m nome-certo. Já enviada: depois, git push -u origin nome-certo e git push origin --delete nome-errado. Os commits ficam.
- Perdeu um commit ou apagou a branch: ele continua guardado por semanas. git reflog mostra o código do commit, e git branch nome código recria a branch.
- Senha ou chave enviada a um repositório: apagar o arquivo não basta, porque ela fica no histórico e outros podem ter copiado. Primeiro troque ou revogue a senha no serviço em que ela vale; depois limpe o histórico e ponha o arquivo no .gitignore.
- Dê os comandos na ordem.
