#!/usr/bin/env python3
"""Render a security-audit JSON report as a Markdown file.

Usage:
    python3 render-security-audit-md.py <path-to-json> [output.md]

Produces a comprehensive markdown report suitable for AI consumption,
including all findings, Chrome Releases data, CG alerts, and next steps.
"""
import json
import sys
from pathlib import Path
from skia_cve_evidence import TIERS, closed, highest_severity, summarize, verified_fixed

METHOD_LABELS = {"reviewed": "reviewed (ledger)", "chrome_build": "auto (Chrome build)"}

TIER_LABELS = {
    "current": "Current tier (fix milestone near our pins, or recent)",
    "legacy": "Legacy tier (old Chrome fix milestone or pre-2020; still needs review)",
    "unresolvable": "Unresolvable by the resolver (no Chrome milestone or bug ID)",
}


def sev_emoji(sev):
    s = (sev or "").upper()
    if s == "CRITICAL":
        return "🔴"
    elif s == "HIGH":
        return "🟠"
    elif s == "MEDIUM":
        return "🟡"
    return "⚪"


def status_emoji(status):
    m = {
        "needs_attention": "🔴",
        "in_progress": "🟡",
        "ready_to_merge": "✅",
        "undiscovered": "🆕",
        "false_positive": "⚪",
        "clean": "✅",
        "cg_tracked": "🛡️",
    }
    return m.get(status, "❓")


def status_label(status):
    m = {
        "needs_attention": "Needs attention",
        "in_progress": "In progress",
        "ready_to_merge": "Ready to merge",
        "undiscovered": "Undiscovered",
        "false_positive": "False positive",
        "clean": "Clean",
        "cg_tracked": "CG Tracked",
    }
    return m.get(status, status or "Unknown")


def sanitize_cell(text):
    """Sanitize text for use in a markdown table cell."""
    if not text:
        return ""
    # Replace newlines with spaces
    text = text.replace("\r\n", " ").replace("\n", " ").replace("\r", " ")
    # Escape pipe characters
    text = text.replace("|", "\\|")
    return text


