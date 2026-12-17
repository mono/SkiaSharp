"""Audit Skia DEPS pins: base vs PR head, annotated with the upstream pin.

Every added, removed or changed dependency needs review because the fork may
pin revisions ahead of upstream.
"""
import ast
from pathlib import Path

from common import eprint, git, report_section, section


def _evaluate(node, variables):
    """Evaluate DEPS literals, ``Var()`` lookups and string concatenation without exec."""
    if isinstance(node, ast.Call) and isinstance(node.func, ast.Name) and node.func.id == "Var" \
            and len(node.args) == 1:
        return variables[ast.literal_eval(node.args[0])]
    if isinstance(node, ast.BinOp) and isinstance(node.op, ast.Add):
        return _evaluate(node.left, variables) + _evaluate(node.right, variables)
    if isinstance(node, ast.Dict):
        return {_evaluate(k, variables): _evaluate(v, variables) for k, v in zip(node.keys, node.values)}
    if isinstance(node, (ast.List, ast.Tuple)):
        return [_evaluate(item, variables) for item in node.elts]
    return ast.literal_eval(node)


def _assignment(tree, name, variables):
    for node in tree.body:
        if isinstance(node, ast.Assign) and any(
                isinstance(target, ast.Name) and target.id == name for target in node.targets):
            return _evaluate(node.value, variables)
    raise ValueError(f"DEPS has no '{name}' assignment")


def parse_deps(content):
    """Return ``{short name: {url, revision, path}}`` for every Git and CIPD dependency."""
    tree = ast.parse(content)
    variables = _assignment(tree, "vars", {})
    result = {}
    for path, value in _assignment(tree, "deps", variables).items():
        if isinstance(value, dict) and value.get("dep_type") == "cipd":
            packages = value["packages"]
            url = "cipd:" + ",".join(package["package"] for package in packages)
            revision = ",".join(package["version"] for package in packages)
        else:
            spec = value if isinstance(value, str) else value["url"]
            url, _, revision = spec.rpartition("@") if "@" in spec else (spec, "", "")
        name = path.rstrip("/").rsplit("/", 1)[-1]
        if name in result:
            raise ValueError(f"DEPS entries {result[name]['path']} and {path} share the name '{name}'")
        result[name] = {"url": url.strip(), "revision": revision.strip(), "path": path}
    return result


def run_check(skia_root, base_sha, pr_head, upstream_sha, output_dir):
    eprint("▸ DEPS audit")
    deps = {}
    for label, ref in (("base", base_sha), ("head", pr_head), ("upstream", upstream_sha)):
        content = git(["show", f"{ref}:DEPS"], skia_root)
        Path(output_dir, f"DEPS-{label}").write_text(content)
        deps[label] = parse_deps(content)
    base, head, upstream = deps["base"], deps["head"], deps["upstream"]
    eprint(f"  Base deps: {len(base)} | Head deps: {len(head)} | Upstream deps: {len(upstream)}")

    added, removed, changed, unchanged = [], [], [], 0
    for name in sorted(base.keys() | head.keys()):
        old, new, pin = base.get(name), head.get(name), upstream.get(name)
        if old is None:
            entry = {"name": name, "url": new["url"], "revision": new["revision"]}
            if pin:
                entry |= {"upstreamRevision": pin["revision"], "matchesUpstream": new["revision"] == pin["revision"]}
            added.append(entry)
        elif new is None:
            removed.append({"name": name, "url": old["url"], "revision": old["revision"]})
        elif (old["url"], old["revision"]) != (new["url"], new["revision"]):
            entry = {"name": name, "oldUrl": old["url"], "oldRevision": old["revision"],
                     "newUrl": new["url"], "newRevision": new["revision"]}
            if pin:
                entry["upstreamRevision"] = pin["revision"]
            changed.append(entry)
        else:
            unchanged += 1

    result = section(unchanged, added=added, removed=removed, changed=changed)

    def describe(item):
        if "oldRevision" in item:
            return f"{item['name']}: {item['oldRevision']} → {item['newRevision']}"
        return f"{item['name']}: {item['url']}@{item['revision']}"

    report_section("DEPS audit", result, describe)
    return result
