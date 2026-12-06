"""Versioned English reference pronunciations, multi-accent G2P, homograph disambiguation, and verbalizer."""

from functools import lru_cache
from importlib.metadata import version
import re
import subprocess
from typing import Literal

Accent = Literal["us", "uk", "au"]
VALID_ACCENTS: tuple[str, ...] = ("us", "uk", "au")

# CMUdict supplies ARPAbet; eSpeak handles OOV spelling without downloading a model.
_IPA = {
    "tʃ": "CH", "dʒ": "JH", "eɪ": "EY", "aɪ": "AY", "ɔɪ": "OY", "aʊ": "AW", "oʊ": "OW", "əʊ": "OW",
    "eə": "EH", "ɪə": "IH", "ʊə": "UH", "iə": "IY",
    "i": "IY", "ɪ": "IH", "ᵻ": "IH", "ɛ": "EH", "e": "EH", "æ": "AE", "a": "AA", "ɑ": "AA", "ɒ": "AA",
    "ɔ": "AO", "ʊ": "UH", "u": "UW",
    "ʌ": "AH", "ə": "AH", "ɐ": "AH", "ɜ": "ER", "ɝ": "ER", "ɚ": "ER",
    "p": "P", "b": "B", "t": "T", "d": "D", "ɾ": "T", "ʔ": "T",
    "k": "K", "ɡ": "G", "g": "G", "f": "F", "v": "V",
    "θ": "TH", "ð": "DH", "s": "S", "z": "Z", "ʃ": "SH", "ʒ": "ZH", "h": "HH",
    "m": "M", "n": "N", "ŋ": "NG", "l": "L", "ɫ": "L", "ɹ": "R", "r": "R", "j": "Y", "w": "W",
    "n\u0329": "N", "l\u0329": "L", "m\u0329": "M", "\u0329": "",
}

_VOWELS = {
    "AA", "AE", "AH", "AO", "AW", "AY", "EH", "ER", "EY", "IH", "IY", "OW", "OY", "UH", "UW",
}

_BATH_WORDS = frozenset({
    "advantage", "after", "afternoon", "answer", "ask", "asked", "asking", "asks",
    "aunt", "banana", "basket", "bath", "baths", "branch", "branches", "calf",
    "cant", "can't", "cast", "castle", "castles", "chance", "chances", "class",
    "classes", "command", "commands", "craft", "crafts", "dance", "danced",
    "dances", "dancing", "demand", "demands", "draft", "drafts", "example",
    "examples", "fast", "faster", "fastest", "father", "france", "glance",
    "glass", "glasses", "grant", "granted", "grants", "graph", "graphs",
    "grass", "half", "laugh", "laughed", "laughing", "laughs", "last", "lasted",
    "lasting", "lasts", "mask", "masks", "master", "masters", "pass", "passed",
    "passes", "passing", "past", "path", "paths", "plant", "planted", "plants",
    "rather", "sample", "samples", "staff", "task", "tasks", "vast",
})

