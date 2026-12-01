# tests/rql-sweep/

Crash sweep of RQL: every public type of the engine's assemblies and of the packages the extensions cover, member by
member (read, write its own value, write a default value), and as a whole (describe, query, tool argument, tool result
bare / in an array / a list / a class, recurse, `rql-schema`, prompt JSON). On demand, not in CI (an hour per editor);
the rules it led to have always-on tests in `Tests/Runtime/RqlMemberSafetyTests.cs`.

```bash
python tests/rql-sweep/sweep.py --unity C:/UnityEditor/6000.6.7f1/Editor/Unity.exe --env editor --work C:/wt/work/sweep
```

`--env mono` / `il2cpp` build a release player and sweep the runtime engine in it; `--phase model` builds only the member
tables, of every loaded type (internal ones too); `--filter <regex>` narrows; `--dlls <folder>` tries a local RQL build.

- Each operation is written to `journal.tsv` BEFORE it runs. When the process ends or stops moving (2 minutes), the last
  line names what did it (`T`: the engine's loop after that type; 200 ms of types run in one loop); the operation goes to `skip.txt` and a new process continues there. `crashes/` has the stacks.
- The editor's project is a scratch copy, but it uses this checkout's packages: opening them with another Unity version
  may rewrite `.meta` files, so do not run it from a checkout with unrelated work, and revert such changes.
- Editor windows and tools are created and read, not written; still, Unity keeps their state in the user's EditorPrefs,
  which all projects share. Export their registry key first if that matters.
- The first start of a project recompiles its scripts in between (the plugin's resolver syncs the defines) and the domain
  reloads: the sweep goes on after it (`RELOAD` in the journal, `reloads` in the report). A stop named `shutdown` came
  after the last type.
- To stop it: the two process ids in `<out>/pids.txt`, with their children, and nothing else.
- `findings.tsv`: what each operation logged (`LOG`: error logs), threw (`THREW`: a getter, `EXC`: out of RQL), left
  behind (`ADDED` objects, `DIRTIED`), took (`SLOW`) or showed (`LONG`: the characters of a result over 20 000). `(asset)` after an added object: an existing asset was loaded.
