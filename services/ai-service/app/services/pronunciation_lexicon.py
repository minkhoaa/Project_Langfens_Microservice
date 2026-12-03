"""Versioned English reference pronunciations, never inferred error labels."""

from functools import lru_cache
from importlib.metadata import version
import re
import subprocess

# CMUdict supplies ARPAbet; eSpeak handles OOV spelling without downloading a model.
_IPA = {
    "tʃ": "CH", "dʒ": "JH", "eɪ": "EY", "aɪ": "AY", "ɔɪ": "OY", "aʊ": "AW", "oʊ": "OW", "əʊ": "OW",
    "i": "IY", "ɪ": "IH", "ɛ": "EH", "æ": "AE", "ɑ": "AA", "ɒ": "AA", "ɔ": "AO", "ʊ": "UH", "u": "UW",
    "ʌ": "AH", "ə": "AH", "ɐ": "AH", "ɜ": "ER", "ɝ": "ER", "ɚ": "ER",
    "p": "P", "b": "B", "t": "T", "d": "D", "k": "K", "ɡ": "G", "g": "G", "f": "F", "v": "V",
    "θ": "TH", "ð": "DH", "s": "S", "z": "Z", "ʃ": "SH", "ʒ": "ZH", "h": "HH", "m": "M", "n": "N",
    "ŋ": "NG", "l": "L", "ɫ": "L", "ɹ": "R", "r": "R", "j": "Y", "w": "W",
}


def ipa_to_arpa(ipa: str) -> list[str]:
    text = re.sub(r"[\sˈˌːˑ\u200d\u0361\u035c]", "", ipa)
    phones = []
    while text:
        token = text[:2] if text[:2] in _IPA else text[:1]
        if token not in _IPA:
            raise ValueError("Reference pronunciation contains an unsupported phoneme.")
        phones.append(_IPA[token])
        text = text[len(token):]
    if not phones or len(phones) > 60:
        raise ValueError("Reference pronunciation is unavailable.")
    return phones


@lru_cache(maxsize=1)
def dictionary() -> dict:
    import cmudict
    return cmudict.dict()


@lru_cache(maxsize=2048)
def pronunciation(word: str) -> tuple[list[list[str]], str]:
    if not word.isascii() or len(word) > 80:
        return [], "unsupported"
    entries = dictionary().get(word.lower())
    if entries:
        variants = []
        for entry in entries:
            phones = [phone.rstrip("012") for phone in entry]
            if phones not in variants:
                variants.append(phones)
        return variants, "cmudict"
    try:
        result = subprocess.run(
            ["espeak-ng", "-q", "-v", "en-us", "--ipa=3", "--stdin"], input=word,
            capture_output=True, text=True, timeout=2, check=True,
        )
        return [ipa_to_arpa(result.stdout)], "espeak_oov"
    except (ValueError, OSError, subprocess.SubprocessError):
        return [], "unsupported"


@lru_cache(maxsize=1)
def lexicon_version() -> str:
    try:
        info = subprocess.run(["espeak-ng", "--version"], capture_output=True, text=True, timeout=2, check=True)
        match = re.search(r"text-to-speech:\s*(\S+)", info.stdout)
        espeak = match.group(1) if match else "unknown-version"
    except (OSError, subprocess.SubprocessError):
        espeak = "unavailable"
    return f"cmudict-{version('cmudict')};espeak-{espeak}-en-us;ipa-map-v1"
