# As gravações que a especificação cita

Dezesseis gravações de `fixtures/`. Doze foram copiadas em 2026-11-29, como estavam na versão 0.2.0 da
lib (a tag `v0.2.0`); as três de `AskUserQuestion` (`question-answered`, `question-typed` e
`question-declined`, gravadas com o Claude Code 2.1.337) foram copiadas em 2026-12-04, como saíram
do gravador; a `question-noted`, gravada com o 2.1.353, em 2026-12-22. As páginas da especificação, em `site/src/content/docs/spec/`, tiram delas os exemplos
e os números de linha que o texto cita ("o pedido da linha 20 é cancelado na linha 21").

Elas ficam aqui, sem mudar, porque a regravação semanal troca ids, contagens de tokens, o texto que
o modelo escreveu e a posição das linhas. Sem esta pasta, cada regravação quebrava os exemplos das
seis páginas, nos cinco idiomas.

`tools/test_site_spec.py` confere duas coisas:

- cada exemplo marcado com `<!-- fixture: <arquivo>:<linha> -->` é aquela linha do arquivo **desta
  pasta**, ou um recorte dela;
- a gravação de hoje, em `fixtures/<arquivo>`, ainda tem uma linha com a forma de cada exemplo: as
  mesmas chaves e o mesmo `type`, `subtype` ou `event`, com qualquer valor.

O segundo teste é o que avisa quando o `claude` muda: se ele falha num pull request de regravação,
a linha mudou de forma ou o cenário deixou de produzi-la. Aí as páginas e esta pasta mudam juntas,
com a gravação nova no lugar da antiga. Os números de linha citados só no texto, sem exemplo, não
têm teste.

Uma gravação só fica aqui enquanto alguma página a cita.
