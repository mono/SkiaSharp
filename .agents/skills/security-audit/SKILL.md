---
name: security-audit
description: >
  Audit SkiaSharp's native dependencies for security vulnerabilities and CVEs,
  including Component Governance (CG) alerts from the combined
  skiasharp-package Azure DevOps pipeline.
  Read-only investigation that produces a status report with recommendations.

  Use when user asks to:
  - Audit security issues or CVEs
  - Check CVE status across dependencies
  - Find security-related issues and their PR coverage
  - Get an overview of open vulnerabilities
  - See what security work is pending
  - Check Component Governance alerts
  - Review CG alerts from the official combined Build pipeline

  Triggers: "security audit", "audit CVEs", "CVE status", "what security issues are open",
  "check vulnerability status", "security overview", "what CVEs need fixing",
  "CG alerts", "component governance", "check container CVEs".

  This skill is READ-ONLY. To actually fix issues, use the `native-dependency-update` skill.
---

# Security Audit Skill

Investigate the security status of SkiaSharp's native dependencies. Skia core is treated as
the product itself (not just a dependency) and gets a deeper, commit-level resolution
process. Third-party deps and Component Governance alerts are audited alongside it and
combined into a single unified report.

> ℹ️ This skill is **read-only**. To create PRs and fix issues, use the `native-dependency-update` skill.

## Key References

- **[references/chrome-releases.md](references/chrome-releases.md)** — Chrome Releases blog: RSS query, two-pass extraction (regex + AI review), cross-referencing with NVD
- **[references/milestone-schedule.md](references/milestone-schedule.md)** — Chromium release heads-up: `main` vs Beta milestone coverage, channel milestones + Skia commits
- **[references/skia-cve-resolution.md](references/skia-cve-resolution.md)** — Skia core CVE pipeline (NVD → Bug ID → Commit → Branch → Cherry-pick → Reachability). **The Skia process is fine-grained — read this before auditing Skia.**
- **[references/third-party-deps.md](references/third-party-deps.md)** — Third-party CVE process (libpng, freetype, harfbuzz, etc.): version verification, fix-commit ancestry, known false positives
- **[references/cg-alerts.md](references/cg-alerts.md)** — Component Governance alerts: ADO pipeline queries, Docker container CVEs, fix locations
- **[documentation/dev/dependencies.md](../../../documentation/dev/dependencies.md)** — Dependency list, cgmanifest format, Skia-specific tracking notes
- **[references/report-template.md](references/report-template.md)** — Markdown format guide (used by `render-security-audit-md.py`)
- **[references/report-schema.md](references/report-schema.md)** — JSON schema for structured output
- **[references/security-audit-schema.json](references/security-audit-schema.json)** — Machine-readable JSON Schema (Draft 2020-12)
- **[scripts/validate-security-audit.py](scripts/validate-security-audit.py)** — Validates report JSON against schema + semantic checks
- **[scripts/resolve-skia-cves.py](scripts/resolve-skia-cves.py)** — Extracts CVE hints and candidate fixes, then checks reviewed fix ancestry against every supported line
- **[scripts/render-security-audit.py](scripts/render-security-audit.py)** — Renders JSON → standalone HTML
- **[scripts/render-security-audit-md.py](scripts/render-security-audit-md.py)** — Renders JSON → Markdown (for AI consumption)
- **[scripts/viewer.html](scripts/viewer.html)** — HTML template (Bootstrap 5)

## Workflow

1. Search GitHub issues/PRs (all deps including Skia)
2. Query Chrome Releases blog (`query-chrome-releases.py`) — see [Chrome Releases](references/chrome-releases.md)
3. Query Chromium release schedule (`query-milestone-schedule.py`) — main vs Beta heads-up + release-notes support-tier drift, see [Milestone Schedule](references/milestone-schedule.md)
4. Verify dependency versions from submodule/DEPS/headers (NOT cgmanifest.json)
5. Audit Skia core CVEs — see [Skia CVE Resolution](references/skia-cve-resolution.md)
6. Audit third-party dependency CVEs — see [Third-Party Deps](references/third-party-deps.md)
7. Query Component Governance alerts — see [CG Alerts](references/cg-alerts.md)
8. Check false positives
9. Assemble structured JSON report
10. Validate report (`validate-security-audit.py`)
11. Render HTML (`render-security-audit.py`)
12. Present markdown summary to user

