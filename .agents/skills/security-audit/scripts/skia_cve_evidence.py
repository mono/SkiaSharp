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


def highest_severity(data):
    severities = []
    scope = data.get("meta", {}).get("skiaLines", [])
    for finding in data.get("findings", []):
        for cve in finding.get("cves", []) + finding.get("nonChromeCves", []):
            if not closed(finding, cve, scope):
                severities.append((cve.get("severity") or "").upper())
    severities.extend(
        (alert.get("severity") or "").upper()
        for alert in data.get("cgAlerts", {}).get("alerts", [])
    )
    return next((s for s in ("CRITICAL", "HIGH", "MEDIUM", "LOW") if s in severities), "NONE")


def prepare_presentation(data):
    """Mark closed CVEs for presentation, without changing the source JSON."""
    scope = data.get("meta", {}).get("skiaLines", [])
    data["summary"]["highestSeverity"] = highest_severity(data)
    for finding in data.get("findings", []):
        for cve in finding.get("cves", []) + finding.get("nonChromeCves", []):
            cve["_closed"] = closed(finding, cve, scope)
            if finding.get("dependency") == "skia":
                cve["_verifiedFixed"] = cve["_closed"]
    return data
