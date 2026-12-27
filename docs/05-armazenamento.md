# 5. Armazenamento

Tudo fica em uma pasta só. Apagá-la apaga tudo o que ela guardou.

| Onde está o `Aura.exe` | Onde ficam os dados |
|---|---|
| No disco do Windows | `%LOCALAPPDATA%\Aura` |
| Em outro disco fixo, como `D:\aura` | `D:\aura\dados`: escuta, voz, cérebro, memórias e registro |

Se já houver dados no disco do Windows, ela pergunta antes de mover, confere a cópia e só então apaga a origem. A escolha vale também para as próximas versões. Se a pasta tiver sido criada por um administrador, ela pede ao Windows para liberar só essa pasta, só para o seu usuário. Se o disco escolhido não estiver ligado, ela avisa e não abre vazia. No disco do Windows continuam só coisas dele: o atalho, a opção de iniciar junto, o endereço dessa pasta, as chaves no cofre e arquivos temporários.

| Arquivo | Conteúdo | Limite |
|---|---|---|
| `aura.db` | Expressões ensinadas, memória, projetos e registro de ferramentas executadas | 3.000 anotações e 5.000 linhas de registro |
| `cerebro\` | Cérebro local, se você baixar | 5,8 GB |
| `config.json` | Preferências | |
| `aura.log` | Falhas técnicas | 1 MB, com uma cópia anterior |
| `modelos\` | Escuta e voz baixadas | cerca de 417 MB. Inclui `nomes.txt`, a lista dos seus programas usada como dica pela escuta |

- **Áudio nunca é gravado.** Os últimos segundos ficam só na memória e são sobrescritos.
- **O que você disse não é gravado**, exceto as expressões que você mandar aprender e o que você mandar ou autorizar guardar.
- Tabelas novas entram por migração numerada (`PRAGMA user_version`), sem perder dados.
- A memória pessoal usa o mesmo banco: só guarda quando você pede ou autoriza, mostra o que sabe e apaga por voz ([13](13-memoria.md)).
