"""Validate the committed bilingual bank without an external translation service."""
from collections import Counter
from pathlib import Path
import json
import re


ROOT = Path(__file__).resolve().parent.parent
BANK = ROOT / "database" / "seed"
MALAYALAM = re.compile(r"[\u0d00-\u0d7f]")
DIMENSIONS = {
    "HonestyIntegrity", "LoyaltyCommitment", "TrustTransparency",
    "SelfControlDecisions", "EmotionalMaturity", "EmpathyRespect",
    "Accountability", "RelationshipValues",
}
TAGS = set("OPEN PRIV IMPACT TIMING CONTEXT DUTY FAIR CARE DIALOG BOUND AUTON REPAIR EVID REFLECT SPACE LOYAL COMP SELF SAFETY GROWTH UNCERTAIN YES NO DEPENDS".split())
PHASES = {"Core", "Adaptive", "Comparison", "Clarification", "Reflection"}
FORMATS = {"SituationalJudgement", "SingleChoice", "MultipleSelection", "YesNo", "PriorityRanking", "Reflection"}
TIMES = {"Introductory": 30, "Intermediate": 45, "Complex": 60}


def require(condition, label):
    if not condition:
        raise ValueError(label)


def valid_translation(text):
    return bool(text and MALAYALAM.search(text) and not re.search(r"<unk>|TODO|PLACEHOLDER|\ufffd", text, re.I))


def main():
    source = json.loads((BANK / "questions.v3.json").read_text(encoding="utf-8"))
    legacy = json.loads((BANK / "questions.v2.json").read_text(encoding="utf-8"))
    questions = source["questions"]
    codes = {q["code"] for q in questions}
    require(source["bankVersion"] == "3.0.0", "Unexpected bank version")
    require(len(questions) >= 300 and len(codes) == len(questions), "V3 needs 300 distinct IDs")
    require({q["definition"]["v3"].get("inheritedFrom") for q in questions} - {None} ==
            {q["code"] for q in legacy["questions"]}, "V2 provenance is incomplete")
    require(sum(q["definition"]["v3"].get("inheritedFrom") is None for q in questions) >= 150, "150 original items are required")
    prompts = {q["definition"]["text"].strip().casefold() for q in questions}
    translated_prompts = {q["definition"]["v3"]["malayalam"].strip() for q in questions}
    require(len(prompts) == len(questions) == len(translated_prompts), "Duplicate prompt")
    dimensions = Counter()
    options_count = 0
    for entry in questions:
        code = entry["code"]
        q = entry["definition"]
        meta = q["v3"]
        kind = q["type"]
        choices = q["options"]
        require(re.fullmatch(r"SC3-(?:[HLTPMEAR][0-9]{3}|V2-[A-Z][0-9]{2})", code) and entry["version"] == 1, code + " ID")
        require(7 <= len(q["text"].split()) <= 60 and valid_translation(meta["malayalam"]), code + " prompt")
        require(meta["primary"] in DIMENSIONS and set(meta["secondary"]) <= DIMENSIONS - {meta["primary"]}, code + " dimensions")
        dimensions[meta["primary"]] += 1
        require(kind in FORMATS and meta["phase"] in PHASES and meta["principle"] and meta["context"], code + " selection metadata")
        require(meta["limitation"]["en"] and valid_translation(meta["limitation"]["ml"]), code + " limitations")
        seconds = TIMES[q["difficulty"]]
        require(seconds == meta["minimumTimeSeconds"] == meta["defaultTimeSeconds"] and seconds <= meta["maximumTimeSeconds"] <= 180, code + " timing")
        related = q["relatedIds"]
        require(related and len(related) == len(set(related)) and set(related) <= codes - {code}, code + " references")
        require([o["id"] for o in choices] == [chr(ord("A") + i) for i in range(len(choices))], code + " stable option IDs")
        require(len({o["text"].strip().casefold() for o in choices}) == len(choices) == len({o["malayalam"].strip() for o in choices}), code + " duplicate option")
        require(all(o["text"].strip() and valid_translation(o["malayalam"]) and
                    (o.get("tag") in TAGS if not o.get("exclusive") else o.get("tag") is None) for o in choices), code + " choice")
        require(sum(bool(o.get("exclusive")) for o in choices) == (kind == "MultipleSelection"), code + " exclusive options")
        require(kind != "YesNo" or [o["tag"] for o in choices] == ["YES", "NO", "DEPENDS"], code + " stance options")
        require(kind != "PriorityRanking" or 3 <= len(choices) <= 4, code + " rank count")
        options_count += len(choices)
    require(set(dimensions) == DIMENSIONS and min(dimensions.values()) >= 20, "Insufficient dimension coverage")
    print(f"Validated {len(questions)} distinct bilingual questions, {options_count} bilingual options and {len(dimensions)} dimensions.")


if __name__ == "__main__":
    main()