def render_md(data):
    meta = data["meta"]
    summary = data["summary"]
    findings = data["findings"]
    next_steps = data.get("nextSteps", [])
    ver = data.get("versionVerification", [])
    cg = data.get("cgAlerts", {})
    cr = data.get("chromeReleases", {})

    lines = []

    # Header
    lines.append(f"# Security Audit Report")
    lines.append("")
    lines.append(f"**Date:** {meta.get('date', 'N/A')}")
    lines.append(f"**Skia Milestone:** m{meta.get('skiaMilestone', '?')}")
    lines.append(f"**Fork Commit:** `{meta.get('skiaSubmoduleCommit', 'N/A')[:12]}`")
    if meta.get("skiaUpstreamCommit"):
        lines.append(f"**Upstream Commit:** `{meta['skiaUpstreamCommit'][:12]}`")
    lines.append(f"**Upstream Verified:** {'Yes' if meta.get('upstreamVerified') else 'No'}")
    if meta.get("upstreamVerificationNote"):
        lines.append(f"**Verification Note:** {meta['upstreamVerificationNote']}")
    if meta.get("upstreamBehindBy"):
        lines.append(f"**Behind Upstream By:** {meta['upstreamBehindBy']} commits")
    if meta.get("notes"):
        lines.append(f"**Scope and limitations:** {meta['notes']}")
    lines.append("")

    # Summary: open CVEs (unique IDs) are separate from component status.
    stats = summarize(data)
    platform = stats["platformScoped"]
    lines.append("## Summary")
    lines.append("")
    lines.append(f"**Highest open severity:** {highest_severity(data)} "
                 f"(CVEs: {stats['highestCveSeverity']}, CG alerts: {stats['highestCgSeverity']}). "
                 "Closed CVEs never count toward it.")
    lines.append("")
    lines.append("| Open CVEs (unique IDs) | All platforms | WinUI/UWP ANGLE only |")
    lines.append("|------------------------|---------------|----------------------|")
    for sev in ("CRITICAL", "HIGH", "MEDIUM", "LOW"):
        lines.append(f"| {sev_emoji(sev)} {sev} | {stats['openBySeverity'][sev]} | {platform['openBySeverity'][sev]} |")
    for tier in TIERS:
        lines.append(f"| Tier: {tier} | {stats['openByTier'][tier]} | {platform['openByTier'][tier]} |")
    lines.append(f"| **Total open** | **{stats['openCves']}** | **{platform['openCves']}** |")
    lines.append("")
    lines.append(f"**Closed with fix-ancestry evidence (historical):** {stats['closedCves']} of "
                 f"{stats['uniqueCves']} unique CVE IDs.")
    lines.append("")
    lines.append("| Component status | Count |")
    lines.append("|------------------|-------|")
    lines.append(f"| 🔴 Needs attention | {summary.get('needsAttention', 0)} |")
    lines.append(f"| 🆕 Undiscovered | {summary.get('undiscovered', 0)} |")
    lines.append(f"| ⚪ False positive | {summary.get('falsePositive', 0)} |")
    lines.append(f"| ✅ Clean (0 open) | {summary.get('clean', 0)} |")
    lines.append("")

    # Findings
    lines.append("## Findings")
    lines.append("")

    # Sort findings: needs_attention/in_progress first
    status_order = {"needs_attention": 0, "in_progress": 1, "undiscovered": 2, "ready_to_merge": 3, "false_positive": 4, "clean": 5}
    sorted_findings = sorted(findings, key=lambda f: (bool(f.get("platforms")), status_order.get(f.get("status", ""), 9)))
    platform_header = False

    for i, f in enumerate(sorted_findings, 1):
        dep = f.get("dependency", "?")
        status = f.get("status", "?")
        emoji = status_emoji(status)
        label = status_label(status)
        cves = f.get("cves", [])
        non_chrome = f.get("nonChromeCves", [])
        scope = meta.get("skiaLines", [])
        historical = [c for c in cves + non_chrome if closed(f, c, scope)]
        cves = [c for c in cves if not closed(f, c, scope)]
        non_chrome = [c for c in non_chrome if not closed(f, c, scope)]

        if f.get("platforms") and not platform_header:
            platform_header = True
            lines.append("## Platform-scoped findings (WinUI/UWP ANGLE natives only)")
            lines.append("")
            lines.append("These ship only in the listed native packages and do not drive the all-platform headline.")
            lines.append("")
        open_count = len(cves) + len(non_chrome)
        counts = f" · {open_count} open · {len(historical)} closed (historical)" if open_count or historical else ""
        scope_note = f" — platforms: {', '.join(f['platforms'])}" if f.get("platforms") else ""
        lines.append(f"### {i}. {emoji} {dep} — {label}{counts}{scope_note}")
        lines.append("")

        # Info table
        lines.append("| Field | Value |")
        lines.append("|-------|-------|")
        if f.get("currentVersion"):
            lines.append(f"| Current | {f['currentVersion']} |")
        if f.get("fixVersion"):
            lines.append(f"| Min Fix | {f['fixVersion']} |")
        if f.get("latestVersion"):
            lines.append(f"| Latest | {f['latestVersion']} |")
        lines.append(f"| Unresolved / affected CVEs | {len(cves) + len(non_chrome)} |")
        if historical:
            label = "Verified fixed (historical)" if dep == "skia" else "Closed disclosures"
            lines.append(f"| {label} | {len(historical)} |")
        if f.get("issues"):
            issues_str = ", ".join(
                f"#{i['number'] if isinstance(i, dict) else i}" for i in f["issues"]
            )
            lines.append(f"| Issues | {issues_str} |")
        if f.get("prs"):
            prs_str = ", ".join(
                f"#{p['number'] if isinstance(p, dict) else p}" for p in f["prs"]
            )
            lines.append(f"| PRs | {prs_str} |")
        lines.append("")

        if dep == "skia":
            open_skia = cves + non_chrome
            differing = [c for c in open_skia
                         if len({line["assessment"] for line in c.get("lines", [])}) > 1 or not c.get("lines")]
            line_names = [line["branch"] for line in scope]
            lines.append(f"**Per-line exposure** ({', '.join(line_names)}; milestones alone never prove a fix):")
            lines.append("")
            same = len(open_skia) - len(differing)
            if same:
                lines.append(f"- {same} open CVEs have the same status on all {len(line_names)} lines (needs_review).")
            if differing:
                lines.append(f"- {len(differing)} CVEs differ between lines (a verified fix is missing on some lines):")
                lines.append("")
                lines.append("| CVE | Line | Skia pin | Assessment | Evidence |")
                lines.append("|-----|------|----------|------------|----------|")
                for c in differing:
                    for line in c.get("lines", []):
                        proof = ", ".join(
                            f"`{a['commit'][:12]}` ancestor={a['isAncestor']}"
                            + (f" via cherry-pick `{a['cherryPick'][:12]}`" if a.get("cherryPick") else "")
                            for a in line.get("fixAncestry", [])
                        )
                        lines.append(
                            f"| {c['id']} | {sanitize_cell(line['branch'])} | "
                            f"`{line.get('skiaCommit', 'unknown')[:12]}` | "
                            f"{line['assessment']} | {proof} {sanitize_cell(line.get('note', ''))} |"
                        )
                    if not c.get("lines"):
                        lines.append(f"| {c['id']} | Unknown | | needs_review | Per-line evidence missing |")
            lines.append("")
            if historical:
                lines.extend(["<details>", f"<summary>Verified fixed (historical): {len(historical)}</summary>", "",
                              "| CVE | Method | Fix commits | Verified lines |",
                              "|-----|--------|-------------|----------------|"])
                for c in historical:
                    commits = ", ".join(f"`{sha}`" for sha in c["fixVerification"]["commits"])
                    branches = ", ".join(
                        f"{sanitize_cell(line['branch'])} (`{line['skiaCommit'][:12]}`)"
                        for line in c["lines"]
                    )
                    method = METHOD_LABELS.get(c["fixVerification"].get("method"), "reviewed")
                    lines.append(f"| {c['id']} | {method} | {commits} | {branches} |")
                lines.extend(["", "</details>", ""])

        elif historical:
            lines.extend(["<details>", f"<summary>Closed disclosures: {len(historical)}</summary>", "",
                          "| CVE | Assessment | Evidence |",
                          "|-----|------------|----------|"])
            for c in historical:
                lines.append(
                    f"| {c['id']} | {c['assessment']} | {sanitize_cell(c.get('evidence', ''))} |"
                )
            lines.extend(["", "</details>", ""])

        # CVE table
        if cves:
            # Sort: affected first, then by severity
            assess_order = {"potentially_affected": 0, "affected": 0, "needs_attention": 0, "needs_review": 1, "undiscovered": 1, "already_fixed": 2, "false_positive": 3}
            sev_order_map = {"CRITICAL": 0, "HIGH": 1, "MEDIUM": 2, "LOW": 3}
            cves_sorted = sorted(cves, key=lambda c: (
                assess_order.get((c.get("assessment") or "").lower(), 1),
                sev_order_map.get((c.get("severity") or "").upper(), 9)
            ))

            has_fixed_in = any(c.get("fixedIn") or c.get("fixMilestone") for c in cves_sorted)
            by_tier = {t: [c for c in cves_sorted if (c.get("priorityTier") or "current") == t] for t in TIERS}
            tiered = any(by_tier[t] for t in TIERS[1:])
            for tier in TIERS:
                group = by_tier[tier]
                if not group:
                    continue
                collapsed = tier != "current"
                if tiered:
                    if collapsed:
                        lines.extend(["<details>", f"<summary>{TIER_LABELS[tier]}: {len(group)}</summary>", ""])
                    else:
                        lines.extend([f"**{TIER_LABELS[tier]}: {len(group)}**", ""])
                if has_fixed_in:
                    lines.append("| Severity | CVE | Chrome fix milestone (hint) | Assessment | Description |")
                    lines.append("|----------|-----|----------|------------|-------------|")
                else:
                    lines.append("| Severity | CVE | Assessment | Description |")
                    lines.append("|----------|-----|------------|-------------|")
                for c in group:
                    sev = c.get("severity", "?")
                    fixed = c.get("fixMilestone") or c.get("fixedIn") or ""
                    desc = sanitize_cell(c.get("description", ""))
                    if has_fixed_in:
                        lines.append(f"| {sev_emoji(sev)} {sev} | {c.get('id', '?')} | {fixed} | {c.get('assessment', '?')} | {desc} |")
                    else:
                        lines.append(f"| {sev_emoji(sev)} {sev} | {c.get('id', '?')} | {c.get('assessment', '?')} | {desc} |")
                lines.append("")
                if tiered and collapsed:
                    lines.extend(["</details>", ""])

            # Resolution details (for AI downstream consumption)
            resolved_cves = [c for c in cves_sorted if c.get("fixCommit") or c.get("reachability") or c.get("inOurTree") is not None]
            if resolved_cves:
                lines.append("**Resolution Details:**")
                lines.append("")
                for c in resolved_cves:
                    cve_id = c.get("id", "?")
                    parts = [f"**{cve_id}**"]
                    if c.get("fixCommit"):
                        parts.append(f"fix: `{c['fixCommit'][:12]}`")
                    if c.get("fixCommitTitle"):
                        parts.append(f"({sanitize_cell(c['fixCommitTitle'])})")
                    if c.get("inOurTree") is not None:
                        parts.append(f"in-tree: {'✅' if c['inOurTree'] else '❌'}")
                    if c.get("reachability"):
                        parts.append(f"reachability: {c['reachability']}")
                    if c.get("cherryPicksCleanly") is not None:
                        parts.append(f"cherry-pick: {'✅' if c['cherryPicksCleanly'] else '❌'}")
                    lines.append(f"- {' | '.join(parts)}")
                lines.append("")

        # Non-Chrome CVEs
        if non_chrome:
            for title, group, collapsed in (
                ("Non-Chrome CVEs (manual review)",
                 [c for c in non_chrome if c.get("priorityTier") != "unresolvable"], False),
                (TIER_LABELS["unresolvable"],
                 [c for c in non_chrome if c.get("priorityTier") == "unresolvable"], True),
            ):
                if not group:
                    continue
                if collapsed:
                    lines.extend(["<details>", f"<summary>{title}: {len(group)}</summary>", ""])
                else:
                    lines.extend([f"**{title}: {len(group)}**", ""])
                lines.append("| Severity | CVE | Source | Assessment | Description |")
                lines.append("|----------|-----|--------|------------|-------------|")
                for c in group:
                    sev = c.get("severity", "?")
                    lines.append(f"| {sev_emoji(sev)} {sev} | {c.get('id', '?')} | {c.get('source', '?')} | "
                                 f"{c.get('assessment', '?')} | {sanitize_cell(c.get('description', ''))} |")
                lines.append("")
                if collapsed:
                    lines.extend(["</details>", ""])

        # Action
        if f.get("action"):
            lines.append(f"**Action:** {f['action']}")
            lines.append("")

        # Notes
        if f.get("notes"):
            lines.append(f"> {f['notes']}")
            lines.append("")

        lines.append("---")
        lines.append("")

    # CG Alerts
    if cg and cg.get("totalAlerts"):
        lines.append("## Component Governance Alerts")
        lines.append("")
        lines.append(f"**Total Alerts:** {cg.get('totalAlerts', 0)}")
        sev_data = cg.get("bySeverity", {})
        lines.append(f"**Breakdown:** Critical={sev_data.get('Critical', 0)}, High={sev_data.get('High', 0)}, Medium={sev_data.get('Medium', 0)}, Low={sev_data.get('Low', 0)}")
        lines.append("")

        alerts = cg.get("alerts", [])
        if alerts:
            # Group by severity, show top ones
            crit_high = [a for a in alerts if a.get("severity") in ("Critical", "High")]
            if crit_high:
                lines.append("### Critical & High Severity")
                lines.append("")
                lines.append("| Severity | CVE/Advisory | Component |")
                lines.append("|----------|--------------|-----------|")
                for a in crit_high[:30]:
                    lines.append(f"| {sev_emoji(a.get('severity',''))} {a.get('severity','')} | {a.get('id','')} | {a.get('component','')} |")
                if len(crit_high) > 30:
                    lines.append(f"| ... | +{len(crit_high)-30} more | |")
                lines.append("")

        pipelines = cg.get("pipelines", [])
        if pipelines:
            lines.append(f"**Pipelines scanned:** {', '.join(p.get('name','') for p in pipelines)}")
            lines.append("")

    # Chrome Releases (after CG, before Version Verification)
    if cr and cr.get("skiaRelevantCves"):
        lines.append("## Chrome Releases Blog")
        lines.append("")
        lines.append(f"**Queried:** {cr.get('monthsQueried', '?')} months ({cr.get('postsReviewed', '?')} posts reviewed)")
        lines.append(f"**Total CVEs extracted:** {cr.get('totalCvesExtracted', '?')}")
        lines.append(f"**Skia-relevant CVEs:** {cr.get('skiaRelevantCves', '?')}")
        lines.append("")

        structured = cr.get("structuredCves", [])
        milestone = meta.get("skiaMilestone", 0)
        historical_ids = {
            c["id"] for f in findings if f.get("dependency") == "skia"
            for c in f.get("cves", []) + f.get("nonChromeCves", [])
            if verified_fixed(c, meta.get("skiaLines", []))
        }
        skipped = set((cr.get("notAssessed") or {}).get("cveIds", []))
        above = [c for c in structured if c.get("cveId") not in historical_ids | skipped]

        not_assessed = cr.get("notAssessed") or {}
        if not_assessed.get("count"):
            lines.append(f"**Chrome components not in SkiaSharp (not assessed):** {not_assessed['count']} CVEs "
                         f"({', '.join(not_assessed.get('components', []))}). Their bug IDs were not found in "
                         "Skia or ANGLE history.")
            lines.append("")
        if above:
            lines.append("Skia and ANGLE disclosures below are already assessed in the findings above; "
                         "this is the raw blog list for cross-reference.")
            lines.append("")
            lines.append("<details>")
            lines.append(f"<summary>Raw blog disclosures not closed: {len(above)}</summary>")
            lines.append("")
            lines.append("| Severity | CVE | Component | Fixed In | Bug | Blog |")
            lines.append("|----------|-----|-----------|----------|-----|------|")

            # Sort: Skia first, then by severity
            comp_order = {"Skia": 0, "ANGLE": 1, "Canvas": 2, "Fonts": 3, "GPU": 4, "Compositing": 5, "WebGL": 6}
            sev_order = {"Critical": 0, "High": 1, "Medium": 2, "Low": 3}
            above.sort(key=lambda c: (comp_order.get(c.get("component", ""), 99), sev_order.get(c.get("severity", ""), 9)))

            for c in above:
                sev = c.get("severity", "?")
                cve_id = c.get("cveId", "?")
                comp = c.get("component", "?")
                ms = c.get("milestone", "?")
                bug = c.get("bugId", "")
                bug_link = f"[{bug}](https://issues.chromium.org/issues/{bug})" if bug else "N/A"
                blog = c.get("blogPostUrl", "")
                blog_link = f"[Post]({blog})" if blog else ""
                lines.append(f"| {sev_emoji(sev)} {sev} | {cve_id} | {comp} | m{ms} | {bug_link} | {blog_link} |")
            lines.extend(["", "</details>", ""])

        # Summary by component
        comp_counts = {}
        for c in structured:
            comp = c.get("component", "Other")
            comp_counts[comp] = comp_counts.get(comp, 0) + 1
        lines.append("### By Component (all milestones)")
        lines.append("")
        lines.append("| Component | CVEs |")
        lines.append("|-----------|------|")
        for comp, count in sorted(comp_counts.items(), key=lambda x: -x[1]):
            lines.append(f"| {comp} | {count} |")
        lines.append("")

    # Version Verification
    if ver:
        lines.append("## Version Verification")
        lines.append("")
        lines.append("| Dependency | Source | Verified Version | cgmanifest | Match |")
        lines.append("|------------|--------|------------------|------------|-------|")
        for v in ver:
            dep = v.get("name") or v.get("dependency") or "?"
            source = v.get("source", "?")
            verified = v.get("verifiedVersion", "?")
            cgver = v.get("cgmanifestVersion") or "N/A"
            match = "✅" if v.get("match") else "❌"
            lines.append(f"| {dep} | {source} | {verified} | {cgver} | {match} |")
        lines.append("")

    # Next Steps
    if next_steps:
        lines.append("## Next Steps")
        lines.append("")
        for i, step in enumerate(next_steps, 1):
            sev = step.get("severity", "")
            action = step.get("action", "")
            reason = step.get("reason", "")
            cmd = step.get("command", "")
            lines.append(f"{i}. **{action}** ({sev})")
            if reason:
                lines.append(f"   - {reason}")
            if cmd:
                lines.append(f"   - `{cmd}`")
            lines.append("")

    return "\n".join(lines)


def main():
    if len(sys.argv) < 2:
        print("Usage: python3 render-security-audit-md.py <path-to-json> [output.md]")
        sys.exit(1)

    json_path = Path(sys.argv[1])
    if not json_path.exists():
        print(f"❌ JSON file not found: {json_path}")
        sys.exit(1)

    if len(sys.argv) >= 3:
        output_path = Path(sys.argv[2])
    else:
        output_path = json_path.with_suffix(".md")

    with open(json_path, encoding="utf-8") as f:
        data = json.load(f)

    md = render_md(data)

    output_path.parent.mkdir(parents=True, exist_ok=True)
    with open(output_path, "w", encoding="utf-8") as f:
        f.write(md)

    print(f"✅ {output_path.name} ({len(md) / 1024:.1f} KB)")
    print(f"   Output: {output_path}")


if __name__ == "__main__":
    main()
