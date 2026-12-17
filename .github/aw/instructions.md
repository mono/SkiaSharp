# SkiaSharp agentic workflow conventions

## Durable outputs (`aw-data`)

Do not rely on the compiler-generated `agent` artifact for data you need after a run. Its file
list is owned by gh-aw and changes between compiler versions (v1.0.1 stopped uploading
`/tmp/gh-aw/agent/`).

- The agent writes durable outputs to `/tmp/gh-aw/outputs/<data-key>/`, not the workspace. gh-aw
  redacts secrets and removes symlinks only under `/tmp/gh-aw`.
- Keep scratch files under `/tmp/gh-aw/agent/`; that is also where the step-summary symlink lives.
- Add `imports: [shared/aw-data.md]` to the workflow. Its post-steps upload the regular files in
  `/tmp/gh-aw/outputs/` as the `aw-data` artifact, laid out as `<data-key>/...`, and fail if
  there are none.
- Plain (non-agentic) workflows upload the same `aw-data` artifact layout directly (see
  `track-benchmarks.yml` and `track-artifact-sizes.yml`).
- To persist a key to the `aw-data` branch, map the workflow name to its key, and the key to its uploading job, in
  `persist-aw-data.yml`. It reads only `aw-data/<data-key>/` from successful `main` runs and
  fails if that is missing (runs whose producer job did not succeed are skipped).
