# Updating the .NET Version

SkiaSharp ships full platform support for two .NET majors at a time, set by
`TFMCurrent` and `TFMPrevious` in `source/SkiaSharp.Build.props`. A .NET
update moves that window forward one release: the new major becomes current,
the current major becomes previous, and the old previous major is dropped.

The update is automated by the [`update-dotnet`](../../.agents/skills/update-dotnet/SKILL.md)
agent skill:

```text
/update-dotnet 12
```

The skill looks up the toolchain versions from the new SDK and stops for the
maintainer decisions (Tizen, Uno, macOS agent image). It then inventories every
version reference, edits in dependency order, and validates in public and
internal CI.

## Doing it by hand

Everything the skill knows is in plain Markdown, so you can follow it yourself:

- [SKILL.md](../../.agents/skills/update-dotnet/SKILL.md) — the phases, checkpoints
  and the internal CI commands.
- [references/guide.md](../../.agents/skills/update-dotnet/references/guide.md) —
  what changes and why, with snippets, the inputs table and the known failure
  modes from previous updates.

To list every hard-coded reference to the current and previous majors, plus the
toolchain files to review:

```bash
python3 .agents/skills/update-dotnet/scripts/find-dotnet-references.py 11 10
```

After an update, add anything new you learned to `references/guide.md`, so the
next one goes faster.
