#!/usr/bin/env python3
"""Build and execute the same opt-in C# probe in isolated detached worktrees.
No product edits, no test suite, no pushes. Python standard library only.
"""
import argparse, hashlib, json, pathlib, shutil, subprocess, tempfile, sys

HERE=pathlib.Path(__file__).resolve().parent
REVISIONS=[('block1','498148978f5ca856761c97f291cf203344596785',''),
           ('block2c','4972ce3f71668fdc3d502971153c42bc09f6ab14','FULL_RESULTANTS'),
           ('current','647a49a451ce93cbfcc35fddf8d3bc10e4e0c4b7','FULL_RESULTANTS;CURRENT')]
BOUNDARIES=[f'near-{what}-{p}' for p in (10,20,30,40,52) for what in ('shear','moment')]

def git(repo,*args):
    return subprocess.check_output(['git','-C',str(repo),*args],text=True).strip()

def run(cmd,cwd,log,timeout):
    with log.open('w') as f:
        p=subprocess.run(cmd,cwd=cwd,stdout=f,stderr=subprocess.STDOUT,timeout=timeout)
    if p.returncode:
        raise RuntimeError(f'Command failed ({p.returncode}); see {log.name}')

def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--repo',type=pathlib.Path,required=True,help='Existing SpanDraft checkout; not modified')
    ap.add_argument('--output',type=pathlib.Path,required=True,help='New local output directory (must not exist)')
    ap.add_argument('--smoke',action='store_true',help='Compile + 2 samples, not acceptance')
    ap.add_argument('--candidate',default=REVISIONS[-1][1],help='Explicit later commit, with current API')
    args=ap.parse_args(); repo=args.repo.resolve(); out=args.output.resolve()
    if not shutil.which('dotnet'): raise RuntimeError('.NET 10 SDK required')
    if not shutil.which('git'): raise RuntimeError('git required')
    revs=REVISIONS[:2]+[('current',git(repo,'rev-parse',args.candidate+'^{commit}'),REVISIONS[-1][2])]
    for _,rev,_ in revs:
        if git(repo,'rev-parse',rev+'^{commit}')!=rev: raise RuntimeError('Missing revision '+rev)
    out.mkdir(parents=True,exist_ok=False)
    manifest={'protocol':1,'revisions':{name:rev for name,rev,_ in revs},'smoke':args.smoke,
              'sdk':subprocess.check_output(['dotnet','--version'],text=True,cwd=repo).strip(),
              'probeSha256':{p:hashlib.sha256((HERE/p).read_bytes()).hexdigest() for p in ('Probe.csproj','Program.cs','run.py','summarize.py')},
              'rounds':1 if args.smoke else 3,'warmup':1 if args.smoke else 8,'iterationsPerRound':2 if args.smoke else 20,
              'boundaryTimeoutSeconds':90,'acceptanceTimeoutSeconds':300}
    (out/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
    worktrees=[]; dirs={}; dlls={}
    # No existing worktree is ever removed. All created dirs live under a fresh unique temporary root.
    root=pathlib.Path(tempfile.mkdtemp(prefix='spandraft-dev96-2d2-'))
    try:
        for name,rev,constants in revs:
            wt=root/name
            print(f'Build {name}: {rev[:7]}',flush=True)
            run(['git','-C',str(repo),'worktree','add','--detach',str(wt),rev],repo,out/f'worktree-{name}.log',120)
            worktrees.append(wt); dirs[name]=wt
            src=wt/'dev96-perf-probe'; src.mkdir()
            shutil.copyfile(HERE/'Program.cs',src/'Program.cs')
            # Set the constants in the temporary project only (avoid MSBuild command-line semicolon parsing).
            project=(HERE/'Probe.csproj').read_text().replace('</PropertyGroup>',f'  <DefineConstants>$(DefineConstants);{constants}</DefineConstants>\n  </PropertyGroup>')
            (src/'Probe.csproj').write_text(project)
            run(['dotnet','build',str(src/'Probe.csproj'),'-c','Release','--nologo'],wt,out/f'build-{name}.log',600)
            dll=src/'bin/Release/net10.0/SpanDraft.Numerics.Tests.dll'
            if not dll.is_file(): raise RuntimeError('Expected probe assembly was not built')
            dlls[name]=dll
        def probe(name,mode,filter,filename,warm,count,timeout):
            dst=out/(filename+'.json')
            run(['dotnet',str(dlls[name]),mode,str(dst),str(warm),str(count),filter],dirs[name],out/(filename+'.log'),timeout)
            if not dst.is_file(): raise RuntimeError('Probe did not write '+dst.name)
        # The comparison rounds are separate processes. Cyclic order balances position/order effects.
        names=[x[0] for x in revs]
        for k in range(manifest['rounds']):
            for name in names[k:]+names[:k]:
                print(f'Measure round {k+1}: {name}',flush=True)
                probe(name,'perf','all',f'perf-{name}-{k+1}',manifest['warmup'],manifest['iterationsPerRound'],900)
        for name in names:
            print('One-shot acceptance: '+name,flush=True)
            probe(name,'accept','standard',f'accept-{name}',0,1,300)
        # Only the current contract needs the near-zero threshold sweep. Isolate timeouts per input.
        for fixture in (BOUNDARIES[:2] if args.smoke else BOUNDARIES):
            print('Boundary: '+fixture,flush=True)
            try:
                probe('current','accept',fixture,'boundary-'+fixture,0,1,90)
            except subprocess.TimeoutExpired:
                (out/('boundary-'+fixture+'.timeout')).write_text('Probe exceeded 90 s; investigate, not an accepted or typed numerical refusal.\n')
        run([sys.executable,str(HERE/'summarize.py'),str(out)],repo,out/'summarize.log',120)
        print('Summary: '+str(out/'summary.md'),flush=True)
    finally:
        for wt in reversed(worktrees):
            p=subprocess.run(['git','-C',str(repo),'worktree','remove','--force',str(wt)],capture_output=True,text=True)
            if p.returncode: print('Could not remove owned worktree '+str(wt)+': '+p.stderr,flush=True)
        try: root.rmdir()
        except OSError: print('Temporary root retained for investigation: '+str(root),flush=True)

if __name__=='__main__': main()
