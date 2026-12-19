# SkiaSharp agentic workflow conventions

## Durable outputs (`aw-data`)

Do not rely on the compiler-generated `agent` artifact for data you need after a run. Its file
list is owned by gh-aw and changes between compiler versions (v1.0.1 stopped uploading
`/tmp/gh-aw/agent/`).

- The agent writes durable outputs to `/tmp/gh-aw/outputs/<data-key>/`, not the workspace. gh-aw
  redacts secrets and removes symlinks only under `/tmp/gh-aw`.
- Keep scratch files under `/tmp/gh-aw/agent/`; that is also where the step-summary symlink lives.
- Add `imports: [shared/aw-data.md]` to the workflow. Its post-steps upload the regular files in
  `/tmp/gh-aw/outputs/` as `aw-data-${{ github.run_attempt }}`, laid out as
  `<data-key>/...`, and fail if there are none.
- Plain (non-agentic) workflows upload the same attempt-specific artifact layout directly (see
  `track-benchmarks.yml` and `track-artifact-sizes.yml`).
- To persist a key to the `aw-data` branch, add the workflow's registered name to the `workflow_run`
  trigger, map its repository-relative workflow file path to its key, and map the key to its
  uploading job in `persist-aw-data.yml`. Persistence checks the exact workflow attempt and
  downloads its artifact ID before copying `<data-key>/` unchanged by default.
  A key that needs an index maps to one standalone script under `.github/scripts/` that accepts the
  branch directory and `--incoming <artifact-directory>`, imports the reports, and rebuilds the
  index before the single commit. Keep report schema validation and PR comments in the producer.
  Use the run's `path`, not its `name`, for routing:
  GitHub can return a dynamic run title as `name`. Automatic persistence reads only
  `aw-data/<data-key>/` from successful `main` runs and fails if that is missing (runs whose
  producer job did not succeed are skipped).
- For outputs produced exclusively by a trusted post-step, stage and upload the same layout
  from a fresh runner directory outside the agent's mounts (see `review-skia-sync.md`).
  A pre-activation gate can skip the agent job when there is nothing to produce.
