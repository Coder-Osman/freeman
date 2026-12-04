"""Check observed Unity renderers and real judgement events from a complete take."""
import collections
import csv
import json
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
capture = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(
    (root / "Logs/Freeman/spatial-capture-latest.txt").read_text().strip())
content = root / "Assets/Freeman/Content/UmiyuriKaiteitan"
notes = json.loads((content / "ovo.json").read_text())["notes"]
judgements = list(csv.DictReader((capture / "judgements.csv").open()))
heads = [r for r in judgements if r["judgement"] in ("Perfect", "Good", "Miss")]
assert len(heads) == len(notes) == len({r["index"] for r in heads}), "Incomplete/duplicate head events"
samples = list(csv.DictReader((capture / "visual-checks.csv").open()))
visible = [r for r in samples if r["headVisible"] == "True"]
white = [r for r in visible if r["white"] == "True"]
holds = [r for r in samples if r["holdCursorVisible"] == "True"]
coexist = [r for r in white if r["holdCursorVisible"] == "True"]
assert white and coexist, "Missing success residuals or hold coexistence"
groups = {"headAnchorError": visible, "rotationError": white,
          "directionError": white, "holdErrorMetres": holds}
maxima = {key: max(float(r[key]) for r in group) for key, group in groups.items()}
assert maxima["headAnchorError"] < 1e-5, maxima
assert maxima["rotationError"] < .01, maxima
assert maxima["directionError"] < 1e-5, maxima
assert maxima["holdErrorMetres"] < 2e-5, maxima
pending = [r for r in visible if r["state"] == "Pending"]
assert max(abs(float(r["alpha"]) - float(r["approachAlpha"])) for r in pending) < 1e-5
hit_times = {r["index"]: float(r["seconds"]) for r in heads if r["judgement"] != "Miss"}
late = [r for r in visible if r["index"] in hit_times and
        float(r["seconds"]) - hit_times[r["index"]] > .151]
assert not late, "Residual restarted or exceeded 150 ms"
summary = {
    "judgements": dict(collections.Counter(r["judgement"] for r in judgements)),
    "allUniqueHeads": len(heads), "visualSamples": len(samples),
    "whiteResidualSamples": len(white), "holdCursorSamples": len(holds),
    "headCursorCoexistSamples": len(coexist), "lateHeadResiduals": len(late),
    "maxima": maxima,
    "note": "Renderer observations use the stage's sampled song time. Scores are not altered."
}
(capture / "animation-validation.json").write_text(json.dumps(summary, indent=2) + "\n")
print(json.dumps(summary, indent=2))