---

### Step 1: Search Issues & PRs

Search dotnet/SkiaSharp open issues for:

- CVE numbers (e.g., "CVE-2024")
- Keywords: "security", "vulnerability"
- Dependency names: skia, libpng, expat, zlib, webp, harfbuzz, freetype

Search PRs in both `dotnet/SkiaSharp` and `dotnet/skia` for dependency updates already in flight.

---

### Step 2: Query Chrome Releases Blog

> 🔍 The Chrome Releases blog often discloses Skia CVEs **before NVD** processes them.
> This step provides early detection and cross-validation.

**See [references/chrome-releases.md](references/chrome-releases.md)** for full details on the
data source, script usage, and AI review instructions.

#### Run the script

```bash
python3 .agents/skills/security-audit/scripts/query-chrome-releases.py \
  --verbose --output output/ai/chrome-releases-cache.json
```

This takes ~10-30 seconds (fetches RSS feed pages). Cache is reused if < 24 hours old.

#### Two-pass review

1. **Deterministic (regex):** Read `structured_cves[]` from the JSON output. These are
   high-confidence CVEs extracted from the known blog format. Each has a CVE ID, severity,
   component, bug ID, and milestone already parsed.

2. **AI review (broad):** Scan `posts[].text_content` for anything the regex missed:
   - CVE mentions not captured by regex (format variations, line breaks)
   - Indirect Skia references ("type confusion in Rendering")
   - Wild exploitation notices (highest priority!)
   - Related component CVEs (GPU, Compositing) that may involve Skia code

#### Cross-reference with NVD (Step 5)

After the NVD query in Step 5, compare results:

| Chrome Releases | NVD | Interpretation |
|-----------------|-----|----------------|
| ✅ Found | ✅ Found | Normal — use NVD CVSS, Chrome Releases for milestone |
| ✅ Found | ❌ Not found | **Early disclosure** — NVD may be delayed. Use Chrome severity. |
| ❌ Not found | ✅ Found | Vendor bulletin CVE (Android/Huawei) — not in Chrome stable |

Set the `source` field on each CVE object: `"both"`, `"chrome_releases"`, or `"nvd"`.

---

### Step 3: Query Chromium Release Schedule (main vs Beta Heads-Up)

> 🗓️ Scheduling + channel context, **not** a security check on its own. It tells us whether `main`
> is keeping up with the Chrome Beta milestone and how much lead time remains before the next
> milestone reaches stable.

`main` is the SkiaSharp front line and tracks the Chrome **Beta** milestone; as milestones
graduate Beta → Stable → Extended stable, a `release/<major>.<M>.x` line is cut from a main that
was already on M. So "where we are" = main's milestone, and the signal that matters is
**`main_milestone >= beta_channel_milestone`**. **See
[references/milestone-schedule.md](references/milestone-schedule.md)** for the model, endpoints,
and flags.

#### Run the script

```bash
python3 .agents/skills/security-audit/scripts/query-milestone-schedule.py \
  --output output/ai/milestone-schedule-cache.json
```

This reads main's milestone + major from `scripts/VERSIONS.txt`, fetches the live channels and the
upcoming schedule, and prints prioritized heads-up alerts:

| Level | Meaning |
|-------|---------|
| 🔴 `critical` | `main < Beta` **and** a newer milestone already ships on a stable-class channel — the bump is overdue and reaching non-preview users. |
| 🟠 `urgent` | `main < Beta` — the front line is behind; bump main to the Beta milestone. |
| ❓ `unknown` | The Beta milestone couldn't be read (Chromium Dash down) — signal not evaluated. **Don't treat as OK; re-run.** |
| 🟡 `watch` | A milestone past main branches within the window — start preparing. |
| 🟢 `ok` | `main >= Beta` — front line current. |

#### Support-tier drift (release-notes `support` block)

The same run also drift-checks the release-notes **support paths** in
`scripts/infra/docs/versions.json` (two hand-maintained lists, `stable` + `preview`) against
the live channels — detection only, the fix is a manual edit of that file (spec §3.5). The
verdict is in the `support` object of the JSON (`status`: `ok` | `warn` | `drift` | `absent`)
and printed under **"Support tiers (versions.json)"**:

