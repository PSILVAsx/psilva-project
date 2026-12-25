# 5. Armazenamento

Tudo em `%LOCALAPPDATA%\Aura`, só para o seu usuário do Windows. Apagar a pasta apaga tudo o que ela guardou.

| Arquivo | Conteúdo | Limite |
|---|---|---|
| `aura.db` | Expressões ensinadas e registro de ferramentas executadas | 5.000 linhas de registro |
| `config.json` | Preferências | |
| `aura.log` | Falhas técnicas | 1 MB, com uma cópia anterior |
| `modelos\` | Escuta e voz baixadas | cerca de 417 MB. Inclui `nomes.txt`, a lista dos seus programas usada como dica pela escuta |

- **Áudio nunca é gravado.** Os últimos segundos ficam só na memória e são sobrescritos.
- **O que você disse não é gravado**, exceto as expressões que você mandar aprender.
- Tabelas novas entram por migração numerada (`PRAGMA user_version`), sem perder dados.
- A memória pessoal (fase 4) usará o mesmo banco, com três regras: só guarda quando você pede ou autoriza, mostra o que sabe e apaga por voz.
