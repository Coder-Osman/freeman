"""Validate native particle observations against an unmodified chart and actual judgements."""
import collections
import csv
import hashlib
import json
import math
import re
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
capture = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(
    (root / "Logs/Freeman/spatial-capture-latest.txt").read_text().strip())
content = root / "Assets/Freeman/Content/UmiyuriKaiteitan"
notes = sorted(json.loads((content / "ovo.json").read_text())["notes"], key=lambda n: n["t"])
events = list(csv.DictReader((capture / "judgements.csv").open()))
observed = list(csv.DictReader((capture / "hit-feedback-checks.csv").open()))
assert observed, "No native particle observations"
successful = {(int(e["index"]), e["judgement"] == "HoldComplete") for e in events
              if e["judgement"] in ("Perfect", "Good", "HoldComplete")}
observed_events = {(int(r["index"]), r["complete"] == "True") for r in observed}
assert observed_events == successful, ("Missing/extra particle events", successful ^ observed_events)
maxima = {k: max(float(r[k]) for r in observed) for k in ("anchorError", "planeError", "opacityError", "spawnError", "circleError", "timingError")}
assert maxima["anchorError"] < 2e-5, maxima
assert maxima["planeError"] < 1e-6, maxima
assert maxima["spawnError"] < 1e-6 and maxima["circleError"] < 1e-6, maxima
assert maxima["opacityError"] < 1 / 255 + 1e-5, maxima
assert maxima["timingError"] < 1e-6, maxima
second_wave_events = set()
first_counts, second_counts = set(), set()
for row in observed:
    note = notes[int(row["index"])]; complete = row["complete"] == "True"
    first, total = int(row["firstWaveCount"]), int(row["totalCount"])
    first_live, second_live = int(row["firstLive"]), int(row["secondLive"])
    age, delay = float(row["age"]), float(row["secondWaveDelay"])
    assert .0275 - 1e-7 <= delay <= .0425 + 1e-7, row
    if complete:
        assert (first, total) == (2, 3), row
    else:
        assert 4 <= first <= 6 and 4 <= total - first <= 6, row
        first_counts.add(first); second_counts.add(total - first)
    assert 0 < int(row["count"]) <= total <= (3 if complete else 12)
    assert first_live + second_live == int(row["count"]), row
    assert 0 <= first_live <= first and 0 <= second_live <= total - first, row
    assert age < (.2225 if complete else .3125) + 1e-6, row
    if age < delay - 1e-7:
        assert second_live == 0 and first_live == first, row
    elif age > delay + 1e-7 and age < (.135 if complete else .18):
        assert first_live == first and second_live == total - first, row
    if second_live:
        second_wave_events.add((int(row["index"]), complete))
    assert int(row["activeBursts"]) <= 32 and int(row["activeParticles"]) <= 384
    if "swing" in note and not complete:
        assert float(row["minDirectionDot"]) >= math.cos(math.radians(30)) - 1e-6, row
assert second_wave_events == successful, ("Missing second-wave observations", successful - second_wave_events)
stats = {k: int(v) for k, v in re.findall(r"(\w+)=(\d+)", (capture / "hit-feedback-report.txt").read_text())}
counts = collections.Counter(e["judgement"] for e in events)
assert stats["HeadBursts"] == counts["Perfect"] + counts["Good"]
assert stats["CompletionBursts"] == counts["HoldComplete"]
assert stats["HapticEvents"] == len(successful)
assert stats["Requests"] == stats["Left"] + stats["Right"]
assert stats["Requests"] == stats["RuntimeAccepted"] + stats["RuntimeRejected"]
assert stats["Requests"] <= stats["HapticEvents"]
assert stats["ResidualParticles"] == 0
provenance = json.loads((content / "UPSTREAM_PROVENANCE.json").read_text())
for entry in provenance["files"]:
    path = content / Path(entry["path"]).name
    assert hashlib.sha256(path.read_bytes()).hexdigest() == entry["sha256"], path
report = {"passed": True, "nativeParticleSamples": len(observed), "uniqueSuccessfulEvents": len(successful),
          "maxima": maxima, "counts": stats, "contentHashesUnchanged": True,
          "physicalHapticsValidated": False,
          "particleDesign": "Two independently randomized 4-6-circle head waves, 27.5-42.5ms apart; 70-percent diameter; faster 180-270ms head lifetime and 135-180ms completion lifetime; tap recoil and flick authored cone retained.",
          "firstWaveCountValues": sorted(first_counts), "secondWaveCountValues": sorted(second_counts),
          "secondWaveEvents": len(second_wave_events),
          "planeErrorMeaning": "Deviation from expected normal velocity: tap head 0.9m/s; flick/hold endpoint 0.",
          "note": "PC simulated input verifies routing/requests. Physical PICO vibration remains untested."}
(capture / "hit-feedback-validation.json").write_text(json.dumps(report, indent=2) + "\n")
print(json.dumps(report, indent=2))