| `support.status` | Meaning | Audit action |
|------------------|---------|--------------|
| 🟢 `ok` | `stable` covers Chrome Stable (or Extended-stable during the promotion gap) and `preview` tracks Beta-or-newer. | None. |
| 🟡 `warn` | Plausible but worth noting (e.g. `stable` ahead of Chrome Stable, `preview` empty or trailing Beta). | Mention in the prose summary. |
| 🔴 `drift` | `stable` is behind/off-channel, or `preview` is not a real preview. | **Raise a finding** in `nextSteps`: edit `versions.json` `support` to the milestones we actually ship. |

This is a docs-grouping check, not a CVE. Investigate a `drift` verdict against the
versions actually released; do not infer that older supported lines should be removed.

#### Use the result

- **Where we are vs what's coming** — `meta.status` + the `upcoming` table answer it directly.
- Escalate Skia bump recommendations in `nextSteps` when `status == "behind"` (or a `watch`
  milestone) also carries HIGH/CRITICAL CVEs from the Chrome Releases / NVD passes; cite the
  target milestone's **stable date** as the deadline. Treat a `critical` heads-up as a finding
  even with no GitHub issue filed.
- For whether a shipped `release/*.x` line is missing a *within-milestone* Skia backport, use the
  [Skia CVE resolution](references/skia-cve-resolution.md) process (merge-base ancestry) — the
  schedule tool only covers milestone alignment.

---

### Step 4: Verify Dependency Versions

> ⚠️ **CRITICAL: Never trust `cgmanifest.json` blindly.** Always verify versions against the
> actual submodule, DEPS file, and source headers. cgmanifest.json is manually maintained
> and can drift. Report any mismatches as findings.

#### 4.1 Verify Skia milestone and upstream commit

> 🛑 **MANDATORY:** Fetching the upstream `google/skia` branch is **required**, not optional.
> Adding a git remote and fetching is read-only — it does not modify any tracked files.
> Without independent verification of the upstream merge point, the audit would trust
> cgmanifest.json circularly, defeating the purpose of verification.

```bash
# 1. Get the actual submodule commit
git submodule status externals/skia
# Output: 8c99e432... externals/skia (the dotnet/skia fork commit)

# 2. Read the REAL milestone from the source
cat externals/skia/include/core/SkMilestone.h
# Look for: #define SK_MILESTONE NNN

# 3. Find the upstream google/skia merge point
cd externals/skia
git log --oneline --merges --grep="chrome/m" -5 HEAD
# Find the merge commit that brought in chrome/mNNN

# 4. Add the upstream remote and fetch (read-only)
git remote add upstream https://github.com/google/skia.git 2>/dev/null || \
  git remote set-url upstream https://github.com/google/skia.git
git fetch upstream chrome/mNNN
git log --format="%H %s" -1 FETCH_HEAD
# This gives the independently-verified upstream_merge_commit

# 5. Confirm upstream is ancestor of our fork
git merge-base --is-ancestor FETCH_HEAD <merge-parent> && echo "VERIFIED"
```

Compare against cgmanifest.json and report mismatches:

| Field | Source of truth | cgmanifest.json field |
|-------|----------------|----------------------|
| Milestone | `SkMilestone.h` in submodule | `chrome_milestone` |
| Fork commit | `git submodule status` | git entry `commitHash` |
| Upstream commit | `git fetch upstream chrome/mNNN` tip | `upstream_merge_commit` |

#### 4.2 Verify third-party dependency versions

See **[references/third-party-deps.md](references/third-party-deps.md)** for the full table of
header files and the googlesource mirror URL pattern. In short: read pinned commit hashes
from `externals/skia/DEPS`, then fetch each dependency's version header at that commit and
parse the version string.

#### 4.3 Verify ANGLE and its submodules

ANGLE is a **separate** native component (Windows-only, for WinUI). It is NOT part of the
Skia submodule.

```bash
grep ANGLE scripts/VERSIONS.txt
# Output: ANGLE    release    chromium/NNNN
```

