---
# Publishes an agentic workflow's durable outputs as an attempt-specific artifact.
#
# Convention: the agent writes durable outputs to /tmp/gh-aw/outputs/<data-key>/.
# gh-aw redacts secrets and deletes symlinks under /tmp/gh-aw before these post-steps
# run, and `find -type f` neither follows nor returns symlinks, so only regular files
# from that directory reach the artifact. The artifact root is <data-key>/, which is
# what persist-aw-data.yml reads. Keep /tmp/gh-aw/agent/ for scratch files.
post-steps:
  - name: Stage agent outputs for aw-data
    run: |
      set -euo pipefail
      mkdir -p "$RUNNER_TEMP/aw-data"
      cd /tmp/gh-aw/outputs
      find . -type f -exec cp --parents -t "$RUNNER_TEMP/aw-data" {} +
  - name: Upload aw-data artifact
    uses: actions/upload-artifact@v7.0.2
    with:
      name: aw-data-${{ github.run_attempt }}
      path: ${{ runner.temp }}/aw-data
      if-no-files-found: error
---
