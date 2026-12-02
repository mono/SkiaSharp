"""Shared evidence rules for Skia CVE resolution and report presentation."""
import re


CLOSED = {"already_fixed", "false_positive", "nvd_range_error"}
SHA = re.compile(r"(?:[0-9a-f]{40}|[0-9a-f]{64})\Z")


def verified_line(cve, line):
    verification = cve.get("fixVerification") or {}
    commits = verification.get("commits", [])
    ancestry = line.get("fixAncestry", [])
    return bool(
        commits
        and all(isinstance(c, str) and SHA.fullmatch(c) for c in commits)
        and len(set(commits)) == len(commits)
        and isinstance(verification.get("evidence"), str)
        and verification["evidence"].strip()
        and cve.get("fixCommit") == commits[0]
        and line.get("branch")
        and line.get("sourceRef")
        and SHA.fullmatch(line.get("parentCommit") or "")
        and SHA.fullmatch(line.get("skiaCommit") or "")
        and type(line.get("milestone")) is int
        and line["milestone"] > 0
        and line.get("assessment") in CLOSED
        and len(ancestry) == len(commits)
        and {a.get("commit") for a in ancestry} == set(commits)
        and all(
            a.get("isAncestor") is True
            or (a.get("cherryPickIsAncestor") is True
                and a.get("cherryPick") in (verification.get("cherryPicks") or {}).get(a.get("commit"), []))
            for a in ancestry
        )
    )


def verified_fixed(cve, expected_lines=()):
    lines = cve.get("lines") or []
    branches = [line.get("branch") for line in lines]
    actual = {line.get("branch"): line for line in lines}
    pins_match = all(
        expected.get("branch") in actual
        and all(actual[expected["branch"]].get(key) == expected.get(key)
                for key in ("sourceRef", "parentCommit", "skiaCommit", "milestone"))
        for expected in expected_lines
    )
    return bool(
        cve.get("assessment") in CLOSED
        and lines
        and len(set(branches)) == len(branches)
        and (not expected_lines or set(branches) == {line["branch"] for line in expected_lines})
        and pins_match
        and all(verified_line(cve, line) for line in lines)
    )


def closed(finding, cve, scope):
    if finding.get("dependency") == "skia":
        return verified_fixed(cve, scope)
    return cve.get("assessment") in CLOSED


SEVERITIES = ("CRITICAL", "HIGH", "MEDIUM", "LOW")
TIERS = ("current", "legacy", "unresolvable")


def _highest(values):
    values = {(v or "").upper() for v in values}
    return next((s for s in SEVERITIES if s in values), "NONE")


def priority_tier(cve, oldest_milestone, report_year, legacy_gap=10):
    """Triage priority only; never changes an assessment or closes a CVE."""
    match = re.match(r"CVE-(\d{4})-", cve.get("id") or "")
    year = int(match[1]) if match else None
    fix = re.fullmatch(r"m(\d+)", str(cve.get("fixMilestone") or ""))
    fix = int(fix[1]) if fix else None
    has_bug = bool(cve.get("bugIds") or cve.get("bugId"))
    if fix is None and not has_bug and year is not None and year <= report_year - 2:
        return "unresolvable"
    if (fix is not None and oldest_milestone and fix <= oldest_milestone - legacy_gap) or (year and year < 2020):
        return "legacy"
    return "current"


def open_cves(data):
    """Yield (finding, cve) for unresolved CVEs; closed CVEs never feed headline counts."""
    scope = data.get("meta", {}).get("skiaLines", [])
    for finding in data.get("findings", []):
        for cve in finding.get("cves", []) + finding.get("nonChromeCves", []):
            if not closed(finding, cve, scope):
                yield finding, cve


def summarize(data):
    """Unique-CVE headline counts. Platform-scoped findings are reported separately."""
    scope = data.get("meta", {}).get("skiaLines", [])
    state = {}
    for finding in data.get("findings", []):
        platform = bool(finding.get("platforms"))
        for cve in finding.get("cves", []) + finding.get("nonChromeCves", []):
            entry = state.setdefault(cve["id"], {"open": False, "global": False, "severities": set(), "tiers": set()})
            if closed(finding, cve, scope):
                continue
            entry["open"] = True
            entry["global"] |= not platform
            entry["severities"].add((cve.get("severity") or "").upper())
            entry["tiers"].add(cve.get("priorityTier") or "current")

    def counts(entries):
        return {
            "openCves": len(entries),
            "openBySeverity": {s: sum(_highest(e["severities"]) == s for e in entries)
                               for s in SEVERITIES + ("NONE",)},
            "openByTier": {t: sum(next(x for x in TIERS if x in e["tiers"]) == t for e in entries)
                           for t in TIERS},
        }

    opened = [e for e in state.values() if e["open"]]
    result = {
        "uniqueCves": len(state),
        "closedCves": len(state) - len(opened),
        **counts([e for e in opened if e["global"]]),
        "platformScoped": counts([e for e in opened if not e["global"]]),
        "highestCveSeverity": _highest(s for e in opened if e["global"] for s in e["severities"]),
        "highestCgSeverity": _highest(a.get("severity") for a in data.get("cgAlerts", {}).get("alerts", [])),
    }
    return result


def highest_severity(data):
    """Headline severity: unresolved all-platform CVEs plus CG alerts, never closed CVEs."""
    summary = summarize(data)
    return _highest([summary["highestCveSeverity"], summary["highestCgSeverity"]])


def prepare_presentation(data):
    """Mark closed CVEs for presentation, without changing the source JSON."""
    scope = data.get("meta", {}).get("skiaLines", [])
    data["summary"].update(summarize(data), highestSeverity=highest_severity(data))
    for finding in data.get("findings", []):
        for cve in finding.get("cves", []) + finding.get("nonChromeCves", []):
            cve["_closed"] = closed(finding, cve, scope)
            if finding.get("dependency") == "skia":
                cve["_verifiedFixed"] = cve["_closed"]
    return data
