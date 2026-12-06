"""Translation workflow tools for the Field of Glory II: Medieval Japanese patch.

The repository never contains the game's English text. English is read from YOUR OWN installation into
work/ (git-ignored); the repository keeps only Japanese text plus a hash of the English source.

  python tools/fog2jp.py extract <game_dir>    read every TEXTn.TXT -> work/source.json, work/strings.json
  python tools/fog2jp.py batches [--max N]     split untranslated strings -> work/batches/bNNN.json (+ .txt)
  python tools/fog2jp.py ingest                translators' work/out/bNNN.tsv -> work/out/bNNN.json (checked)
  python tools/fog2jp.py progress [--batch B]  lines still missing per batch (read-only)
  python tools/fog2jp.py glossary              work/glossary.tsv: English terms with their Japanese (local only)
  python tools/fog2jp.py build                 work/out/*.json (+ existing data) -> translation/ja/**.json
  python tools/fog2jp.py validate              check placeholders/quotes in translation/ja against work/source.json
  python tools/fog2jp.py stats                 coverage and character-set size
  python tools/fog2jp.py review <out.tsv>      English/Japanese side by side for proofreading (stays local)

The parsing rule and the hash are shared with the C# patcher (TextFileFormat.cs) and must stay identical.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import unicodedata
from collections import OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WORK = ROOT / "work"
DATA = ROOT / "translation" / "ja"
# translations for one file+key that differ from the usual translation of the same English text
# (e.g. "French" is フランス as a side name but フランス語 in the language list); never used as memory
OVERRIDES = ROOT / "translation" / "overrides.json"
# hashes of English texts deliberately left in English (product names such as DLC titles); a translator marks
# one by writing "=" as its translation. Only hashes are stored, never the English text.
KEEP_ENGLISH = ROOT / "translation" / "keep-english.json"
PATCH_FOLDER = "FoG2MedievalJP_Patch"
BASE_NAME = re.compile(r"^text[0-9]{1,2}\.txt$", re.IGNORECASE)
# engine markup that must survive translation: printf-style numbers, image tags, ~ (line break).
# Other <...> texts in the game (e.g. "<None>") are ordinary words and may be translated.
PLACEHOLDER = re.compile(r"%[-+0-9.]*[dsiuxf]|<\s*img\s*=[^<>]*>|~", re.IGNORECASE)
# name-only tables (generals, towns, fortresses): kept in English and never filled from the translation memory,
# because the same spelling means something else elsewhere (general "Jan" vs. the month "Jan").
# Keep in sync with TranslationSet.IsNameTable in the C# code.
NAME_TABLES = re.compile(r"^Data/Text/text[678]\.txt$", re.IGNORECASE)
AREA_ORDER = ("Data", "Campaigns", "Multiplayer", "TOOLS")
# whitespace exactly as .NET's char.IsWhiteSpace (str.isspace/strip also take U+001C..U+001F, which C# does not)
WS = "".join(map(chr, [9, 10, 11, 12, 13, 32, 0x85, 0xA0, 0x1680, *range(0x2000, 0x200B), 0x2028, 0x2029, 0x202F, 0x205F, 0x3000]))
# characters a translation must not contain besides line breaks: they show as boxes or nothing in the game
INVISIBLE = set(map(chr, [0xAD, 0x200B, 0x200C, 0x200D, 0x200E, 0x200F, 0x2060, *range(0x202A, 0x202F), *range(0x2066, 0x206A), 0xFEFF]))
JAPANESE = re.compile(r"[\u3040-\u30ff\u3400-\u9fff\uff01-\uff5e]")


# ----------------------------------------------------------------------------- format (mirror of TextFileFormat.cs)
def decode(data: bytes) -> str:
    if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return data.decode("utf-16")
    if data[:3] == b"\xef\xbb\xbf":
        return data[3:].decode("utf-8")
    sample = data[:4096]
    if sample and sum(1 for b in sample[1::2] if b == 0) > len(sample) // 4:
        return data.decode("utf-16-le")
    return data.decode("latin-1")


def split_lines(text: str) -> list[str]:
    lines = re.split(r"\r\n|\r|\n", text)
    if lines and lines[-1] == "":
        lines.pop()
    return lines


def _comment_quote(rest: str, start: int) -> int:
    i = rest.find('"', start)
    while i >= 0:
        j = i + 1
        while j < len(rest) and rest[j] in WS:
            j += 1
        if j < len(rest) and rest[j] == ",":
            j += 1
        while j < len(rest) and rest[j] in WS:
            j += 1
        if rest.startswith("//", j):
            return i
        i = rest.find('"', i + 1)
    return -1


def parse_line(line: str):
    s = line.strip(WS)
    if not s or s.startswith("//"):
        return None
    comma = s.find(",")
    if comma <= 0:
        return None
    key = s[:comma].strip(WS)
    if not key or any(c in WS or c == '"' for c in key):
        return None
    rest = s[comma + 1:]
    op = rest.find('"')
    if op < 0:
        return None
    end = _comment_quote(rest, op + 1)
    if end < 0:
        end = rest.rfind('"')
        if end <= op:
            end = len(rest)
    return key, rest[op + 1:end]


def text_hash(value: str) -> str:
    return hashlib.sha256(value.encode("utf-8")).hexdigest()[:16]


def iter_base_files(game: Path):
    for p in sorted(game.rglob("*")):
        if p.is_file() and BASE_NAME.match(p.name) and PATCH_FOLDER not in p.parts:
            yield p.relative_to(game).as_posix(), p


def translation_path(source_rel: str) -> Path:
    return DATA / (source_rel.rsplit(".", 1)[0] + ".json")


# ----------------------------------------------------------------------------- helpers
def load_json(path: Path, default=None):
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else default


def save_json(path: Path, obj) -> None:
    write_text_atomic(path, json.dumps(obj, ensure_ascii=False, indent=2) + "\n")


def write_text_atomic(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    tmp.write_text(text, encoding="utf-8", newline="\n")
    os.replace(tmp, path)


def load_source() -> dict:
    src = load_json(WORK / "source.json")
    if src is None:
        sys.exit("work/source.json not found - run: python tools/fog2jp.py extract <game_dir>")
    return src


def existing_memory() -> dict[str, str]:
    """hash -> Japanese from the committed translation files."""
    tm: dict[str, str] = {}
    for p in DATA.rglob("*.json"):
        if p.name.startswith("_"):
            continue
        for e in load_json(p)["entries"].values():
            if e.get("ja") and not e.get("ctx"):
                tm.setdefault(e["h"], e["ja"])
    return tm


def keep_english() -> set[str]:
    return set(load_json(KEEP_ENGLISH, []))


def work_memory() -> dict[str, str]:
    """hash -> Japanese from work/out/*.json (new translations not yet built)."""
    tm: dict[str, str] = {}
    for p in sorted((WORK / "out").glob("*.json")):
        for h, ja in load_json(p).items():
            if isinstance(ja, str) and ja.strip():
                tm[h] = ja
    return tm


def placeholders(s: str) -> list[str]:
    return [re.sub(r"\s+", "", m) for m in PLACEHOLDER.findall(s)]


def check(en: str, ja: str) -> list[str]:
    problems = []
    if '"' in ja:
        problems.append('contains ASCII double quote (use 「」)')
    if "\n" in ja or "\r" in ja:
        problems.append("contains a line break (use ~)")
    odd = sorted({f"U+{ord(c):04X}" for c in ja if c not in (chr(10), chr(13)) and (unicodedata.category(c) == "Cc" or c in INVISIBLE)})
    if odd:
        problems.append(f"contains control or invisible characters ({' '.join(odd)})")
    pe, pj = placeholders(en), placeholders(ja)
    if sorted(pe) != sorted(pj):
        problems.append(f"placeholders differ: {pe} vs {pj}")
    elif [p for p in pe if p.startswith("%")] != [p for p in pj if p.startswith("%")]:
        # the game fills %d/%s in order: a swap shows wrong numbers or crashes (%s given a number)
        problems.append(f"printf placeholders in a different order: {pe} vs {pj}")
    if not ja.strip():
        problems.append("empty")
    return problems


# ----------------------------------------------------------------------------- commands
def cmd_extract(args) -> None:
    game = Path(args.game_dir)
    if not (game / "Core" / "LANG.TXT").exists():
        sys.exit(f"not a game folder: {game}")
    source: dict[str, list] = OrderedDict()
    strings: dict[str, dict] = OrderedDict()
    for rel, path in iter_base_files(game):
        entries = []
        for line in split_lines(decode(path.read_bytes())):
            parsed = parse_line(line)
            if parsed:
                entries.append(list(parsed))
                key, value = parsed
                if value.strip():
                    h = text_hash(value)
                    s = strings.setdefault(h, {"h": h, "en": value, "n": 0, "ctx": []})
                    s["n"] += 1
                    if len(s["ctx"]) < 3:
                        s["ctx"].append(f"{rel}:{key}")
        source[rel] = entries
    save_json(WORK / "source.json", source)
    save_json(WORK / "strings.json", list(strings.values()))
    print(f"{len(source)} files, {sum(len(v) for v in source.values())} entries, {len(strings)} unique strings")


def all_contexts() -> dict[str, list[str]]:
    """hash -> every "file:key" that uses the string (strings.json keeps only the first three)."""
    ctx: dict[str, list[str]] = {}
    for rel, items in load_source().items():
        for key, value in items:
            if value.strip():
                ctx.setdefault(text_hash(value), []).append(f"{rel}:{key}")
    return ctx


def area_of(contexts: list[str]) -> str:
    """The most important area a string is used in; "Names" if it only occurs in name-only tables."""
    used = [c for c in contexts if not NAME_TABLES.match(c.split(":", 1)[0])]
    if not used:
        return "Names"
    tops = {c.split("/", 1)[0] for c in used}
    return next((a for a in AREA_ORDER if a in tops), sorted(tops)[0])


def context_label(ctx: str) -> str:
    """Data/Text/Text2.txt:IDS_X -> IDS_X; Campaigns/1ElCid/TEXT1.TXT:IDS_X -> 1ElCid/TEXT1:IDS_X."""
    rel, key = ctx.split(":", 1)
    if rel.startswith("Data/"):
        return key
    parts = rel.rsplit(".", 1)[0].split("/")
    return "/".join(parts[1:]) + ":" + key


def priority(s: dict) -> tuple:
    ctx = s["ctx"]
    area = 0 if ctx.startswith("Data/") else 1 if ctx.startswith("Campaigns/") else 2
    return (area, len(s["en"]) > 300, ctx)


def cmd_batches(args) -> None:
    strings = load_json(WORK / "strings.json")
    if strings is None:
        sys.exit("work/strings.json not found - run: python tools/fog2jp.py extract <game_dir>")
    contexts = all_contexts()
    done = set(existing_memory()) | set(work_memory()) | keep_english()
    out = WORK / "batches"
    # batches that already have translator output stay (ingest pairs work/out/bNNN.* with them by number);
    # their untranslated lines are finished there, so they are not put into new batches
    kept = {p.stem for p in (WORK / "out").glob("b*.*") if p.suffix in (".tsv", ".json")}
    for k in kept:
        done |= {x["h"] for x in load_json(out / f"{k}.json", [])}
    skip = re.compile(args.skip, re.IGNORECASE) if args.skip else None
    only = re.compile(args.only, re.IGNORECASE) if args.only else None
    todo = []
    for s in strings:
        if s["h"] in done:
            continue
        # a string is wanted if any place that uses it is wanted (not just the first one found)
        ctxs = [c for c in contexts.get(s["h"], s["ctx"]) if not NAME_TABLES.match(c.split(":", 1)[0])]
        ctxs = [c for c in ctxs if not (skip and skip.search(c)) and not (only and not only.search(c))]
        if ctxs:
            todo.append({"h": s["h"], "en": s["en"], "ctx": ctxs[0]})
    todo.sort(key=priority)
    out.mkdir(parents=True, exist_ok=True)
    for old in list(out.glob("b*.json")) + list(out.glob("b*.txt")):
        if old.stem not in kept:
            old.unlink()
    batch, size = [], 0
    n = max((int(k[1:]) for k in kept if k[1:].isdigit()), default=0)
    first = n + 1

    def flush():
        nonlocal batch, size, n
        n += 1
        save_json(out / f"b{n:03d}.json", batch)
        # compact form for translators: "<no>\t<context>\t<English>"
        lines = [f"{i}\t{context_label(b['ctx'])}\t{b['en']}" for i, b in enumerate(batch, 1)]
        write_text_atomic(out / f"b{n:03d}.txt", "\n".join(lines) + "\n")
        batch, size = [], 0

    for s in todo:
        if batch and size + len(s["en"]) > args.max:
            flush()
        batch.append(s)
        size += len(s["en"])
    if batch:
        flush()
    print(f"{len(todo)} untranslated strings -> b{first:03d}..b{n:03d} in work/batches (max {args.max} chars)")


def parse_tsv(tsv: Path, batch: list) -> tuple[dict, set, set, set, list]:
    """Reads a translator file: (hash -> Japanese, hashes kept in English, hashes translated, line numbers done, problems)."""
    result, keep, unkeep, seen, problems = {}, set(), set(), set(), []
    if not tsv.exists():
        return result, keep, unkeep, seen, problems
    for line in tsv.read_text(encoding="utf-8-sig").splitlines():
        if not line.strip() or "\t" not in line:
            continue
        no, ja = line.split("\t", 1)
        no = no.strip()
        if not no.isdigit() or not 1 <= int(no) <= len(batch):
            problems.append(f"{tsv.name}: bad line number {no!r}"); continue
        item = batch[int(no) - 1]
        ja = ja.strip("\r")
        # a "translation" identical to the English is the same as keeping the English: only its hash is stored,
        # so no English game text ends up in the repository
        if ja.strip() == "=" or ja.strip() == item["en"].strip():  # keep the English text
            keep.add(item["h"]); unkeep.discard(item["h"]); result.pop(item["h"], None)
            seen.add(int(no))
            continue
        bad = check(item["en"], ja)
        if len(ja) > 25 and not JAPANESE.search(ja):
            bad.append("no Japanese characters (write = to keep the English text)")
        if bad:
            problems.append(f"{tsv.name}:{no} {item['ctx']}: {'; '.join(bad)}"); continue
        result[item["h"]] = ja
        keep.discard(item["h"]); unkeep.add(item["h"])
        seen.add(int(no))
    return result, keep, unkeep, seen, problems


def ranges(numbers: list[int]) -> str:
    out, start, prev = [], None, None
    for n in sorted(numbers) + [None]:
        if start is not None and (n is None or n != prev + 1):
            out.append(str(start) if start == prev else f"{start}-{prev}")
            start = None
        if n is not None and start is None:
            start = n
        prev = n
    return ",".join(out)


def cmd_ingest(args) -> None:
    """work/out/bNNN.tsv ("<no>\\t<Japanese>") + work/batches/bNNN.json -> work/out/bNNN.json (hash -> Japanese)."""
    total = bad = 0
    keep = keep_english()
    keep_before = set(keep)
    for tsv in sorted((WORK / "out").glob("b*.tsv")):
        batch = load_json(WORK / "batches" / (tsv.stem + ".json"))
        if batch is None:
            print(f"{tsv.name}: no matching batch file"); continue
        result, kept, translated, seen, problems = parse_tsv(tsv, batch)
        for prob in problems:
            print(prob)
        bad += len(problems)
        keep = (keep | kept) - translated
        missing = [i for i in range(1, len(batch) + 1) if i not in seen]
        if missing:
            print(f"{tsv.name}: {len(missing)} missing: {ranges(missing)}")
        save_json(tsv.with_suffix(".json"), result)
        total += len(result)
    if keep != keep_before:
        write_text_atomic(KEEP_ENGLISH, json.dumps(sorted(keep), indent=1) + "\n")
    print(f"ingested {total} translations, {bad} rejected, {len(keep)} kept in English")


def cmd_progress(args) -> None:
    """Read-only: which batch lines still need a translation (safe to run while others translate)."""
    names = [args.batch] if args.batch else sorted(p.stem for p in (WORK / "batches").glob("b*.json"))
    todo_batches, rows_left, chars_left = [], 0, 0
    for name in names:
        batch = load_json(WORK / "batches" / f"{name}.json")
        if batch is None:
            sys.exit(f"no batch {name}")
        _, _, _, seen, problems = parse_tsv(WORK / "out" / f"{name}.tsv", batch)
        missing = [i for i in range(1, len(batch) + 1) if i not in seen]
        if args.batch or missing or problems:
            state = "not started" if len(missing) == len(batch) else f"{len(missing)} of {len(batch)} lines missing"
            print(f"{name}: {state}" + (f" [{ranges(missing)}]" if missing and len(missing) < len(batch) else ""))
            for prob in problems:
                print("  " + prob)
        if missing:
            todo_batches.append(name)
            rows_left += len(missing)
            chars_left += sum(len(batch[i - 1]["en"]) for i in missing)
    if not args.batch:
        print(f"{len(names) - len(todo_batches)} of {len(names)} batches complete; "
              f"{rows_left} lines ({chars_left:,} chars) left in: {' '.join(todo_batches) or '-'}")


def cmd_glossary(args) -> None:
    """work/glossary.tsv: short English terms and names with their existing Japanese (local use only)."""
    source = load_source()
    tm = existing_memory() | work_memory()
    pairs = {}
    for rel, items in source.items():
        for key, value in items:
            ja = tm.get(text_hash(value))
            if ja and len(value) <= args.max_len and value.strip() != ja.strip():
                pairs.setdefault(value.strip(), ja.strip())
    lines = [f"{en}\t{ja}" for en, ja in sorted(pairs.items(), key=lambda kv: kv[0].lower())]
    write_text_atomic(WORK / "glossary.tsv", "\n".join(lines) + "\n")
    print(f"work/glossary.tsv: {len(lines)} terms (local use only - contains game text)")


def cmd_build(args) -> None:
    source = load_source()
    tm = existing_memory()
    tm.update(work_memory())  # newer work overrides committed data
    overrides = load_json(OVERRIDES, {})
    for h in keep_english():
        tm.pop(h, None)
    files = entries = 0
    for rel, items in source.items():
        out = OrderedDict()
        if NAME_TABLES.match(rel):
            items = []
        for key, value in items:
            h = text_hash(value)
            if value.strip() and h in tm and key not in out:
                problems = check(value, tm[h])
                if problems and not args.force:
                    print(f"skip {rel}:{key}: {'; '.join(problems)}")
                    continue
                out[key] = {"h": h, "ja": tm[h]}
        english = {k.lower(): (k, v) for k, v in items}
        for okey, ja in overrides.get(rel, {}).items():
            if okey.lower() not in english:
                print(f"override {rel}:{okey}: key not found in the game file")
                continue
            key, value = english[okey.lower()]
            # a single space is allowed here: it hides an English word that Japanese does not need (e.g. "The")
            problems = [x for x in check(value, ja) if not (ja == " " and x == "empty")]
            if problems and not args.force:
                print(f"skip override {rel}:{key}: {'; '.join(problems)}")
                continue
            out[key] = {"h": text_hash(value), "ja": ja, "ctx": True}
        path = translation_path(rel)
        if out:
            save_json(path, {"source": rel, "entries": out})
            files += 1
            entries += len(out)
        elif path.exists():
            path.unlink()
    print(f"translation/ja: {files} files, {entries} entries (memory {len(tm)} strings)")


def cmd_validate(args) -> None:
    source = load_json(WORK / "source.json", {})
    errors = 0
    for p in sorted(DATA.rglob("*.json")):
        if p.name.startswith("_"):
            continue
        data = load_json(p)
        en = {k.lower(): v for k, v in source.get(data["source"], [])}
        for key, e in data["entries"].items():
            ja = e["ja"]
            ref = en.get(key.lower())
            same_source = ref is not None and text_hash(ref) == e["h"]
            probs = check(ref, ja) if same_source else check(ja, ja)
            if same_source and ja.strip() == ref.strip():
                # the repository must not contain English game text: keep-english.json stores only the hash
                probs.append("identical to the English text (mark it with = to keep the English instead)")
            if e.get("ctx") and ja == " ":  # deliberate blank (see build)
                probs = [x for x in probs if x != "empty"]
            for prob in probs:
                errors += 1
                print(f"{data['source']}:{key}: {prob}")
    print("OK" if errors == 0 else f"{errors} problem(s)")
    sys.exit(1 if errors else 0)


def cmd_stats(args) -> None:
    strings = load_json(WORK / "strings.json", [])
    contexts = all_contexts()
    tm = existing_memory() | work_memory()
    keep = keep_english()
    by_area: dict[str, list[int]] = {}
    for s in strings:
        area = area_of(contexts.get(s["h"], s["ctx"]))
        t = by_area.setdefault(area, [0, 0, 0, 0])
        t[0] += 1
        t[1] += len(s["en"])
        if s["h"] in tm or s["h"] in keep:
            t[2] += 1
            t[3] += len(s["en"])
    for area, (n, c, tn, tc) in sorted(by_area.items()):
        print(f"{area:12} {tn:6}/{n:<6} strings  {100 * tc / max(1, c):5.1f}% of {c:,} chars")
    chars = set("".join(tm.values()))
    kanji = sum(1 for ch in chars if "一" <= ch <= "鿿")
    print(f"Japanese characters used: {len(chars)} (kanji {kanji})")


def cmd_review(args) -> None:
    source = load_source()
    tm = existing_memory() | work_memory()
    with open(args.out, "w", encoding="utf-8-sig", newline="") as f:
        f.write("file\tkey\tenglish\tjapanese\n")
        for rel, items in source.items():
            for key, value in items:
                ja = tm.get(text_hash(value), "")
                if ja:
                    f.write(f"{rel}\t{key}\t{value}\t{ja}\n")
    print(f"written {args.out} (local use only - contains game text)")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    p = sub.add_parser("extract"); p.add_argument("game_dir"); p.set_defaults(func=cmd_extract)
    p = sub.add_parser("batches"); p.add_argument("--max", type=int, default=12000)
    p.add_argument("--only", help="regex on file:key; a string is taken if any place using it matches")
    p.add_argument("--skip", help="regex on file:key; places matching it are ignored")
    p.set_defaults(func=cmd_batches)
    p = sub.add_parser("ingest"); p.set_defaults(func=cmd_ingest)
    p = sub.add_parser("progress"); p.add_argument("--batch", help="e.g. b040: show the missing lines of one batch")
    p.set_defaults(func=cmd_progress)
    p = sub.add_parser("glossary"); p.add_argument("--max-len", type=int, default=60); p.set_defaults(func=cmd_glossary)
    p = sub.add_parser("build"); p.add_argument("--force", action="store_true"); p.set_defaults(func=cmd_build)
    p = sub.add_parser("validate"); p.set_defaults(func=cmd_validate)
    p = sub.add_parser("stats"); p.set_defaults(func=cmd_stats)
    p = sub.add_parser("review"); p.add_argument("out"); p.set_defaults(func=cmd_review)
    args = ap.parse_args()
    args.func(args)


if __name__ == "__main__":
    main()
