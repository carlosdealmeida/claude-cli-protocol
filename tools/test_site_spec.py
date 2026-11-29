"""The pages of the specification (site/src/content/docs/spec/) against the recordings.

Usage, from the root of the repository: python -I tools/test_site_spec.py -v

- A JSON block preceded by <!-- fixture: <file>:<line> --> is that line of site/spec-fixtures/<file>, or a cut of
  it: every key of the example is in the line with the same value; a string that ends in "…" is a prefix; a list
  may stop early, and a last item "…" says that more follow. site/spec-fixtures/ holds the recordings the pages
  quote, as they were when the pages were written: the weekly re-recording changes ids, counts and line numbers,
  and it does not touch that folder.
- fixtures/<file>, the recording of today, still has a line with the shape of each example: the same keys, and the
  same "type", "subtype" and "event". The values are free.
- A JSON block preceded by <!-- stdin --> is a line for the claude's stdin: it must parse, and it must be a single
  line.
- The tables of the page of events have, for each event the expected results give, exactly the fields they give;
  an event that no expected result gives is listed under the section of the events no recording exercises.

Standard library only.
"""
import glob
import json
import os
import re
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DOCS = os.path.join(ROOT, "site", "src", "content", "docs")
SPEC = os.path.join(DOCS, "spec")
# the heading of the section of the unrecorded events, per locale folder ("" is Portuguese, at the root)
UNRECORDED_SECTIONS = {
    "": "## Os que nenhuma gravação exercita",
    "en": "## The ones no recording exercises",
    "es": "## Los que ninguna grabación ejercita",
    "zh-cn": "## 没有任何录制覆盖的事件",
    "zh-tw": "## 沒有任何錄製涵蓋的事件",
}
SLUGS = ("protocolo", "comandos", "controle", "transporte", "eventos", "fixtures")
FIXTURES = os.path.join(ROOT, "fixtures")
# the recordings the pages quote, kept as they were: an example and a line number of the text stay true
KEPT = os.path.join(ROOT, "site", "spec-fixtures")
ELLIPSIS = "…"
# the keys that say what a line is: an example and a line of today agree on them
DISCRIMINATORS = ("type", "subtype", "event")
SESSION_EVENTS = {"control_replied"}
# the kinds of event the two readers produce, recorded or not
KINDS = 37

BLOCK = re.compile(r"<!--\s*(fixture:\s*(?P<file>[^:\s]+):(?P<line>\d+)|stdin)\s*-->\s*\n```json\n(?P<body>.*?)\n```",
                   re.DOTALL)
ROW = re.compile(r"^\|\s*`(?P<event>[a-z_]+)`\s*\|[^|]*\|\s*(?P<fields>[^|]*)\|\s*$")


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def kept_line(name, number):
    lines = [line for line in read(os.path.join(KEPT, name)).split("\n") if line.strip()]
    if name.endswith(".expected.json"):
        # the file is one JSON document; its line N is one event, with the comma that separates it
        lines = read(os.path.join(KEPT, name)).split("\n")
        return json.loads(lines[number - 1].strip().rstrip(","))
    return json.loads(lines[number - 1])


def lines_of_today(name):
    """Every line of fixtures/<name>, read; of an expected result, every event."""
    text = read(os.path.join(FIXTURES, name))
    if name.endswith(".expected.json"):
        return json.loads(text)["events"]
    return [json.loads(line) for line in text.split("\n") if line.strip()]


def shape_difference(example, actual, path="$"):
    """None when the actual value has the shape of the example; else where it differs. The shape is the keys, a
    container where the example has one, and the same string under a key that says what the line is. An item of a
    list of the example may be any item of the actual list."""
    if isinstance(example, dict):
        if not isinstance(actual, dict):
            return path
        for key, value in example.items():
            if key not in actual:
                return path + "." + key + " (missing)"
            if key in DISCRIMINATORS and isinstance(value, str) and not value.endswith(ELLIPSIS):
                if actual[key] != value:
                    return path + "." + key
                continue
            found = shape_difference(value, actual[key], path + "." + key)
            if found:
                return found
        return None
    if isinstance(example, list):
        if not isinstance(actual, list):
            return path
        for i, value in enumerate(example):
            if isinstance(value, (dict, list)) and all(shape_difference(value, other) for other in actual):
                return "%s[%d]" % (path, i)
        return None
    # a value that is no container may be null on one side and a text or a number on the other
    return path if isinstance(actual, (dict, list)) and example is not None else None


