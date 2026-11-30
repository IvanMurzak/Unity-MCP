"""Crash sweep of RQL over every public engine type. See AGENTS.md here. Stdlib only, Windows.

    python tests/rql-sweep/sweep.py --unity C:/UnityEditor/6000.6.7f1/Editor/Unity.exe --env editor --work C:/wt/work/sweep

--env editor | mono | il2cpp (release players built by this script). --phase members (default) | model (only the member
tables, of internal types too). --filter <regex> limits the types ("Assembly|Namespace.Type"). --dlls <folder> replaces
DLLs of Assets/Plugins/NuGet in the scratch project, e.g. with a locally built RQL.
The report (report.json, findings.tsv) is in <work>/<version>/out/<env>-<phase>.
"""
from __future__ import annotations

import argparse
import collections
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / 'commands'))
import extensions  # noqa: E402

HANG_SECONDS = 120
START_SECONDS = 1800  # the first import of a project
WHOLE = ('query', 'present', 'presentArray', 'presentList', 'presentClass', 'recurse', 'json')


def prepare(unity: Path, work: Path, dlls):
    """A scratch copy of the repo's test project of that Unity version, with every extension and this folder."""
    version = unity.parents[1].name
    project = work / version / 'project'
    source = ROOT / 'Unity-Tests' / version
    if not (project / 'Packages/manifest.json').exists():
        shutil.copytree(source, project, ignore=shutil.ignore_patterns('Library', 'Temp', 'Logs', 'obj'))
        extensions.prepare(project)
        manifest = project / 'Packages/manifest.json'
        data = extensions.read(manifest)
        data['dependencies'][extensions.CORE] = 'file:' + (ROOT / extensions.CORE_PACKAGE).as_posix()
        data['testables'] = []  # no test assemblies in the sweep
        extensions.write(manifest, data)
    for part in ('Runtime', 'Editor'):
        shutil.copytree(HERE / part, project / 'Assets/RqlSweep' / part, dirs_exist_ok=True)
    modules = sorted(p.stem for p in (unity.parent / 'Data/Managed/UnityEngine').glob('UnityEngine.*Module.dll'))
    (project / 'Assets/RqlSweep/link.xml').write_text('<linker>\n' + ''.join(
        f'  <assembly fullname="{m}" preserve="all" ignoreIfMissing="1"/>\n' for m in [*modules, 'UnityEngine.UI', 'Unity.InputSystem',
        'Unity.TextMeshPro', 'Unity.Cinemachine', 'Unity.Splines', 'Unity.Timeline', 'Unity.AI.Navigation', 'Unity.ProBuilder', 'Unity.Mathematics',
        'Unity.2D.Tilemap.Extras', 'UnityMcp.RqlSweep']) + '</linker>\n')
    if dlls:
        for dll in Path(dlls).glob('*.dll'):
            target = project / 'Assets/Plugins/NuGet' / dll.name
            if not target.exists():
                raise SystemExit(f'{target} does not exist: not a DLL of the project')
            shutil.copyfile(dll, target)
    return version, project


