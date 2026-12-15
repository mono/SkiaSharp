# Tracing a hot call across the native boundary (managed → P/Invoke → C shim)

A SkiaSharp call's cost is not only the managed wrapper. The repo also owns the **C shim**
(`externals/skia/src/c/**`, `externals/skia/include/c/**` in the `mono/skia` fork) that sits between
the generated P/Invoke and upstream Skia. Waste can live on either side of the boundary, and a scan
that stops at `SkiaApi.sk_*` cannot see half of it. This reference is a **read-only discovery**
checklist. It widens what you may *find*; it does not widen what you may *change* (see
[Disposition](#disposition)).

## When to trace

Trace a call end-to-end when the managed code on a plausible hot path:

- calls a P/Invoke that returns or fills an **aggregate** (struct, out-params, multiple handles),
  and the caller uses only part of it;
- converts a native result into managed objects (`ToManaged`, `GetObject`, wrapper construction)
  before deciding what it needs;
- is a thin forwarder whose real cost is whatever the shim does.

One bounded trace per candidate is enough. Do not sweep the whole shim.

## How to read the shim (no checkout, no build)

The agentic runner does not check out the submodule, and its `gh` CLI has no token, so `gh api`
cannot read `mono/skia` there. `mono/skia` is public, so an anonymous, shallow, sparse `git` fetch
of the pinned commit works anywhere `github.com` is reachable (a few MB, a few seconds):

```bash
SKIA_SHA=$(git ls-tree HEAD externals/skia | awk '{print $3}')
SHIM=/tmp/skia-shim
git init -q "$SHIM" && git -C "$SHIM" remote add origin https://github.com/mono/skia
git -C "$SHIM" sparse-checkout set --no-cone '/src/c/' '/include/c/'
GIT_TERMINAL_PROMPT=0 git -C "$SHIM" fetch -q --depth=1 --filter=blob:none origin "$SKIA_SHA"
git -C "$SHIM" checkout -q FETCH_HEAD
# Need an upstream type to settle ownership? Add only that directory; blobs are fetched lazily.
git -C "$SHIM" sparse-checkout add '/include/core/'
```

Then `grep -n`/`sed -n` in `$SHIM` to read only the functions on your path. Cite paths as
`externals/skia/<path>:<line>` at `$SKIA_SHA`. Never build from this tree; it is for reading only.

Follow the chain: managed wrapper → generated declaration (read-only) → shim entry point → shim
conversion helpers → the upstream accessor/type it touches (only as far as needed to know its
ownership semantics: does it return a reference or a copy; does the type hold `sk_sp`, containers,
or other members with nontrivial copy). Cite every hop as `path:line` at the pinned SHA. If any hop
cannot be fetched, record the trace as **incomplete**, not as "nothing found".

## What to look for

Record, for the traced call:

| Question | Waste it reveals |
|---|---|
| Which outputs/fields does the hot caller actually consume? | Work done to produce **unused outputs** — on either side |
| Is an **owned** output (a ref, an allocation, a wrapper) produced and then discarded or immediately released? | Avoidable refcount churn, wrapper lookup/creation, registry traffic |
| Does the shim copy a C++ value whose members carry ownership (`sk_sp`, containers, strings) — by-value parameters, return-by-value of a referenced object, copying out of a `const&` accessor? | A **temporary ownership copy**: ref/unref or allocate/free per call that a reference would avoid |
| Is the same conversion, lookup, or native call repeated on one path (managed and native side combined)? | **Redundant conversion** across the boundary |
| Is an aggregate materialized to answer a scalar question? | Prefer a narrower path that skips unused work over caching the aggregate |

Prefer *not doing unused work* to *caching its result*: elimination has no invalidation invariant.
If caching is still the answer, the four preconditions in
[hot-paths/handles-and-collections.md](hot-paths/handles-and-collections.md) still apply.

## Ownership ledger (required before calling anything waste)

For each ref/allocation on the path, write one line: who creates it, who receives it, who releases
it, and whether the caller needs it. Only an entry that is created and released **without** any
consumer needing it is waste.

**Do not flag intentional ownership transfer.** A shim that does `ref…().release()` (or
`sk_ref_sp(...).release()`, or returns a new owned object) to hand an owning reference across the C
ABI to a caller that adopts it is the contract, not overhead. Likewise `std::move` into a factory,
a by-value `sk_sp` sink parameter that is moved from, or a copy required because the source is a
temporary or may be mutated. The question is always "does someone consume this ownership?" — not
"is there a ref here?".

## Disposition

| Where the waste is | What you may do |
|---|---|
| Managed wrapper (`binding/**`, `source/**`) | Normal autonomous path: two proofs against pre-built natives, then issue + PR. A managed fix that skips unused native outputs must still release any ownership it received (ledger). |
| Our C shim only | **Discovery only.** Pre-built natives cannot measure or validate a shim change, and the agentic runner cannot build natives. Report a hypothesis (see below); never edit `externals/skia/**` or claim a measured native speedup. |
| Upstream Skia internals | Out of scope; mention only if it explains a cost you measured. |
| Both | Fix and prove the managed part on its own merits; report the shim part separately. |

A shim-only hypothesis is filed as an **issue alone**, framed as unvalidated: the pinned SHA, the
cited trace, the ownership ledger, the proposed change and why it preserves the C ABI and ownership
contract, and what a maintainer must do to validate it (source-build old and new natives with
`dotnet cake --target=externals-{platform}`, confirm which binary the benchmark loaded, run the
behaviour/ownership tests). It carries no benchmark numbers unless you actually measured them. A
change to a public `sk_*` signature is an ABI change and needs a new entry point, not an edit.