def difference(example, actual, path="$"):
    """None when the example is a cut of the actual value; else where it differs."""
    if isinstance(example, str) and example.endswith(ELLIPSIS) and isinstance(actual, str):
        return None if actual.startswith(example[:-1]) else path
    if isinstance(example, dict):
        if not isinstance(actual, dict):
            return path
        for key, value in example.items():
            if key not in actual:
                return path + "." + key + " (missing)"
            found = difference(value, actual[key], path + "." + key)
            if found:
                return found
        return None
    if isinstance(example, list):
        if not isinstance(actual, list):
            return path
        items = example[:-1] if example and example[-1] == ELLIPSIS else example
        if len(items) > len(actual) or (items is example and len(items) != len(actual)):
            return path + " (length)"
        for i, value in enumerate(items):
            found = difference(value, actual[i], "%s[%d]" % (path, i))
            if found:
                return found
        return None
    if isinstance(example, (int, float)) and not isinstance(example, bool) and isinstance(actual, (int, float)):
        return None if abs(example - actual) <= 1e-9 else path
    return None if example == actual else path


def spec_folder(locale):
    return os.path.join(DOCS, locale, "spec") if locale else SPEC


def pages():
    found = []
    for locale in UNRECORDED_SECTIONS:
        found += sorted(glob.glob(os.path.join(spec_folder(locale), "*.md")))
    return found


def expected_events():
    events = {}
    for name in glob.glob(os.path.join(FIXTURES, "*.expected.json")):
        for e in json.loads(read(name))["events"]:
            events.setdefault(e["event"], set()).update(e["fields"].keys())
    return events


