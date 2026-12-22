# fixtures

As gravações do `claude -p` e o resultado esperado de cada uma. É por elas que toda lib deste
repositório, em qualquer linguagem, prova que fala o protocolo: lê a gravação e produz o resultado
esperado.

## Estado

A pasta tem 58 gravações: 29 cenários, dois arquivos cada. Vinte e um cenários foram gravados pelo
`tools/gravar.py` do [Claude Visual Chat](https://github.com/carlosdealmeida/claude-visual-chat) e
copiados de lá, byte a byte, do commit `16809aa`, em 2026-11-22. Quatro (`bash-ansi`, `advisor`,
`workflow` e `stop-task`) vieram do mesmo repositório em 2026-11-27, do commit `c67e42b`, gravados
com o Claude Code 2.1.330. Três (`question-answered`, `question-typed` e `question-declined`, da
ferramenta `AskUserQuestion`) foram gravados aqui em 2026-12-04, com o Claude Code 2.1.337, e o
`question-noted`, da mesma ferramenta, em 2026-12-22, com o 2.1.353. Cada gravação tem ao lado o
seu resultado esperado (`.expected.json`), 58 arquivos gerados pela lib .NET.

Os cenários: `edit`, `bash`, `subagent`, `error`, `denied`, `interrupted`, `mode-and-model`,
`image`, `commands`, `effort`, `plan`, `plan-auto`, `plan-feedback`, `queued`, `hook-blocked`,
`queued-compact`, `error-long`, `error-wrapped`, `denied-long`, `hook-ask`, `seguranca`,
`bash-ansi`, `advisor`, `workflow`, `stop-task`, `question-answered`, `question-typed`,
`question-declined` e `question-noted`.

Os quatro últimos respondem a um pedido de `AskUserQuestion`:

- `question-answered`: duas perguntas (uma de escolha única, com prévias, e uma de escolha
  múltipla), respondidas com `{"responder": {...}}`. O resultado começa por
  `Your questions have been answered:`.
- `question-typed`: uma pergunta, respondida com um texto livre. O resultado começa por
  `The user answered:`.
- `question-declined`: uma pergunta, recusada com `deny`. O `claude` grava a recusa como um
  `tool_result` de erro com este texto exato: `The user doesn't want to proceed with this tool
  use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to
  the file). STOP what you are doing and wait for the user to tell you how to proceed.`
- `question-noted`: duas perguntas respondidas, com uma nota ao lado da primeira resposta, e a nota
  tem aspas. É a única gravação em que `tool_result_meta` traz `parts` (e o arquivo da sessão,
  `toolResultParts`): de que o texto do resultado é feito, pedaço por pedaço.

Em 2026-11-27 a gravação `subagent` foi higienizada de novo (`--re-higienizar`): ela tinha a pasta
de projeto que o Claude Code 2.1.330 passou a criar sob `Temp\claude` com 16 dígitos hexadecimais
tirados da pasta de quem gravou. O gravador agora troca esse nome pelo da pasta de `demo`, e o
teste de privacidade o procura.

## O que entra aqui

Dois arquivos por cenário:

- `<cenário>.stream.ndjson`: a saída do `claude -p --output-format stream-json`, uma linha JSON por
  evento;
- `<cenário>.transcript.jsonl`: o arquivo da mesma sessão que o Claude Code grava em disco.

E, para cada um deles, o resultado esperado em JSON neutro: a lista de eventos, sem nada que seja
de uma linguagem só.

- `<cenário>.stream.expected.json`: os eventos que saem do `.stream.ndjson`;
- `<cenário>.transcript.expected.json`: os eventos que saem do `.transcript.jsonl`.

## O formato do resultado esperado (versão 1)

```json
{
  "format": 1,
  "events": [
    {"line":1,"event":"session_started","fields":{"session_id":"…","model":"…","working_directory":"C:\\demo\\app","permission_mode":"default","claude_version":"…","terminal_commands":[],"fast_mode_state":null,"ultrathink_available":null}}
  ]
}
```

Um evento por linha do arquivo, para uma mudança aparecer como uma linha no diff.

**Os nomes são os dos arquivos.** Os nomes de evento e de campo deste formato são os que aparecem
nos 58 arquivos esperados, e são eles a referência, não os nomes do stream. Alguns diferem do que
o `claude` escreve: `working_directory` é o `cwd` da linha `system/init`, e `claude_version` é o
`claude_code_version`. Uma lib em outra linguagem copia os nomes daqui.

- **Como ler a gravação:** uma linha do arquivo é uma linha do stream. As linhas são separadas por
  `\n`; um `\n` no fim é ignorado, e uma linha em branco não conta. O `.stream.ndjson` é lido com
  **um leitor por arquivo, que guarda estado entre as linhas** (o `message_id` do último
  `message_start` de cada conversa, para os deltas que vêm depois). O `.transcript.jsonl` é lido
  linha a linha, sem estado.
- **`line`:** o número da linha na gravação, contando do 1 e sem contar as linhas em branco. Uma
  linha pode dar nenhum, um ou mais eventos; a ordem dos eventos de uma linha importa.
- **`event`:** o nome do evento, em `snake_case`.
- **`fields`:** os dados do evento. O conjunto de chaves é fixo para cada evento: uma chave a mais
  ou a menos é uma diferença. Um campo sem valor aparece como `null`; ele não some.
- **Texto, número e booleano** vão como são. Um enum vai pelo nome em `snake_case` (`input_json`).
- **Duração:** em milissegundos inteiros.
- **Data:** em ISO 8601, em UTC, com exatamente três casas de milissegundo e `Z`
  (`2026-11-22T13:30:05.250Z`). O que passa do milissegundo é cortado, não arredondado.
- **JSON do `claude`:** um valor que o `claude` mandou e a lib só repassa vai como veio, com os
  nomes de chave dele e sem conversão. São eles: o `input` de um bloco `tool_use` e de um
  `permission_requested`, as `suggestions` de um `permission_requested`, o `tool_use_result` de um
  `user_block` e o `response` de um `control_acknowledged`.
- **Lista:** um array, na ordem em que os itens vieram. **Objeto aninhado:** segue a mesma regra
  dos campos.
- **Bloco de conteúdo:** um objeto com `"kind"` (`text`, `thinking`, `tool_use`, `tool_result`,
  `image`, `advisor_use` ou `advisor_result`) e os campos dele.
- **Imagem:** o `data` não vai inteiro. Vira `{"length": <caracteres do base64>, "sha256": "<hex
  minúsculo dos bytes UTF-8 do texto base64>"}`.

**A comparação é estrutural.** A ordem das chaves de um objeto não importa; a ordem dos itens de
um array importa. Dois números são iguais quando diferem em no máximo `1e-9`, em valor absoluto,
inclusive dentro do JSON repassado do `claude`; por isso `1` e `1.0` são iguais. A tolerância
existe para duas implementações que escrevem o mesmo número com casas diferentes.

**A tabela de todos os eventos e campos** está na página
[Eventos](https://carlosdealmeida.github.io/claude-cli-protocol/spec/eventos/) do site, com os nove
eventos que nenhuma gravação exercita (lista abaixo) numa seção à parte. O teste
`tools/test_site_spec.py` confere a tabela contra os arquivos esperados.

### De onde vêm e o que provam

Os 58 arquivos foram escritos pela própria lib .NET. Por isso, passar neles prova duas coisas e
só essas: que as duas builds da lib (`net6.0` e `netstandard2.0`) dão o mesmo resultado, e que uma
mudança de comportamento aparece como diferença. Não prova, sozinho, que cada campo está certo.
Três cenários (`edit`, `denied` e `mode-and-model`) foram conferidos por fora, com um script que
lê a gravação crua: o início da sessão, cada pedido de permissão com o `input` inteiro e cada fim
de turno com os tokens somados. Os outros estão como foram gerados.

As gravações exercitam 28 dos 37 tipos de evento que os leitores produzem (um 38º,
`control_replied`, é da sessão e não sai de um leitor). Não aparecem em nenhuma:
`hook_started`, `hook_finished`, `command_lifecycle`, `per_turn_effort_changed`,
`usage_limits_reported`, `account_reported`, `remote_control_changed`, `model_refusal_fallback`
e `peer_message_hold`. Esses só têm os testes de unidade.

Para regenerar depois de uma mudança de propósito, rode os testes de conformidade com a variável
`CCP_UPDATE_EXPECTED=1` (eles falham dizendo que escreveram os arquivos), leia o diff e rode de
novo sem a variável:

```bash
CCP_UPDATE_EXPECTED=1 dotnet test libs/dotnet -c Release --framework net6.0 --filter "FullyQualifiedName~ConformanceTests"
```

## Privacidade

Uma gravação é uma sessão de verdade. Nenhuma entra aqui com dado pessoal de quem gravou: nome de
usuário, pastas, e-mail ou credencial. O gravador troca a pasta, a home e o nome do usuário pelos de
`demo` e deixa, na linha `system/init` e nas respostas de controle, só os campos conhecidos. O teste
de privacidade (`FixturePrivacyTests`, em `libs/dotnet/tests/`) confere cada arquivo: procura uma
pasta de usuário que não seja a de `demo`, uma pasta de projeto com nome em hash (a que o Claude
Code cria sob `claude`, na pasta temporária), o que pareça uma credencial (chave da Anthropic, token
do GitHub) e um endereço de e-mail. Nenhum dos dois entende o texto da conversa: leia a gravação
antes de mandar.

Para o teste procurar também as suas próprias palavras (seu usuário, sua empresa, suas pastas),
escreva uma por linha em `libs/dotnet/tests/private-words.txt`. O git ignora esse arquivo.

## Gravar

O gravador é o `tools/gravar.py`, com o roteiro de cada cenário em `tools/cenarios.json`. Veio do
Claude Visual Chat (commit `16809aa`); aqui mudaram a pasta de saída padrão e a pasta de cada
gravação, que é sempre o caminho longo, sem nome curto do Windows (`RUNNER~1`).

```bash
python -I tools/gravar.py edit        # um cenário
python -I tools/gravar.py --todos     # todos
python -I tools/test_gravar.py        # os testes do higienizador (não sobem o claude)
```

Ele sobe o `claude` de verdade (o do PATH, ou o de `--claude <caminho>`) numa pasta temporária,
manda as mensagens do roteiro, responde aos pedidos de permissão como o roteiro diz e grava os dois
arquivos do cenário em `fixtures/`, já higienizados: a pasta, a home e o nome do usuário viram os
de `demo`, e a linha `system/init` fica só com os campos conhecidos. **Gravar usa a conta do
`claude` da máquina**, com o plano ou a API key dela.

Depois de gravar, escreva de novo o resultado esperado (o comando com `CCP_UPDATE_EXPECTED=1`,
acima), leia o diff das gravações e dos esperados e rode os testes.

O roteiro tem 30 cenários, e 29 têm gravação. O `subagent-permission` está no roteiro e nunca foi
gravado.

Um cenário também pode definir, no roteiro:

- `modelo_cli`: o modelo com que roda (`haiku` quando ausente);
- `argumentos`: argumentos postos no fim da linha de comando do `claude`. O cenário `advisor` passa
  `["--advisor", "opus", "--max-turns", "3"]` e custa cerca de 20 centavos de dólar, porque o
  advisor roda no opus;
- `ambiente`: variáveis de ambiente só daquele `claude`;
- o passo `{"parar_tarefa_apos_s": N}`: espera até 60 s pela primeira tarefa listada em
  `system/background_tasks_changed`, deixa-a rodar N segundos e a para com o pedido `stop_task`
  (id `stop-<passo>`).

Numa resposta a perguntas, `{"responder": {...}, "notas": {"<pergunta>": "<nota>"}}` põe uma nota ao
lado da resposta, como o CLI manda (`annotations`). A espera `pergunta_com_nota` pede a nota no texto
do resultado e as partes dele.

O gravador tira a linha `system/ui_panes`, que traz o nome dos plugins de quem gravou, e o teste de
privacidade a proíbe.

A espera `resultado_imagem:<ferramenta>` pede um resultado dessa ferramenta que traga uma imagem (é a
do cenário `image`).

Três esperas conferem essas gravações: `advisor` (um bloco `server_tool_use` de nome `advisor` e um
bloco `advisor_tool_result`), `tarefa:<task_type>` (uma tarefa em segundo plano desse tipo, como
`local_workflow`, e depois dela uma lista de tarefas vazia) e `tarefa_parada` (uma resposta de
sucesso a um pedido `stop-` e um `task_notification` com status `stopped`).

Desde a versão 0.12.0 do Claude Visual Chat, este é o único gravador: o de lá saiu. Um cenário novo
é gravado aqui, e os dois arquivos dele são copiados para o `tests/fixtures` de lá.

## Regravação semanal

O workflow `.github/workflows/fixtures.yml` roda toda segunda-feira, em dois jobs. O primeiro grava,
com o `claude` mais novo, os cenários que já têm gravação, escreve os resultados esperados de novo e
roda os testes de conformidade e de privacidade sobre os arquivos novos; ele não tem permissão de
escrita no repositório. O segundo abre um pull request com as gravações e os esperados juntos, e não
roda o `claude`. Os ids de sessão e de mensagem mudam a cada gravação, então há um pull request por
semana. Os esperados são escritos pela própria lib, e por isso o teste de conformidade só diz que os
arquivos estão inteiros: quem lê o pull request é que vê se um evento sumiu. Assim uma mudança do
CLI aparece aqui antes de aparecer em uso.

**Ele rodou até o fim pela primeira vez em 2026-11-25**, depois de três rodadas que acharam
problemas no gravador: a pasta temporária do runner tem um nome curto do Windows (`RUNNER~1`), que o
`claude` trata como caminho suspeito e que escapava das trocas da home; e um endereço de e-mail
apareceu uma vez na gravação do `queued-compact`, provavelmente num texto do modelo (a causa não foi
confirmada; o teste de privacidade agora diz em que linha e em que campo achou, sem mostrar o
valor). As gravações daquela rodada entraram, menos as do `image`: nelas o modelo respondeu sem
abrir a imagem com o `Read`, e a gravação anterior é a única com um resultado de ferramenta que traz
uma imagem. Hoje 20 cenários são do `claude` 2.1.331, o `image` é do 2.1.332 e os quatro que vieram
do Claude Visual Chat (`bash-ansi`, `advisor`, `workflow` e `stop-task`) são do 2.1.330.

**Na regravação de 2026-11-30 o `image` perdeu de novo o resultado com a imagem** (o modelo `haiku`
passou a ser o 5.5, que responde só pelo anexo). Desde 2026-12-03 a mensagem do cenário pede a
leitura do arquivo, e a espera `resultado_imagem:Read` recusa a gravação em que o modelo não o abre.

**A regravação de 2026-11-28 mostrou que os exemplos da especificação no site quebravam a cada
rodada:** eles eram linhas das gravações, apontadas pelo número da linha, e uma gravação nova troca
ids, contagens e posições. Desde então as gravações que as páginas citam ficam copiadas em
`site/spec-fixtures/`, que a regravação não toca. `tools/test_site_spec.py` confere os exemplos
contra essa cópia e confere que a gravação nova ainda tem uma linha com a forma de cada exemplo: se
esse segundo teste falha num pull request de regravação, o `claude` mudou a linha ou o cenário
deixou de produzi-la.