ANGLE has its own submodules (`third_party/zlib`, `jsoncpp`, `vulkan-deps`,
`astc-encoder/src`) that must also be tracked. See
[references/third-party-deps.md](references/third-party-deps.md#angle-and-its-submodules)
for details. Flag any missing from cgmanifest.json as a coverage gap.

#### 4.4 Build the dependency overview

The `versionVerification` array in the JSON report must include **ALL** dependencies from
ALL sources:

| Source | What to include |
|--------|----------------|
| `"Skia DEPS"` | All deps from `externals/skia/DEPS` + Skia itself |
| `"ANGLE"` | ANGLE itself (version from `VERSIONS.txt`) |
| `"ANGLE submodule"` | ANGLE's submodules (zlib, jsoncpp, vulkan-deps, astc-encoder) |
| `"GPU/Graphics"` | VulkanMemoryAllocator, SPIRV-Cross, D3D12Allocator from DEPS |
| `"Supporting"` | piex, wuffs, dng_sdk, buildtools from DEPS |

Each entry must have a `source` field and a `cgmanifestVersion` field (null if missing).
Report mismatches as findings.

---

### Step 5: Audit Skia Core CVEs

> Skia is the product, not just a dependency. Prefer false positives over missed CVEs.
> Investigate every disclosure, without a CVE-year cutoff. Milestone ordering and bug-ID
> matches are hints, not closure evidence. Unresolved findings keep their severity.

**See [references/skia-cve-resolution.md](references/skia-cve-resolution.md) for the full
process**, including:

- Paginated NVD query (`keywordSearch=Skia`) and Chrome Releases cross-reference
- Bug ID extraction from `issues.chromium.org/issues/NNNNN` references
- `git fetch upstream chrome/mNNN` + `git log --grep=<bug_id>` to find fix commits
- Run `resolve-skia-cves.py` against main and all `versions.json` supported lines
- Automatic closure from Google's fixed Chrome build (Chromium Dash → Skia commit → bug-tagged
  fixes → equivalents on each pin); fetch upstream `chrome/*` first
- Review remaining candidates and record them in the committed ledger
  `data/reviewed-fixes.json`, so future audits reuse them
- Cherry-pick feasibility test in an isolated worktree only
- Reachability through SkiaSharp C API
- Non-Chrome CVEs (Android / vendor bulletins)
- Required output fields per CVE

---

### Step 6: Audit Third-Party Dependency CVEs

For libpng, freetype, harfbuzz, libexpat, brotli, zlib, libjpeg-turbo, libwebp, ANGLE
submodules, etc.

**See [references/third-party-deps.md](references/third-party-deps.md)** for:

- Web/NVD search queries
- Version verification (DEPS commit + header files)
- Fix-commit ancestry check (`git merge-base --is-ancestor`)
- NVD version range errors (e.g., CVE-2025-27363 / FreeType)
- Known false positives (MiniZip, FreeType's bundled zlib)

---

### Step 7: Query Component Governance Alerts

CG scans Docker container images and build-time dependencies from the combined
`skiasharp-package` ADO pipeline. CG alerts are invisible to GitHub Issues and
NVD searches alone.

> 🛑 **THIS STEP TAKES 5–7 MINUTES.** The CG script queries 60+ jobs across 8+ builds. This
> is NORMAL and NON-NEGOTIABLE. Use `initial_wait: 600` (or higher). Do NOT skip, fabricate
> empty results, or write placeholder data because it's "taking too long." The validator will
> reject reports with empty `pipelines` or fabricated timestamps.

**See [references/cg-alerts.md](references/cg-alerts.md)** for:

- The one-shot query script (`scripts/query-cg-alerts.py`) — run ONCE, cache to file
- Manual `az devops` approach for debugging
- Alert categories (Alpine, Debian, npm, Rust, NuGet)
- Key Dockerfiles for fixes
- How to embed the raw `alerts` array in the report (do NOT summarize)
- CG portal and exact Build links

---

### Step 8: Check False Positives

Before flagging anything, verify the CVE actually affects SkiaSharp.
When evidence is incomplete, retain `needs_review` rather than dismissing the disclosure.
For Skia, even `false_positive` / `nvd_range_error` requires reviewed fix ancestry on all
assessed lines; platform/integration-layer assumptions alone cannot close a CVE.

**General false positives** (apply to any dependency):

- **NVD version range errors** — When a CVE claims version X is affected but the fix commit
  is already in version X's tree, classify as false positive and cite the fix commit.
- **Chrome-only rendering paths** (HTML Canvas, SVG in browser) — May not be reachable through
  the SkiaSharp C API.

**Dependency-specific false positives:**

- Skia core → see [references/skia-cve-resolution.md](references/skia-cve-resolution.md#skia-specific-false-positives)
- Third-party deps → see [references/third-party-deps.md](references/third-party-deps.md#known-third-party-false-positives)
- Full reference: [dependencies.md](../../../documentation/dev/dependencies.md#known-false-positives)

---

### Step 9: Assemble Structured JSON Report

> 🛑 **MANDATORY:** The audit MUST produce a JSON file conforming to
> [references/report-schema.md](references/report-schema.md). This is the machine-readable
> output used by dashboards and CI.

Build the JSON object with these top-level keys:

1. **`meta`** — Date, schema version, Skia commit hashes, milestone, upstream verification status
2. **`summary`** — Counts by status category, total CVEs, highest severity
3. **`versionVerification`** — One entry per dependency with DEPS commit, verified version, cgmanifest version, match boolean
4. **`findings`** — Array of finding objects sorted by priority then severity. **ONE object per dependency** (e.g., one "skia" finding containing ALL Skia CVEs regardless of status). Each has `dependency`, `status`, `cves[]`, `nonChromeCves[]`, `action`, `notes`. The `status` reflects the WORST-case status among the CVEs.
5. **`cgAlerts`** — The complete raw JSON from `query-cg-alerts.py` (full `alerts` array, do not summarize)
6. **`chromeReleases`** — Chrome Releases blog data. Transform the script's snake_case output (`cve_id`→`cveId`, `bug_id`→`bugId`, `blog_post_url`→`blogPostUrl`) into `structuredCves[]`. Also copy `blogPostUrl` onto matching CVEs in `findings[].cves[]`. See [report-schema.md](references/report-schema.md#chromereleases--chrome-releases-blog-data-optional) for the full field mapping.
7. **`nextSteps`** — Prioritized action items with severity, command, and reason

> 🛑 **COMPLETENESS REQUIREMENT:** The `findings` array MUST include **every CVE returned
> by the NVD query** (Step 1 of skia-cve-resolution.md). CVEs that are verified as already
> fixed in our tree are classified as `"already_fixed"` or `"false_positive"` — they are
> NOT dropped from the report. An audit that finds 15 CVEs in NVD but only reports 7 in the
> JSON is INCOMPLETE and will fail review. The total CVE count in `summary.totalCves` must
> match the number of CVE objects across all findings.

> 🛑 **ONE FINDING PER DEPENDENCY:** Do NOT create multiple finding objects for the same
> dependency. All CVEs for "skia" go in ONE finding. All CVEs for "libpng" go in ONE
> finding. Use each CVE's `assessment` field to distinguish affected/fixed/false_positive.
> The finding's top-level `status` reflects the worst-case among its CVEs (e.g., if 3 CVEs
> are already_fixed but 2 are needs_attention, the finding status is `"needs_attention"`).

Save as `output/ai/security-audit-{date}.json`.
Run the Skia resolver on the assembled report (see its reference for complete commands),
then validate/render the resolved JSON. Preserve `meta.skiaLines`, each CVE's `lines`,
candidate matches and reviewed-fix evidence. The summary counts unique CVE IDs; the
headline highest severity covers only unresolved all-platform CVEs and CG alerts, never
closed CVEs. Give the ANGLE finding `platforms: ["winui-angle", "uwp-angle"]` so it is
reported separately. Add other Chrome components as findings only when their bug ID is in
Skia or ANGLE history; count the rest in `chromeReleases.notAssessed`. Keep `nextSteps`
a short prioritized action list.

---

### Step 10: Validate Report

> 🛑 **MANDATORY:** Always validate before rendering. Fix any errors reported.

```bash
python3 .agents/skills/security-audit/scripts/validate-security-audit.py \
  output/ai/security-audit-{date}.json
```

Exit codes: `0` = valid, `1` = fixable errors (fix and retry), `2` = fatal.
Warnings are informational — errors must be fixed before proceeding.

---

### Step 11: Render HTML + Markdown Reports

> 🛑 **MANDATORY:** Always generate both reports.

```bash
python3 .agents/skills/security-audit/scripts/render-security-audit.py \
  output/ai/security-audit-{date}.json

python3 .agents/skills/security-audit/scripts/render-security-audit-md.py \
  output/ai/security-audit-{date}.json
```

This produces:
- **HTML** — Self-contained dashboard (Bootstrap 5) for human review
- **Markdown** — Comprehensive report for AI consumption and action suggestions

The HTML renders:

- Summary cards: open CVEs by severity/tier (all platforms vs platform-scoped), closed count, CG alerts, and a separate component-status row
- Collapsible findings with CVE tables, severity badges, NVD links; current tier first, legacy and unresolvable tiers collapsed
- Per-line Skia exposure only for CVEs that differ between lines, and a collapsed "verified fixed (historical)" group without headline CVSS
- Chrome Releases blog section with above-milestone CVEs by component
- Version verification table with match/mismatch indicators
- Skia upstream verification details with commit links
- Prioritized next steps with severity-coded borders

Present the output path to the user:

```
✅ security-audit-2026-04-10.html (45 KB)
   m132 • 2026-04-10 • 12 CVEs • Highest: HIGH
   🔴 3 attention · 🆕 2 undiscovered · ⚪ 4 FP · ✅ 5 clean
```

---

### Step 12: Present Summary to User

The Markdown report was already generated in Step 11. Present a brief summary in the
conversation pointing to the generated files:

```
✅ Reports generated:
   • output/ai/security-audit-{date}.json (structured data)
   • output/ai/security-audit-{date}.html (interactive dashboard)
   • output/ai/security-audit-{date}.md  (full markdown for AI review)

   m147 • 2026-05-29 • 102 CVEs • Highest: CRITICAL
   🔴 0 attention · 🆕 0 undiscovered · ⚪ 1 FP · ✅ 6 clean
   📰 Chrome Releases: 146 Skia-relevant CVEs (16 above current milestone)
```

Then highlight the **top actionable items** from the report:
- Any `needs_attention` or `undiscovered` findings
- Chrome Releases CVEs above our current milestone (especially Skia/ANGLE)
- 🔴/🟠 release heads-up (Step 3) — `main` behind the Beta milestone, or a milestone branching/going stable soon
- 🔴 support-tier drift (Step 3) — `versions.json` `support` block out of date with the live Chrome channels
- Critical/High CG alerts

#### Report quality rules

These rules apply to the JSON assembly (Step 9) and are enforced by the renderers:

1. **Skia bump recommendations must target the highest-severity CVE**, not the lowest. If
   there are HIGH CVEs at m146 and a MEDIUM at m133, recommend m146 as the target.
2. **Don't include already-closed GitHub issues** unless directly relevant to an open
   vulnerability.
3. **CVEs with NVD version range errors** go in the ⚪ false positive section with the fix
   commit as evidence — not in findings with a "but it's actually fixed" note.
4. **CVEs without a CVSS score** should use the vendor severity rating (e.g., Chromium
   "High" → HIGH), keep `cvss: null`, and note that the official CVSS is pending.
5. **"Undiscovered"** means a CVE found proactively by the audit (via NVD/web search) that
   has no corresponding user-filed GitHub issue. It does NOT mean the CVE is unknown to the
   world.

---

## Handoff

After audit, use the `native-dependency-update` skill to act on findings:

- "Merge PR #3458"
- "Update libwebp to 1.6.0"
- "Bump libpng to fix CVE-2024-XXXXX"

For Skia core CVEs, the fix typically requires merging a newer upstream milestone into the
fork (or cherry-picking specific fix commits, per the resolution pipeline). This is a
significant undertaking — flag it in the report with the milestone gap and the list of
required commits.

For CG container alerts, the fix is updating Dockerfiles under
`scripts/infra/native/linux/docker/`. This does not require a Skia submodule update — only
Docker image rebuilds.