def kill(process):
    subprocess.run(['taskkill', '/PID', str(process.pid), '/T', '/F'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    process.wait()


def build(unity, project, out, backend):
    player = out / 'player' / 'sweep.exe'
    env = dict(os.environ, RQL_SWEEP_BACKEND=backend, RQL_SWEEP_PLAYER=str(player))
    log = out / 'build.log'
    code = subprocess.run([str(unity), '-batchmode', '-projectPath', str(project), '-executeMethod', 'UnityMcp.RqlSweep.RqlSweepEditor.Build',
                           '-logFile', str(log)], env=env).returncode
    if code or not player.exists():
        raise SystemExit(f'player build failed ({code}): {log}')
    return player


def last_operation(journal: Path):
    """The operation that was running and whether the sweep is done. A truncated last line counts."""
    last, done, started = None, False, False
    for line in journal.read_text(encoding='utf-8', errors='replace').split('\n'):
        cells = line.split('\t')
        if cells[0] == 'START':
            last, done, started = None, False, True
        elif cells[0] == 'B' and len(cells) >= 4:
            last = cells[1:4]
        elif cells[0] == 'DONE':
            done = True
    return last, done, started


def crashed(log: Path):
    if not log.exists():
        return False
    with log.open('rb') as f:
        f.seek(max(0, log.stat().st_size - 200_000))
        tail = f.read()
        return any(mark in tail for mark in (b'Crash!!!', b'Native Crash Reporting', b'Received signal SIG'))


def crash_stack(log: Path):
    text = log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''
    at = max(text.rfind('Native Crash Reporting'), text.rfind('Crash!!!'), text.rfind('OUTPUTTING STACK TRACE'))
    return text[at:at + 4000] if at >= 0 else text[-600:]


def sweep(command, out: Path, env):
    journal, skip, crashes = out / 'journal.tsv', out / 'skip.txt', []
    for name in (journal, skip):
        name.unlink(missing_ok=True)
    shutil.rmtree(out / 'crashes', ignore_errors=True)
    (out / 'crashes').mkdir()
    start, run = '', 0
    while True:
        run += 1
        log = out / f'run{run}.log'
        size_before = journal.stat().st_size if journal.exists() else 0
        process = subprocess.Popen([*command, '-logFile', str(log)], env=dict(env, RQL_SWEEP_DIR=str(out), RQL_SWEEP_START=start))
        # To stop a sweep by hand: these processes (with their children) and no others.
        (out / 'pids.txt').write_text(f'{os.getpid()} {process.pid}')
        size, moved, kind = size_before, time.time(), None
        while process.poll() is None:
            time.sleep(0.5)
            # The crash handler keeps a dead process open for minutes.
            if kind is None and time.time() - moved > 5 and crashed(log):
                kind = 'crash'
                kill(process)
                break
            now = journal.stat().st_size if journal.exists() else 0
            if now != size:
                size, moved = now, time.time()
            elif time.time() - moved > (HANG_SECONDS if size > size_before else START_SECONDS):
                kind = 'hang'
                kill(process)
        # A crash reporter may outlive the process it reports.
        if size == size_before and kind is None:
            raise SystemExit(f'run {run} never started the sweep (exit {process.returncode}): {log}')
        last, done, _ = last_operation(journal)
        if done:
            (out / 'pids.txt').unlink()
            return crashes, run
        if last is None:
            raise SystemExit(f'run {run} ended before its first operation: {log}')
        kind = kind or 'crash'
        crash = {'kind': kind, 'type': last[0], 'op': last[1], 'member': last[2], 'exit': process.returncode, 'run': run, 'stack': crash_stack(log)}
        crashes.append(crash)
        (out / 'crashes' / f'{len(crashes):03}.json').write_text(json.dumps(crash, indent=1), encoding='utf-8')
        print(f'{kind}: {last} (exit {process.returncode})', flush=True)
        with skip.open('a', encoding='utf-8') as f:
            # One member breaks every whole-value operation the same way: the single reads that follow name it.
            for op in WHOLE if last[1] in WHOLE else [last[1]]:
                f.write('\t'.join([last[0], op, last[2]]) + '\n')
        # A nested value ("Type@Owner.member") is swept again with its owner.
        start = last[0].split('@')[1] if '@' in last[0] else last[0]
        if '@' in last[0]:
            types = re.match(r'(.+\|.+)\.[^.]+$', start)
            start = types.group(1) if types else start
        if len(crashes) > 400:
            raise SystemExit('more than 400 crashes')


def report(out: Path, crashes, runs):
    ops, instances, types, members = set(), {}, set(), set()
    findings = {}
    by_op = collections.Counter()
    for line in (out / 'journal.tsv').read_text(encoding='utf-8', errors='replace').split('\n'):
        c = line.rstrip('\r').split('\t')
        if c[0] == 'B' and len(c) >= 4 and tuple(c[1:4]) not in ops:
            ops.add(tuple(c[1:4]))
            by_op[c[2]] += 1
            types.add(c[1])
            if c[3]:
                members.add((c[1], c[3]))
        elif c[0] == 'E' and len(c) >= 5:
            findings[tuple(c[1:4])] = c[4]
        elif c[0] == 'I' and len(c) >= 3:
            instances[c[1]] = c[2]
    with (out / 'findings.tsv').open('w', encoding='utf-8', newline='\n') as f:
        for key in sorted(findings):
            f.write('\t'.join([*key, findings[key]]) + '\n')
    kinds = collections.Counter()
    for text in findings.values():
        for word in ('EXC ', 'ERR ', 'THREW ', 'LOG ', 'ADDED ', 'DIRTIED', 'SLOW ', 'REFUSED ', 'NOTSHOWN', 'NOINSTANCE'):
            if word in text:
                kinds[word.strip()] += 1
    data = {'types': len(types), 'instances': len(instances), 'instanceKinds': dict(collections.Counter(instances.values())), 'members': len(members),
            'operations': len(ops), 'byOperation': dict(by_op), 'findings': dict(kinds), 'crashes': sum(c['kind'] == 'crash' for c in crashes),
            'hangs': sum(c['kind'] == 'hang' for c in crashes), 'processes': runs, 'stops': [{k: c[k] for k in ('kind', 'type', 'op', 'member')} for c in crashes]}
    (out / 'report.json').write_text(json.dumps(data, indent=1), encoding='utf-8')
    print(json.dumps(data, indent=1))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--unity', required=True, type=Path)
    parser.add_argument('--env', choices=('editor', 'mono', 'il2cpp'), default='editor')
    parser.add_argument('--phase', choices=('members', 'model'), default='members')
    parser.add_argument('--work', required=True, type=Path, help='scratch folder (a few GB per Unity version)')
    parser.add_argument('--filter', default='')
    parser.add_argument('--dlls')
    parser.add_argument('--keep-player', action='store_true', help='sweep the player an earlier run built')
    args = parser.parse_args()
    version, project = prepare(args.unity, args.work.resolve(), args.dlls)
    out = args.work.resolve() / version / 'out' / f'{args.env}-{args.phase}'
    out.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ, RQL_SWEEP_PHASE=args.phase, RQL_SWEEP_FILTER=args.filter)
    if args.env == 'editor':
        command = [str(args.unity), '-batchmode', '-projectPath', str(project), '-executeMethod', 'UnityMcp.RqlSweep.RqlSweepEditor.Run']
    else:
        player = out / 'player' / 'sweep.exe'
        if not (args.keep_player and player.exists()):
            player = build(args.unity, project, out, args.env)
        command = [str(player), '-batchmode']
    crashes, runs = sweep(command, out, env)
    report(out, crashes, runs)
    return 1 if crashes else 0


if __name__ == '__main__':
    sys.exit(main())