# --- Verbalizer helpers ---
_ONES = (
    "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
    "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen",
    "seventeen", "eighteen", "nineteen",
)
_TENS = ("", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety")
_ORDINALS = {
    "one": "first", "two": "second", "three": "third", "five": "fifth",
    "eight": "eighth", "nine": "ninth", "twelve": "twelfth",
}

_ABBREV_RULES: tuple[tuple[re.Pattern[str], str], ...] = (
    (re.compile(r"\be\.g\.(?=\s|$|[,;])", re.IGNORECASE), "for example"),
    (re.compile(r"\bi\.e\.(?=\s|$|[,;])", re.IGNORECASE), "that is"),
    (re.compile(r"\betc\.(?=\s|$|[,;])", re.IGNORECASE), "et cetera"),
    (re.compile(r"\bvs\.(?=\s|$)", re.IGNORECASE), "versus"),
    (re.compile(r"\bDr\.(?=\s|$)"), "doctor"),
    (re.compile(r"\bdr\.(?=\s|$)"), "doctor"),
    (re.compile(r"\bMr\.(?=\s|$)", re.IGNORECASE), "mister"),
    (re.compile(r"\bMrs\.(?=\s|$)", re.IGNORECASE), "missus"),
    (re.compile(r"\bMs\.(?=\s|$)", re.IGNORECASE), "miz"),
    (re.compile(r"\bProf\.(?=\s|$)", re.IGNORECASE), "professor"),
    (re.compile(r"\bSt\.(?=\s+[A-Z])"), "saint"),
)

_DOTTED_INITIALISM_RE = re.compile(r"\b(?:[A-Za-z]\.){2,}")
_CURRENCY_RE = re.compile(r"([$£€])\s*(\d{1,3}(?:,\d{3})+|\d+)(?:\.(\d+))?")
_PERCENT_RE = re.compile(r"(\d{1,3}(?:,\d{3})+|\d+)(?:\.(\d+))?\s*%")
_ORDINAL_RE = re.compile(r"\b(\d+)(st|nd|rd|th)\b", re.IGNORECASE)
_DECIMAL_RE = re.compile(r"\b(\d{1,3}(?:,\d{3})+|\d+)\.(\d+)\b")
_INT_RE = re.compile(r"\b(\d{1,3}(?:,\d{3})+|\d+)\b")


def _int_to_words(n: int) -> str:
    if n < 0:
        return "minus " + _int_to_words(-n)
    if n < 20:
        return _ONES[n]
    if n < 100:
        q, r = divmod(n, 10)
        return _TENS[q] if r == 0 else f"{_TENS[q]} {_ONES[r]}"
    if n < 1000:
        q, r = divmod(n, 100)
        return f"{_ONES[q]} hundred" if r == 0 else f"{_ONES[q]} hundred {_int_to_words(r)}"
    for scale, name in ((1_000_000_000, "billion"), (1_000_000, "million"), (1_000, "thousand")):
        if n >= scale:
            q, r = divmod(n, scale)
            prefix = f"{_int_to_words(q)} {name}"
            return prefix if r == 0 else f"{prefix} {_int_to_words(r)}"
    return str(n)


def _decimal_to_words(whole_str: str, frac_str: str) -> str:
    whole = _int_to_words(int(whole_str.replace(",", "")))
    digits = " ".join(_ONES[int(ch)] for ch in frac_str)
    return f"{whole} point {digits}"


def _ordinal_to_words(n: int) -> str:
    words_str = _int_to_words(n)
    parts = words_str.split()
    last = parts[-1]
    if last in _ORDINALS:
        parts[-1] = _ORDINALS[last]
    elif last.endswith("y"):
        parts[-1] = last[:-1] + "ieth"
    else:
        parts[-1] = last + "th"
    return " ".join(parts)


def verbalize_text(text: str) -> str:
    """Expand numbers, currencies, percentages, decimals, dotted acronyms, and titles to speakable English."""
    if not text:
        return text
    out = text
    for pattern, repl in _ABBREV_RULES:
        out = pattern.sub(repl, out)

    def _expand_initialism(match: re.Match[str]) -> str:
        letters = [ch for ch in match.group(0) if ch.isalpha()]
        return " ".join(letters)

    out = _DOTTED_INITIALISM_RE.sub(_expand_initialism, out)

    def _expand_currency(match: re.Match[str]) -> str:
        sym, whole_s, frac_s = match.group(1), match.group(2), match.group(3)
        whole = int(whole_s.replace(",", ""))
        unit_sing, unit_plur, sub_sing, sub_plur = {
            "$": ("dollar", "dollars", "cent", "cents"),
            "£": ("pound", "pounds", "penny", "pence"),
            "€": ("euro", "euros", "cent", "cents"),
        }[sym]
        unit = unit_sing if whole == 1 else unit_plur
        if frac_s is None:
            return f"{_int_to_words(whole)} {unit}"
        cents = int(frac_s[:2].ljust(2, "0"))
        if cents == 0:
            return f"{_int_to_words(whole)} {unit}"
        sub = sub_sing if cents == 1 else sub_plur
        return f"{_int_to_words(whole)} {unit} and {_int_to_words(cents)} {sub}"

    out = _CURRENCY_RE.sub(_expand_currency, out)

    def _expand_percent(match: re.Match[str]) -> str:
        whole_s, frac_s = match.group(1), match.group(2)
        num_words = _decimal_to_words(whole_s, frac_s) if frac_s is not None else _int_to_words(int(whole_s.replace(",", "")))
        return f"{num_words} percent"

    out = _PERCENT_RE.sub(_expand_percent, out)
    out = _ORDINAL_RE.sub(lambda m: _ordinal_to_words(int(m.group(1))), out)
    out = _DECIMAL_RE.sub(lambda m: _decimal_to_words(m.group(1), m.group(2)), out)
    out = _INT_RE.sub(lambda m: _int_to_words(int(m.group(1).replace(",", ""))), out)
    return re.sub(r"\s+", " ", out).strip()


# --- Homograph disambiguation ---
_HOMOGRAPHS: dict[str, dict[str, list[str]]] = {
    "read": {
        "present": ["R", "IY", "D"],
        "past": ["R", "EH", "D"],
    },
    "live": {
        "verb": ["L", "IH", "V"],
        "adj": ["L", "AY", "V"],
    },
    "record": {
        "noun": ["R", "EH", "K", "ER", "D"],
        "verb": ["R", "IH", "K", "AO", "R", "D"],
    },
    "lead": {
        "guide": ["L", "IY", "D"],
        "metal": ["L", "EH", "D"],
    },
    "wind": {
        "air": ["W", "IH", "N", "D"],
        "turn": ["W", "AY", "N", "D"],
    },
}


def disambiguate_homograph(
    word: str,
    prev_word: str | None = None,
    next_word: str | None = None,
    pos: str | None = None,
) -> list[list[str]] | None:
    """Resolve POS/context-sensitive homographs (read/live/record/lead/wind) to ARPAbet."""
    w = word.lower()
    if w not in _HOMOGRAPHS:
        return None
    p = (pos or "").upper()
    prev = (prev_word or "").lower().strip(".,!?;:\"'")
    nxt = (next_word or "").lower().strip(".,!?;:\"'")

    if w == "read":
        if p in {"VBD", "VBN"}:
            return [_HOMOGRAPHS["read"]["past"]]
        if p in {"VB", "VBP", "VBZ", "NN"}:
            return [_HOMOGRAPHS["read"]["present"]]
        if prev in {"have", "has", "had", "was", "were", "is", "are", "be", "been", "already", "just"} or nxt in {"yesterday", "already", "before"}:
            return [_HOMOGRAPHS["read"]["past"]]
        if prev in {"to", "will", "would", "can", "could", "should", "must", "may", "might", "please", "let", "do", "does", "did", "i", "you", "we", "they"}:
            return [_HOMOGRAPHS["read"]["present"]]
        return None

    if w == "live":
        if p in {"JJ", "RB"}:
            return [_HOMOGRAPHS["live"]["adj"]]
        if p in {"VB", "VBP"}:
            return [_HOMOGRAPHS["live"]["verb"]]
        if prev in {"a", "an", "the", "is", "are", "was", "were", "went", "go", "stay", "stream", "broadcast"} or nxt in {
            "music", "show", "stream", "concert", "broadcast", "event", "coverage", "tv", "audience", "performance", "animal", "animals", "wire", "bait",
        }:
            return [_HOMOGRAPHS["live"]["adj"]]
        if prev in {"i", "you", "we", "they", "to", "will", "can", "do", "does", "did", "where", "here", "there"} or nxt in {"in", "at", "on", "with", "by", "here", "there"}:
            return [_HOMOGRAPHS["live"]["verb"]]
        return None

    if w == "record":
        if p.startswith("NN"):
            return [_HOMOGRAPHS["record"]["noun"]]
        if p.startswith("VB"):
            return [_HOMOGRAPHS["record"]["verb"]]
        if prev in {"a", "an", "the", "my", "your", "his", "her", "this", "that", "world", "new", "old", "track", "medical", "criminal", "official", "off"}:
            return [_HOMOGRAPHS["record"]["noun"]]
        if prev in {"to", "will", "would", "can", "could", "please", "should", "must", "did", "don't", "i", "you", "we", "they"} or nxt in {"a", "the", "your", "my", "this", "audio", "video", "voice", "it", "them"}:
            return [_HOMOGRAPHS["record"]["verb"]]
        return None

    if w == "lead":
        if prev in {"heavy", "toxic", "molten"} or nxt in {
            "pipe", "pipes", "paint", "poisoning", "toxic", "metal", "bullet", "bullets", "pencil", "oxide", "battery", "weight", "weights", "acid",
        }:
            return [_HOMOGRAPHS["lead"]["metal"]]
        if p or prev or nxt:
            return [_HOMOGRAPHS["lead"]["guide"]]
        return None

    if w == "wind":
        if p.startswith("NN"):
            return [_HOMOGRAPHS["wind"]["air"]]
        if p.startswith("VB"):
            return [_HOMOGRAPHS["wind"]["turn"]]
        if prev in {"to", "will", "can", "please", "must", "don't"} or nxt in {"up", "down", "around", "through", "clock", "watch", "tape", "road", "path", "river"}:
            return [_HOMOGRAPHS["wind"]["turn"]]
        if prev in {"the", "a", "strong", "cold", "high", "north", "south", "east", "west", "warm", "light"} or nxt in {"blow", "blows", "blew", "blowing", "speed", "turbine", "power", "chill"}:
            return [_HOMOGRAPHS["wind"]["air"]]
        return None

    return None


def ipa_to_arpa(ipa: str) -> list[str]:
    text = re.sub(r"[\sˈˌːˑ\u200d\u0361\u035c\u032f\u0303\u02b0]", "", ipa)
    phones = []
    while text:
        token = text[:2] if text[:2] in _IPA else text[:1]
        if token not in _IPA:
            raise ValueError("Reference pronunciation contains an unsupported phoneme.")
        mapped = _IPA[token]
        if mapped:
            phones.append(mapped)
        text = text[len(token):]
    if not phones or len(phones) > 60:
        raise ValueError("Reference pronunciation is unavailable.")
    return phones


@lru_cache(maxsize=1)
def dictionary() -> dict:
    import cmudict
    return cmudict.dict()


def _apply_accent_lattice(word_lower: str, ga_variants: list[list[str]], accent: Accent) -> list[list[str]]:
    """Transform GA CMUdict variants into GA/SSBE/AusE pronunciation lattice."""
    if accent == "us":
        return ga_variants

    out: list[list[str]] = []

    def _add(v: list[str]) -> None:
        if v and v not in out:
            out.append(v)

    for base in ga_variants:
        # 1. Non-rhotic SSBE / AusE transformation
        nr: list[str] = []
        n = len(base)
        for i, p in enumerate(base):
            nxt = base[i + 1] if i + 1 < n else None
            prv = base[i - 1] if i > 0 else None
            # BATH-broadening (AE -> AA)
            if p == "AE" and word_lower in _BATH_WORDS:
                nr.append("AA")
                continue
            # Coda /r/ deletion after vowel (not before vowel)
            if p == "R" and prv in _VOWELS and (nxt is None or nxt not in _VOWELS):
                continue
            nr.append(p)
        _add(nr)

        # Unstressed ER -> AH variant in non-rhotic accents (e.g., better, water)
        if "ER" in nr:
            _add(["AH" if p == "ER" else p for p in nr])

        # AusE / SSBE vowel correspondences where GA merges or differs (AO/AA)
        if accent == "au":
            # AusE accepts non-rhotic SSBE form plus rhotic/broadened vowel alternatives in lattice
            if "AE" in nr:
                _add(["EH" if p == "AE" else p for p in nr])
        # Keep linking-R / GA variant as secondary if non-rhotic changed length
        if nr != base and len(nr) == len(base):
            _add(base)

    return out or ga_variants


@lru_cache(maxsize=4096)
def _espeak_word(word: str, accent: Accent) -> list[str]:
    voice = "en-us" if accent == "us" else "en-gb"
    result = subprocess.run(
        ["espeak-ng", "-q", "-v", voice, "--ipa=3", "--stdin"],
        input=f"{word}\n",
        capture_output=True,
        text=True,
        timeout=2,
        check=True,
    )
    return ipa_to_arpa(result.stdout)


@lru_cache(maxsize=4096)
def _lookup_single_word(
    word: str,
    accent: Accent = "us",
    prev_word: str | None = None,
    next_word: str | None = None,
    pos: str | None = None,
) -> tuple[list[list[str]], str]:
    if not word.isascii() or len(word) > 80:
        return [], "unsupported"

    lower = word.lower()
    disambiguated = disambiguate_homograph(lower, prev_word=prev_word, next_word=next_word, pos=pos)
    if disambiguated is not None:
        return _apply_accent_lattice(lower, disambiguated, accent), "cmudict"

    entries = dictionary().get(lower)
    if entries:
        variants: list[list[str]] = []
        for entry in entries:
            phones = [phone.rstrip("012") for phone in entry]
            if phones not in variants:
                variants.append(phones)
        return _apply_accent_lattice(lower, variants, accent), "cmudict"

    try:
        return [_espeak_word(word, accent)], "espeak_oov"
    except (ValueError, OSError, subprocess.SubprocessError):
        return [], "unsupported"


def pronunciation(
    word: str,
    *,
    accent: Accent = "us",
    prev_word: str | None = None,
    next_word: str | None = None,
    pos: str | None = None,
) -> tuple[list[list[str]], str]:
    """Resolve English word/token pronunciation with accent lattice, homograph POS disambiguation, and verbalization."""
    norm_accent = (accent or "us").lower()
    if norm_accent not in VALID_ACCENTS:
        raise ValueError(f"Unsupported accent {accent!r}; choose from {VALID_ACCENTS}.")
    if not word or not word.isascii() or len(word) > 80:
        return [], "unsupported"

    # Try verbalizer if token contains digits, currency, %, dots, or abbreviations
    if any(ch.isdigit() or ch in "$£€%." for ch in word):
        expanded = verbalize_text(word)
        tokens = re.findall(r"[A-Za-z']+", expanded)
        if tokens and expanded.lower() != word.lower():
            combined: list[str] = []
            sources: list[str] = []
            for idx, tok in enumerate(tokens):
                p_prev = tokens[idx - 1] if idx > 0 else prev_word
                p_next = tokens[idx + 1] if idx + 1 < len(tokens) else next_word
                sub_vars, sub_src = _lookup_single_word(tok, norm_accent, p_prev, p_next, None)
                if not sub_vars:
                    return [], "unsupported"
                combined.extend(sub_vars[0])
                sources.append(sub_src)
            src = "cmudict" if all(s == "cmudict" for s in sources) else "espeak_oov"
            return [combined], src

    return _lookup_single_word(word, norm_accent, prev_word, next_word, pos)


@lru_cache(maxsize=1)
def lexicon_version() -> str:
    try:
        info = subprocess.run(["espeak-ng", "--version"], capture_output=True, text=True, timeout=2, check=True)
        match = re.search(r"text-to-speech:\s*(\S+)", info.stdout)
        espeak = match.group(1) if match else "unknown-version"
    except (OSError, subprocess.SubprocessError):
        espeak = "unavailable"
    return f"cmudict-{version('cmudict')};espeak-{espeak}-multi-accent;ipa-map-v2"