class SpecPages(unittest.TestCase):
    def test_the_six_pages_exist_in_every_locale(self):
        for locale in UNRECORDED_SECTIONS:
            for slug in SLUGS:
                self.assertTrue(os.path.exists(os.path.join(spec_folder(locale), slug + ".md")), (locale, slug))

    def test_a_translation_has_the_same_marked_blocks_as_the_portuguese(self):
        for slug in SLUGS:
            source = BLOCK.findall(read(os.path.join(SPEC, slug + ".md")))
            for locale in UNRECORDED_SECTIONS:
                if locale:
                    self.assertEqual(source, BLOCK.findall(read(os.path.join(spec_folder(locale), slug + ".md"))),
                                     (locale, slug))

    def test_every_marked_block_is_what_it_says(self):
        count = 0
        for page in pages():
            for match in BLOCK.finditer(read(page)):
                count += 1
                where = "%s: %s" % (os.path.relpath(page, DOCS), match.group(0).split("\n")[0])
                body = match.group("body")
                example = json.loads(body)
                if match.group("file") is None:
                    self.assertEqual(1, len(body.strip().split("\n")), where + ": a stdin line is one line")
                    continue
                actual = kept_line(match.group("file"), int(match.group("line")))
                self.assertIsNone(difference(example, actual), where)
        self.assertGreater(count, 20)

    def test_the_recordings_of_today_still_have_a_line_like_each_example(self):
        # the translations have the same blocks as the Portuguese pages, which another test checks
        count = 0
        for slug in SLUGS:
            for match in BLOCK.finditer(read(os.path.join(SPEC, slug + ".md"))):
                if match.group("file") is None:
                    continue
                count += 1
                name = match.group("file")
                where = "spec/%s.md: %s" % (slug, match.group(0).split("\n")[0])
                self.assertTrue(os.path.exists(os.path.join(FIXTURES, name)), where + ": fixtures/%s is gone" % name)
                example = json.loads(match.group("body"))
                self.assertTrue(any(shape_difference(example, line) is None for line in lines_of_today(name)),
                                where + ": no line of fixtures/%s has this shape any more" % name)
        self.assertGreater(count, 15)

    def test_a_kept_recording_is_one_the_pages_quote(self):
        text = "\n".join(read(os.path.join(SPEC, slug + ".md")) for slug in SLUGS)
        kept = [name for name in os.listdir(KEPT) if name != "README.md"]
        self.assertTrue(kept, "site/spec-fixtures/ is empty")
        for name in kept:
            scenario = name.split(".")[0]
            self.assertTrue(name in text or "`%s`" % scenario in text, name + " is quoted by no page")

    def test_the_shape_of_an_example_is_its_keys_and_what_the_line_is(self):
        example = {"type": "assistant", "message": {"id": "msg_1", "content": [{"type": "tool_use", "name": "Read"}]}}
        same = {"type": "assistant", "message": {"id": "msg_2", "stop_reason": None, "content": [
            {"type": "text", "text": "a"}, {"type": "tool_use", "name": "Edit", "input": {}}]}}
        self.assertIsNone(shape_difference(example, same))
        other_kind = dict(same, type="user")
        self.assertEqual("$.type", shape_difference(example, other_kind))
        no_tool = {"type": "assistant", "message": {"id": "msg_3", "content": [{"type": "text", "text": "a"}]}}
        self.assertEqual("$.message.content[0]", shape_difference(example, no_tool))
        no_key = {"type": "assistant", "message": {"content": []}}
        self.assertEqual("$.message.id (missing)", shape_difference(example, no_key))
        self.assertIsNone(shape_difference({"a": "…", "b": None, "c": ["x", "…"]}, {"a": 1, "b": {"k": 1}, "c": []}))
        self.assertEqual("$.a", shape_difference({"a": 1}, {"a": {"k": 1}}))

    def test_every_json_block_parses(self):
        for page in pages():
            for body in re.findall(r"```json\n(.*?)\n```", read(page), re.DOTALL):
                json.loads(body)

    def test_the_tables_of_events_give_the_fields_of_the_expected_results(self):
        for locale, section in UNRECORDED_SECTIONS.items():
            with self.subTest(locale=locale or "pt-BR"):
                self.check_events(read(os.path.join(spec_folder(locale), "eventos.md")), section)

    def check_events(self, text, section):
        before, _, rest = text.partition(section)
        self.assertTrue(rest, "the page has no section of the unrecorded events")
        unrecorded_part, heading, after = rest.partition("\n## ")
        recorded_part = before + heading + after
        expected = expected_events()

        def rows(part):
            found = {}
            for line in part.split("\n"):
                m = ROW.match(line)
                if m:
                    fields = set(re.findall(r"`([a-z_]+)`", m.group("fields")))
                    found[m.group("event")] = fields
            return found

        recorded, unrecorded = rows(recorded_part), rows(unrecorded_part)
        for event, fields in expected.items():
            self.assertIn(event, recorded, event + " is not in the tables")
            self.assertEqual(fields, recorded[event], event)
        for event in recorded:
            if event in expected:
                continue
            # a row of the tables of content blocks is not an event
            if event in ("text", "thinking", "tool_use", "tool_result", "image", "advisor_use", "advisor_result"):
                continue
            self.assertIn(event, SESSION_EVENTS | set(unrecorded), event + " is listed as recorded")
        for event in unrecorded:
            self.assertNotIn(event, expected, event + " is recorded: move it up")
        self.assertEqual(KINDS, len(expected) + len(unrecorded), "the readers produce %d kinds of event" % KINDS)

    def test_the_fixtures_page_tells_how_many_kinds_of_event_the_recordings_exercise(self):
        pair = {str(len(expected_events())), str(KINDS)}
        for locale in UNRECORDED_SECTIONS:
            lines = read(os.path.join(spec_folder(locale), "fixtures.md")).split("\n")
            self.assertTrue(any(pair <= set(re.findall(r"\d+", line)) for line in lines),
                            "%s: no line says %s" % (locale or "pt-BR", " of ".join(sorted(pair))))

    def test_the_overview_tells_how_many_recordings_there_are(self):
        recordings = len(glob.glob(os.path.join(FIXTURES, "*.ndjson"))) + len(glob.glob(os.path.join(FIXTURES, "*.jsonl")))
        for locale in UNRECORDED_SECTIONS:
            text = read(os.path.join(DOCS, locale, "overview.md"))
            self.assertRegex(text, r"(?<!\d)%d(?!\d)" % recordings, locale or "pt-BR")


if __name__ == "__main__":
    unittest.main()
